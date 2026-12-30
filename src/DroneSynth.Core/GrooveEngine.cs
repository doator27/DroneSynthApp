using System.Collections.Concurrent;

namespace DroneSynth.Core;

/// <summary>The clock, song, drum machine, sampler, arpeggiator and synth lines, then the mixer with its shared echo and reverb. Runs on the audio thread.</summary>
public sealed class GrooveEngine(Endless endless, Listening listening)
{
    private const float Rate = SynthEngine.SampleRate;
    private readonly DrumKit _drums = new(Rate);
    private readonly SamplePlayer _samples = new(Rate, Groove.SampleCount), _own = new(Rate, Groove.DrumCount), _preview = new(Rate, 1); // the sampler, drums that play samples, and trying one out
    private readonly float[] _ownLeft = new float[Groove.DrumCount], _ownRight = new float[Groove.DrumCount], _tryLeft = new float[1], _tryRight = new float[1];
    private const int Lead = 1;
    private readonly PolyLine _lead = new(Rate);
    private readonly SynthLine[] _lines = [new(Rate), new(Rate), new(Rate)];
    private SynthLine Line(int l) => l == Lead ? _lead.First : _lines[l];
    private bool _poly;                  // the lead's notes overlap
    private readonly Delay _echo = new(Rate);
    private readonly Reverb _reverb = new(Rate);
    /// <summary>Every instrument by itself, for the displays.</summary>
    public TrackScopes Tracks { get; } = new(listening);
    internal GroupMixer Mixer => _mixer ??= new(Rate, Tracks);
    private GroupMixer? _mixer;
    private readonly float[] _left = new float[Groove.RowCount], _right = new float[Groove.RowCount];
    private Noise _chance = new((uint)Environment.TickCount * 31u | 1);
    private volatile Groove _groove = new();

    private volatile bool _improvising; // endless music plays instead of the patterns; changes over at the start of a bar
    /// <summary>The pattern that is heard: one of the user's, or the one endless music is writing.</summary>
    public Pattern Current => Heard is { Playing: true } h ? h.Pattern < 0 ? h.Notes : _groove[h.Pattern] : Now;
    private Pattern Now => _improvising ? endless.Pattern : _groove[_pattern];

    // ---- What is heard now. It was made a moment ago, longer with Bluetooth, so the last few seconds are kept. ----
    private readonly record struct Moment(long Frame, bool Playing, int Step, int Sub, int BarIn, int Run, long Next, int SongAt, int Pattern, Pattern Notes, int DroneStep);
    private readonly Moment[] _moments = new Moment[1024]; // four seconds of 64ths at the highest tempo
    private long _marked;
    private int _droneStep;
    private Moment Latest => new(0, _playing, _step, _sub, _barIn, _run, _next, _songAt, _improvising ? -1 : _pattern, Now, _droneStep);

    /// <summary>Remembers where everything is, after each block, if anything moved.</summary>
    internal void Mark(int droneStep)
    {
        _droneStep = droneStep;
        var now = Latest;
        if (_marked > 0 && _moments[(_marked - 1) % _moments.Length] with { Frame = 0 } == now) return;
        _moments[_marked % _moments.Length] = now with { Frame = listening.Made };
        Volatile.Write(ref _marked, _marked + 1);
    }

    private Moment Heard
    {
        get
        {
            long at = listening.Made - listening.Behind, last = Volatile.Read(ref _marked) - 1;
            if (listening.Behind == 0 || last < 0) return Latest;
            long first = Math.Max(0, last - _moments.Length + 8); // the oldest may be written over right now
            while (last > first && _moments[last % _moments.Length].Frame > at) last--;
            return _moments[last % _moments.Length];
        }
    }
    internal int HeardDroneStep => Heard.DroneStep;
    private bool _playing;
    private double _position; // in sixteenths since play was pressed
    private long _next;       // the next sixteenth to start
    private int _length = 16, _step = -1, _bar, _pattern, _quiet = int.MaxValue, _dry = int.MaxValue; // samples since the instruments, and the effects, were last heard
    private float _duck, _drumLevel, _drumReverb, _echoSeconds = 0.3f, _repeats, _pump, _swing;
    private double _speed;
    private int _algo, _scale, _root;
    private readonly float[] _echoSend = new float[Groove.LineCount], _reverbSend = new float[Groove.LineCount];

    internal void SetGroove(Groove g) => _groove = g;
    /// <summary>Puts a sound in a sampler slot, or empties it.</summary>
    public void SetSample(int slot, Sample? s) => _samples.Load(slot, s);
    /// <summary>A drum plays this in place of its own sound; null gives that back.</summary>
    internal void SetDrum(int drum, Sample? s) => _own.Load(drum, s);
    internal void SetLine(int line, Tuned? s)
    {
        if (line != Lead) { _lines[line].Source = s; return; }
        foreach (var v in _lead.Voices) v.Source = s;
    }
    private void Tune()
    {
        var tuning = Scales.Tuning(_scale, _root);
        foreach (var synth in _lines) synth.Tuning = tuning;
        foreach (var v in _lead.Voices) v.Tuning = tuning;
    }

    private Sample? _try;
    private volatile bool _trying;
    /// <summary>Plays a sample by itself, past the mixer, or with null stops it.</summary>
    public void Try(Sample? s) { Volatile.Write(ref _try, s); _trying = true; }
    private bool _tryOn;

    // ---- Played keys and arpeggiator: requests come from other threads through the queue ----
    private readonly record struct Request(int Line, int Note, bool On, float Velocity = SynthLine.Normal, int Row = -1, bool Live = false);
    /// <summary>
    /// A played note to write into the pattern, sent when the key goes down, and again with its length in 64ths when it comes up.
    /// For a drum, Row is its row and Line is -1.
    /// </summary>
    public readonly record struct Played(int Pattern, int Line, int Tick, int Note, int Length = 0, int Row = -1, bool Hard = false);
    private const float HardFrom = 0.9f;
    private readonly ConcurrentQueue<Request> _requests = new();
    /// <summary>Notes played while REC is on, for the UI to add to the pattern.</summary>
    public ConcurrentQueue<Played> Recorded { get; } = new();
    private readonly List<int> _keys = new(16);
    private int _keyLine = 1, _down;
    private float _velocity = SynthLine.Normal; // of the newest key
    private int _barIn = -1, _chainAt;          // which bar of the pattern, and which pattern of the loop
    private readonly int[] _skipHit = [.. Enumerable.Repeat(-1, Groove.RowCount)];
    private readonly int[] _skip = [-1, -1, -1]; // a 64th already heard live
    private int _run;                                  // 64ths since this pattern came on, for instruments with their own time signature
    private long _third = -1;                          // thirds of a 64th since play was pressed, for triplets
    private int _sub;                                  // 64ths into the current sixteenth
    private double _stepStart, _stepTime = 1;          // when the sixteenth began and how long it lasts, with swing
    private readonly int[] _ends = new int[Groove.LineCount], _endLate = new int[Groove.LineCount], _held = new int[Groove.LineCount]; // 64ths until a held note ends, and its full length
    private readonly List<(Request Key, int Pattern, int Tick, double At)> _taking = new(16); // keys being recorded
    private readonly int[] _chord = new int[4], _arpNotes = new int[16];
    private int _arpCount, _arpMode, _arpLine, _arpOctaves;
    private long _arpTick = -1, _arpIndex;
    private double _arpRate = 1, _free;
    private float _arpGate;
    private bool _arpSounding, _hold, _finished;
    private int _songAt = -1, _songLeft;
    private Parts _parts;

    /// <summary>Presses or lifts a key on a synth line. Velocity is 0..1.</summary>
    public void Key(int line, int note, bool on, float velocity = SynthLine.Normal) => _requests.Enqueue(new(line, note, on, velocity));
    /// <summary>Plays a drum or sample row, and records it when REC is on.</summary>
    public void Strike(int row, float velocity = SynthLine.Normal) => _requests.Enqueue(new(0, 0, true, velocity, row, true));
    /// <summary>Lifts every key, held ones too.</summary>
    public void AllKeysUp() => _requests.Enqueue(new(-1, 0, false));
    /// <summary>Plays a drum or sample row once, without recording it.</summary>
    public void Audition(int row) => _requests.Enqueue(new(0, 0, true, SynthLine.Normal, row));
    /// <summary>The song slot playing now, or -1.</summary>
    public int SongPosition => Heard is { Playing: true } h ? h.SongAt : -1;
    /// <summary>True once a song set to STOP has ended, until PLAY is switched off.</summary>
    public bool Finished => _finished;
    internal int Bar => _playing ? _bar : -1;

    /// <summary>The step of the bar playing now, or -1 when stopped.</summary>
    public int Step => Heard is { Playing: true } h ? h.Step : -1;
    /// <summary>The 64th of the pattern playing now, or -1 when stopped.</summary>
    public int Tick => Heard is { Playing: true, Step: >= 0 } h ? At(h) : -1;
    private static int At(in Moment m) => (Math.Max(0, m.BarIn) % m.Notes.Bars * Groove.Steps + m.Step) * Groove.TicksPerStep + m.Sub;
    /// <summary>The 64th an instrument is playing now, or -1 when stopped. Those with their own time signature go round at their own length.</summary>
    public int TickOf(int track) => Heard is { Playing: true, Step: >= 0 } h ? AtOf(track, h) : -1;
    private static int AtOf(int track, in Moment m) => m.Notes.IsOwn(track) ? Math.Max(0, m.Run) % m.Notes.EndOf(track) : At(m);
    /// <summary>Which bar of the pattern is playing.</summary>
    public int PatternBar => Math.Max(0, Heard.BarIn);
    /// <summary>Which pattern is playing, or -1 while it is endless music.</summary>
    public int PlayingPattern => Heard.Pattern;
    /// <summary>Sixteenths since play was pressed, or -1 when stopped.</summary>
    internal long Sixteenths => _playing ? _next - 1 : -1;

    /// <summary>A mixer group's loudest moment since the last call, for its meter.</summary>
    public float TakePeak(int group) => Mixer.TakePeak(group);
    /// <summary>1 at each kick, falling quickly to 0.</summary>
    internal float Kick => _duck;
    /// <summary>High for the first half of each beat.</summary>
    internal bool Clock => _playing && _step >= 0 && _position % 4 < 2;
    internal float BassVolts => _lines[0].Volts;
    /// <summary>How much to turn the drones down right now.</summary>
    internal float DroneGain => 1f - _pump * _duck;

    /// <summary>Finds the wave for a shape option, or null for the instrument's own.</summary>
    internal Func<int, WaveTable?> Table { private get; set; } = _ => null;

    /// <summary>Reads the controls. Called before each block of samples.</summary>
    internal void Prepare(float[] p)
    {
        float V(ParamId id) => p[(int)id];
        var from = V(ParamId.Play) >= 0.5f ? Interlocked.Exchange(ref _from, null) : null;
        if (V(ParamId.Play) < 0.5f || from is not null) _finished = false;
        bool play = V(ParamId.Play) >= 0.5f && !_finished;
        if (play != _playing || from is not null)
        {
            (_position, _next, _bar, _step, _songAt, _songLeft, _arpTick, _arpCount, _parts) = (0, 0, -1, -1, -1, 0, -1, 0, Parts.All);
            Array.Fill(_skip, -1);
            Array.Fill(_skipHit, -1);
            (_barIn, _chainAt, _run, _third) = (-1, 0, -1, -1);
            _taking.Clear();
            for (int l = 0; l < _ends.Length; l++) if (_ends[l] > 0) { _ends[l] = 0; EndNote(l); }
            _lead.ReleaseAll(0.1f);
            if (!play && _arpSounding) StopArp();
            if (from is not null) Begin(from, p);
        }
        _playing = play;
        Mixer.Set(p);
        _repeats = V(ParamId.EchoRepeats) * 0.8f;
        _echoSeconds = Params.EchoSeconds((int)V(ParamId.EchoTime), Params.Bpm(V(ParamId.Tempo)));
        _algo = (int)V(ParamId.ReverbAlgo);
        _pump = V(ParamId.Pump);
        if (!play && _quiet > Rate * 3 && _requests.IsEmpty && _keys.Count == 0) return;
        _quiet = Math.Min(_quiet, _requests.IsEmpty && _keys.Count == 0 ? _quiet : 0);

        _speed = Params.Bpm(V(ParamId.Tempo)) / 60.0 * 4.0 / Rate;
        _swing = V(ParamId.Swing) * 0.6f;
        _length = (int)V(ParamId.GrooveLength) + 1;
        _drumLevel = V(ParamId.DrumLevel) * V(ParamId.DrumLevel) * 1.4f;
        _drumReverb = V(ParamId.DrumReverb) * V(ParamId.DrumReverb);
        (_scale, _root) = (Scales.Active(p), (int)V(ParamId.ScaleRoot));
        Tune();
        for (int d = 0; d < Groove.DrumCount; d++)
        {
            _drums.Set(d, V(ParamId.DrumLevel1 + d), V(ParamId.DrumTune1 + d), V(ParamId.DrumDecay1 + d), (int)V(ParamId.DrumSound1 + d));
            _own.Set(d, V(ParamId.DrumLevel1 + d), Params.SampleSemitones(V(ParamId.DrumTune1 + d)), V(ParamId.DrumDecay1 + d));
        }
        for (int l = 0; l < Groove.LineCount; l++)
        {
            float L(ParamId first) => p[(int)first + l * Params.LineStride];
            bool on = L(ParamId.LineOn1) < 0.5f;
            var table = Table((int)V(ParamId.WaveShape1 + Waves.FirstLine + l));
            foreach (var voice in l == Lead ? _lead.Voices : _lines.AsSpan(l, 1))
            {
                voice.Set(L(ParamId.LineWave1), L(ParamId.LineCutoff1), L(ParamId.LineReso1), L(ParamId.LineEnv1),
                L(ParamId.LineAttack1), L(ParamId.LineDecay1), on ? L(ParamId.LineLevel1) : 0f);
                voice.SetShape(table);
            }
            _echoSend[l] = L(ParamId.LineEcho1);
            _reverbSend[l] = L(ParamId.LineReverb1);
        }
        for (int i = 0; i < Groove.SampleCount; i++)
            _samples.Set(i, V(ParamId.SampleOn1 + i) < 0.5f ? V(ParamId.SampleLevel1 + i) : 0f, Params.SampleSemitones(V(ParamId.SampleTune1 + i)), V(ParamId.SampleDecay1 + i));

        int mode = (int)V(ParamId.ArpMode), line = (int)V(ParamId.ArpLine);
        if (_arpSounding && (mode == 0 || line != _arpLine)) StopArp();
        (_arpMode, _arpLine, _arpOctaves, _arpGate) = (mode, line, (int)V(ParamId.ArpOctaves) + 1, 0.05f + 0.95f * V(ParamId.ArpGate));
        bool poly = V(ParamId.LeadPoly) >= 0.5f && !(mode > 0 && line == Lead); // the arpeggiator plays one at a time
        if (poly != _poly)
        {
            _lead.ReleaseAll(0.1f);
            if (_ends[Lead] > 0 || (_keyLine == Lead && _keys.Count > 0)) { _ends[Lead] = 0; Line(Lead).Release(0.1f); }
            _poly = poly;
        }
        _arpRate = Arpeggiator.RateSixteenths((int)V(ParamId.ArpRate));
        bool hold = V(ParamId.Hold) >= 0.5f;
        if (_hold && !hold && _down == 0 && _keys.Count > 0) { LiftAll(p); KeysChanged(p, false); }
        _hold = hold;
        while (_requests.TryDequeue(out var r)) Handle(r, p);
    }

    private sealed record Place(int Bar, int Slot);
    private Place? _from;
    /// <summary>The next time play is on, it starts at this bar of the chosen pattern, or of this slot of the song.</summary>
    public void StartFrom(int bar, int slot = -1) => Volatile.Write(ref _from, new(bar, slot));

    /// <summary>Goes to just before a bar, so that the next step to play is its first.</summary>
    private void Begin(Place from, float[] p)
    {
        int chain = (int)p[(int)ParamId.Chain], pattern = (int)p[(int)ParamId.Pattern];
        if (chain == 4)
        {
            if (_groove.SlotAt(Math.Max(0, from.Slot)) is not { Pattern: > 0 } slot || from.Slot < 0) return;
            (pattern, _songAt, _songLeft) = (slot.Pattern - 1, from.Slot, slot.Bars - from.Bar + 1);
        }
        else if (chain > 0 && pattern > chain) return; // not in the loop
        else _chainAt = pattern;
        int bar = Math.Min(from.Bar, _groove[pattern].Bars - 1);
        (_pattern, _barIn, _run) = (pattern, bar - 1, bar * ((int)p[(int)ParamId.GrooveLength] + 1) * Groove.TicksPerStep - 1);
    }

    /// <summary>One sample of the whole mix, given both drones after their own effects. A broken value comes back as is, for the engine to recover from.</summary>
    internal (float L, float R) Sample(float[] p, (float L, float R) drone1, (float L, float R) drone2)
    {
        _duck *= 0.99985f; // about 0.15 s
        Instruments(p);
        float gain = DroneGain;
        Mixer.Add(Mix.Drones, drone1.L * gain, drone1.R * gain);
        Mixer.Add(Mix.Drones + 1, drone2.L * gain, drone2.R * gain);

        var (left, right, echo, room) = Mixer.Finish();
        if (_trying)
        {
            _trying = false;
            _preview.Set(0, 0.8f, 0f, 1f);
            _preview.Load(0, Volatile.Read(ref _try));
            if (_preview.Has(0)) _preview.Trigger(0, 1f); else _preview.Stop(0);
            _tryOn = true;
        }
        if (_tryOn)
        {
            _preview.Step(_tryLeft, _tryRight);
            (left, right) = (left + _tryLeft[0], right + _tryRight[0]);
        }
        if (Fast.Abs(echo) + Fast.Abs(room) > 1e-6f) _dry = 0;
        if (_dry > Rate * 3) return (left, right); // nothing in the effects
        float wet = _echo.Step(echo, _echoSeconds, _repeats, false);
        var (rl, rr) = _reverb.Step(room + wet * 0.3f, _algo);
        float wl = wet * 0.8f + rl, wr = wet * 0.8f + rr;
        _dry = Fast.Abs(wl) + Fast.Abs(wr) > 1e-4f ? 0 : _dry + 1;
        return (left + wl, right + wr);
    }

    private void Instruments(float[] p)
    {
        if (_playing)
        {
            // Swing delays every second sixteenth.
            if (_position >= _next + ((_next & 1) == 1 ? _swing : 0f)) StartStep(p);
            else if (_sub < Groove.TicksPerStep - 1 && _position >= _stepStart + _stepTime * (_sub + 1) / Groove.TicksPerStep) { _sub++; StartTick(p); }
            // Triplets keep their own even time, also with swing.
            long third = (long)(_position * (Groove.TicksPerStep * 3) + 1e-6);
            if (third != _third && (_third = third) % 3 is > 0 and var late && !_finished) PlayTick(p, (int)late, (int)(third / 3 - (_next - 1) * Groove.TicksPerStep) - _sub);
            _position += _speed;
        }
        else if (_quiet > Rate * 3) { Mixer.Begin(_duck); return; } // nothing left to hear: rest until play is pressed

        if (_arpMode > 0) StepArp();

        Mixer.Begin(_duck);
        float loud = 0f;
        _drums.Step(_left, _right);
        _own.Step(_ownLeft, _ownRight);
        for (int d = 0; d < Groove.DrumCount; d++) { _left[d] += _ownLeft[d]; _right[d] += _ownRight[d]; }
        _samples.Step(_left.AsSpan(Groove.DrumCount), _right.AsSpan(Groove.DrumCount));
        for (int d = 0; d < Groove.RowCount; d++)
        {
            float l = _left[d] * _drumLevel, r = _right[d] * _drumLevel;
            loud += Fast.Abs(l) + Fast.Abs(r);
            Mixer.Add(d, l, r, 0f, _drumReverb);
        }
        for (int i = 0; i < _lines.Length; i++)
        {
            float x = i == Lead ? _lead.Step() : _lines[i].Step();
            loud += Fast.Abs(x);
            Mixer.Add(Mix.Lines + i, x, x, _echoSend[i], _reverbSend[i]);
        }
        _quiet = _playing || loud > 1e-4f ? 0 : _quiet + 1;
    }

    private void StartStep(float[] p)
    {
        long n = _next++;
        (_stepStart, _stepTime, _sub) = (n & 1) == 1 ? (n + _swing, 1.0 - _swing, 0) : (n, 1.0 + _swing, 0);
        _step++;
        if (_step >= _length || _bar < 0)
        {
            _step = 0;
            _bar++;
            int before = _pattern;
            bool improvised = _improvising;
            _improvising = endless.On;
            if (improvised && !_improvising) (_barIn, before) = (-1, -1); // back to the pattern from its beginning
            // Pattern changes wait for the start of a bar.
            int chain = (int)p[(int)ParamId.Chain];
            if (_improvising)
            {
                (_barIn, _parts, _songAt) = (endless.NextBar(p), Parts.All, -1);
                (_scale, _root) = (endless.Scale, endless.Root); // it may have moved to another key just now
                Tune();
            }
            else if (chain == 4) { if (!NextSongBar(p)) return; }
            else
            {
                bool done = _barIn < 0 || _barIn + 1 >= _groove[_pattern].Bars || _songAt >= 0;
                if (chain > 0 && done && _barIn >= 0) _chainAt++;
                if (chain > 0) _chainAt %= chain + 1;
                int next = chain == 0 ? (int)p[(int)ParamId.Pattern] : done ? _chainAt : _pattern;
                _barIn = done || next != _pattern ? 0 : _barIn + 1;
                (_pattern, _parts, _songAt) = (next, Parts.All, -1);
            }
            if (_pattern != before) _run = -1;
            if (_parts is Parts.Drums or Parts.Drones || IsEmpty(Now, _arpLine)) _arpCount = 0;
        }
        StartTick(p);
    }

    private void Hit(int row, float velocity, float[] p)
    {
        if (row == Groove.Kick) _duck = 1f; // a silenced kick still pumps the drones
        Mixer.Hit(row);
        if (row >= Groove.DrumCount) _samples.Trigger(row - Groove.DrumCount, velocity);
        else if (p[(int)ParamId.DrumOn1 + row] < 0.5f)
        {
            if (row is Groove.Hat or Groove.Pedal) { _drums.Close(); _own.Stop(Groove.OpenHat); }
            if (_own.Has(row)) _own.Trigger(row, velocity); else _drums.Trigger(row, velocity);
        }
    }

    /// <summary>Plays the drums on this 64th, and ends and starts the lines' notes.</summary>
    private void StartTick(float[] p)
    {
        _run = (_run + 1) & int.MaxValue;
        PlayTick(p, 0, 0);
    }

    /// <summary>Where an instrument is some 64ths from now, which swing may not have come to yet.</summary>
    private int Ahead(int track, in Moment m, int ahead)
    {
        if (ahead == 0) return AtOf(track, m);
        if (m.Notes.IsOwn(track)) return (Math.Max(0, m.Run) + ahead) % m.Notes.EndOf(track);
        int at = m.Step * Groove.TicksPerStep + m.Sub + ahead, bar = _length * Groove.TicksPerStep;
        return (Math.Max(0, m.BarIn) + at / bar) % m.Notes.Bars * Groove.Ticks + at % bar;
    }

    /// <summary>Plays what comes some thirds of a 64th late, or with 0 on its place.</summary>
    private void PlayTick(float[] p, int late, int ahead)
    {
        var pattern = Now;
        var here = Latest;
        for (int d = 0; d < Groove.RowCount && _parts != Parts.Drones; d++)
        {
            if (_parts == Parts.Lines && d < Groove.DrumCount) continue;
            int tick = Ahead(d, here, ahead);
            if (pattern.LateAt(d, tick) != late) continue;
            bool heard = _skipHit[d] == tick;
            if (heard) _skipHit[d] = -1;
            var hit = pattern.HitAt(d, tick);
            if (heard || hit == Core.Hit.Off || (hit == Core.Hit.Maybe && _chance.Next() < 0f)) continue;
            Hit(d, hit == Core.Hit.Accent ? 1f : SynthLine.Normal, p);
        }
        for (int l = 0; l < _ends.Length; l++) if (_ends[l] > 0 && _endLate[l] == late && --_ends[l] == 0) EndNote(l);
        _lead.Tick(late, _speed * Groove.TicksPerStep * Rate);
        if (_parts is not (Parts.All or Parts.Lines)) return;
        for (int l = 0; l < Groove.LineCount; l++)
        {
            int tick = Ahead(Groove.LineTrack(l), here, ahead);
            bool heard = late == 0 && _skip[l] == tick;
            if (heard) _skip[l] = -1;
            if (heard || (_keyLine == l && _keys.Count > 0)) continue; // your own playing comes first
            var note = pattern.NoteAt(l, tick);
            if (note.IsRest || note.Late != late) continue;
            if (!(_poly && l == Lead)) (_ends[l], _endLate[l], _held[l]) = (note.Length, late, note.Length);
            int count = note.Count;
            if (note.IsChord) for (int i = 0; i < count; i++) _chord[i] = Scales.SnapMidi(note[i], _scale, _root);
            else count = SynthLine.Chord(note.Note, (int)p[(int)ParamId.LineChord1 + l * Params.LineStride], _scale, _root, _chord);
            if (_arpMode > 0 && l == _arpLine) { SetArp(_chord.AsSpan(0, count)); _arpIndex = 0; }
            else if (_poly && l == Lead) { Mixer.Hit(Mix.Lines + l); _lead.Play(_chord.AsSpan(0, count), note.Accent ? 1f : SynthLine.Normal, note.Slide, note.Length, late); }
            else { Mixer.Hit(Mix.Lines + l); Line(l).Play(_chord.AsSpan(0, count), note.Accent ? 1f : SynthLine.Normal, note.Slide, note.Length > 0); }
        }
    }

    /// <summary>A held note has reached its end. Longer ones fade more gently.</summary>
    private void EndNote(int line)
    {
        if (_keyLine == line && _keys.Count > 0) return;
        bool arp = _arpMode > 0 && line == _arpLine;
        if (arp) _arpCount = 0;
        if (!arp || !_arpSounding) Line(line).Release(Math.Clamp((float)(_held[line] / (_speed * Groove.TicksPerStep * Rate)) * 0.25f, 0.02f, 0.25f), true);
    }

    private static bool IsEmpty(Pattern p, int line)
    {
        for (int i = 0; i < p.Span(line); i++) if (!p.NoteAt(line, i).IsRest) return false;
        return true;
    }

    /// <summary>Moves the song on by a bar. False when it has ended.</summary>
    private bool NextSongBar(float[] p)
    {
        var song = _groove.Song;
        if (_songAt >= song.Length) (_songAt, _songLeft) = (song.Length - 1, 0); // it has just become shorter
        _barIn = (_barIn + 1) % _groove[_pattern].Bars;
        if (_songAt < 0 || --_songLeft <= 0)
        {
            int next = Array.FindIndex(song, _songAt + 1, s => s.Pattern > 0);
            if (next < 0)
            {
                if (_songAt >= 0 && p[(int)ParamId.SongEnd] >= 0.5f) { _finished = true; _arpCount = 0; return false; }
                next = Array.FindIndex(song, s => s.Pattern > 0);
            }
            if (next < 0)
            {
                // No song yet: play the pattern on screen.
                int shown = (int)p[(int)ParamId.Pattern];
                if (shown != _pattern) _barIn = 0;
                (_pattern, _parts, _songAt) = (shown, Parts.All, -1);
                return true;
            }
            _barIn = 0;
            (_songAt, _songLeft) = (next, song[next].Bars);
        }
        var slot = song[_songAt];
        if (slot.Pattern > 0) (_pattern, _parts) = (slot.Pattern - 1, slot.Parts);
        return true;
    }

    private void Handle(Request r, float[] p)
    {
        if (r.Row >= 0) { Hit(r.Row, r.Velocity, p); if (r.Live) Record(r, p); return; }
        if (r.Line < 0 || (r.On && r.Line != _keyLine))
        {
            _down = 0;
            if (_keys.Count > 0) { LiftAll(p); KeysChanged(p, false); }
            if (r.Line < 0) return;
            _keyLine = r.Line;
        }
        if (r.On)
        {
            _down++;
            _velocity = r.Velocity;
            bool again = _keys.Remove(r.Note);
            if (again) Taken(r.Note, p);
            if (!(again && _hold))
            {
                if (_keys.Count >= _arpNotes.Length) { Taken(_keys[0], p); _keys.RemoveAt(0); }
                _keys.Add(r.Note);
                Record(r, p);
            }
            KeysChanged(p, !(again && _hold));
        }
        else
        {
            _down = Math.Max(0, _down - 1);
            if (!_hold && _keys.Remove(r.Note)) { Taken(r.Note, p); KeysChanged(p, false); }
        }
    }

    private void LiftAll(float[] p) { foreach (int k in _keys) Taken(k, p); _keys.Clear(); }

    /// <summary>64ths since play was pressed.</summary>
    private double Beaten => (_next - 1 + Math.Clamp((_position - _stepStart) / _stepTime, 0, 1)) * Groove.TicksPerStep;
    private static int Grid(float[] p) => Groove.TicksPerStep >> (int)p[(int)ParamId.NoteGrid];

    /// <summary>A key being recorded came up: now its length is known.</summary>
    private void Taken(int note, float[] p)
    {
        int i = _taking.FindIndex(t => t.Key.Note == note);
        if (i < 0) return;
        var (key, pattern, tick, at) = _taking[i];
        _taking.RemoveAt(i);
        int grid = Grid(p), length = Math.Clamp((int)Math.Round((Beaten - at) / grid) * grid, grid, NoteStep.Longest);
        Recorded.Enqueue(new(pattern, key.Line, tick, Scales.SnapMidi(note, _scale, _root), length));
    }

    /// <summary>Notes the place on the grid nearest to a played key. Whoever plays along goes by what they hear, so that is what counts.</summary>
    private void Record(Request r, float[] p)
    {
        var h = Heard;
        if (!_playing || _improvising || h is not { Playing: true, Step: >= 0, Pattern: >= 0 } || p[(int)ParamId.LiveRecord] < 0.5f) return;
        double now = Beaten - listening.Behind * _speed * Groove.TicksPerStep;
        long began = (h.Next - 1) * Groove.TicksPerStep;
        int grid = Grid(p);
        double place = Math.Floor(now / grid + 0.5) * grid; // in 64ths since play was pressed
        int into = (int)(place - began);
        // A bar may have fewer than sixteen steps, so count within the bars that play and then find the place in the pattern.
        var notes = _groove[h.Pattern];
        int bar = _length * Groove.TicksPerStep, all = bar * notes.Bars;
        int within = ((Math.Max(0, h.BarIn) * bar + h.Step * Groove.TicksPerStep + into) % all + all) % all, tick = within / bar * Groove.Ticks + within % bar;
        int track = r.Row >= 0 ? r.Row : Groove.LineTrack(r.Line);
        if (notes.IsOwn(track)) tick = Math.Max(0, h.Run - h.Sub + into) % notes.EndOf(track);
        bool ahead = place > Beaten; // still to come, but sounding already
        if (r.Row >= 0)
        {
            if (ahead) _skipHit[r.Row] = tick;
            Recorded.Enqueue(new(h.Pattern, -1, tick, 0, 0, r.Row, r.Velocity >= HardFrom));
            return;
        }
        if (ahead) _skip[r.Line] = tick;
        Recorded.Enqueue(new(h.Pattern, r.Line, tick, Scales.SnapMidi(r.Note, _scale, _root), 0, -1, r.Velocity >= HardFrom));
        _taking.Add((r, h.Pattern, tick, Beaten));
    }

    private void KeysChanged(float[] p, bool pressed)
    {
        if (_arpMode > 0 && _arpLine == _keyLine)
        {
            if (_keys.Count == 0) { _arpCount = 0; if (!_playing) StopArp(); }
            else if (_keys.Count == 1 && pressed) _arpIndex = 0;
            return;
        }
        if (_poly && _keyLine == Lead)
        {
            _lead.Keep(_keys);
            if (!pressed || _keys.Count == 0) return;
            Mixer.Hit(Mix.Lines + Lead);
            int many = SynthLine.Chord(_keys[^1], (int)p[(int)ParamId.LineChord1 + Lead * Params.LineStride], _scale, _root, _chord);
            _lead.Press(_keys[^1], _chord.AsSpan(0, many), _velocity);
            return;
        }
        var line = Line(_keyLine);
        _ends[_keyLine] = 0; // your own playing has taken the line over
        if (_keys.Count == 0) { line.Release(0.25f); return; }
        int n;
        if (_keyLine == 2 && _keys.Count > 1) // the chord line plays the keys themselves
        {
            n = Math.Min(4, _keys.Count);
            for (int i = 0; i < n; i++) _chord[i] = Scales.SnapMidi(_keys[_keys.Count - n + i], _scale, _root);
        }
        else n = SynthLine.Chord(_keys[^1], (int)p[(int)ParamId.LineChord1 + _keyLine * Params.LineStride], _scale, _root, _chord);
        if (pressed) Mixer.Hit(Mix.Lines + _keyLine);
        line.Play(_chord.AsSpan(0, n), _velocity, !pressed, true);
    }

    private void SetArp(ReadOnlySpan<int> notes)
    {
        _arpCount = notes.Length;
        notes.CopyTo(_arpNotes);
        Array.Sort(_arpNotes, 0, _arpCount);
    }

    private void StopArp() { Line(_arpLine).Release(0.03f); _arpSounding = false; }

    private void StepArp()
    {
        bool keys = _keyLine == _arpLine && _keys.Count > 0;
        if (!_playing && !keys) { _arpTick = -1; _free = 0; return; }
        if (!_playing) _free += _speed;
        // One sample's position was already added above, so take it off again to land on the beat.
        double at = (_playing ? _position - _speed : _free) / _arpRate + 1e-9;
        long tick = (long)at;
        if (tick != _arpTick)
        {
            _arpTick = tick;
            if (keys)
            {
                Span<int> held = stackalloc int[_arpNotes.Length];
                for (int i = 0; i < _keys.Count; i++) held[i] = Scales.SnapMidi(_keys[i], _scale, _root);
                SetArp(held[.._keys.Count]);
            }
            if (_arpCount == 0) { if (_arpSounding) StopArp(); return; }
            _chord[0] = Math.Min(120, Arpeggiator.Note(_arpNotes.AsSpan(0, _arpCount), _arpMode, _arpOctaves, _arpIndex++, (int)(_chance.Next() * int.MaxValue)));
            Mixer.Hit(Mix.Lines + _arpLine);
            Line(_arpLine).Play(_chord.AsSpan(0, 1), keys ? _velocity : SynthLine.Normal, false, true);
            _arpSounding = true;
        }
        else if (_arpSounding && at - tick > _arpGate) StopArp();
    }

    internal void Reset()
    {
        _drums.Reset();
        _samples.Reset();
        _own.Reset();
        _preview.Reset();
        foreach (var l in _lines) l.Reset();
        _lead.Reset();
        _echo.Reset();
        _reverb.Clear();
        Mixer.Reset();
        Array.Clear(_ends);
        _duck = 0f;
    }
}
