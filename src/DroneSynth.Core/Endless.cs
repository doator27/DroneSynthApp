namespace DroneSynth.Core;

/// <summary>
/// Endless music: an ambient piece that makes itself up as it goes, in any key. Phrases of different lengths go round against each other and
/// change a note at a time, chords wander and come home, sounds melt into other sounds, and instruments fade in and out. It plays over the
/// chosen sound: controls and patterns stay as they were set and are heard again once it stops. Runs on the audio thread, so it goes on
/// with the screen off.
/// </summary>
public sealed class Endless
{
    private const int Lines = Groove.LineCount, Bass = 0, Lead = 1, Chords = 2, Drums = 3, Drones = 4, Parts = 6;
    /// <summary>The instruments that come and go, in the order of <see cref="Presence"/> and <see cref="SoundOf"/>.</summary>
    public static readonly string[] PartNames = ["Bass", "Lead", "Chords", "Drums", "Drone I", "Drone II"];

    private readonly Random _random;
    private readonly Groove _groove = new();
    /// <summary>The bars being made up: four, written over in turn.</summary>
    public Pattern Pattern => _groove[0];

    private bool _on, _started, _keepSounds;
    private float _amount;          // how much of it is heard over the user's own settings, fading in and out
    private volatile bool _skip;
    private bool _newKey;
    private int _bar, _chordBars = 4, _chords, _sinceKey, _degree, _drums, _askedScale = -1, _askedRoot = -1;
    private float _busy, _pace, _sceneSeconds = 30f;
    private int _scale = 3, _root;

    /// <summary>A note of the lead's phrase, as scale steps above the chord, or a rest.</summary>
    private readonly record struct Slot(bool On, int Step, short Length);
    private Slot[] _phrase = new Slot[32];
    private readonly (int Length, Hit[] Hits)[] _beats = [.. Enumerable.Range(0, Groove.DrumCount).Select(_ => (16, new Hit[Groove.HomeBars * Groove.Steps]))];
    private readonly bool[] _beatOn = new bool[Groove.DrumCount];

    private readonly float[] _presence = new float[Parts], _wanted = new float[Parts], _melt = new float[Parts];
    private readonly Tone?[] _from = new Tone?[Parts], _to = new Tone?[Parts];

    private static Tone[] Pick(IEnumerable<Tone> tones, params string[] names) => [.. names.Select(n => tones.First(t => t.Name == n))];
    private static readonly string[] DroneSounds = ["Deep hum", "Warm saw", "Hollow tube", "Breathing", "Shape shifter", "Pure tone", "Dark engine"];
    private static readonly Tone[][] LineSounds = [Tones.ForLine(0), Tones.ForLine(1), Tones.ForLine(2)], ForDrones = [Pick(Tones.ForDrone(0), DroneSounds), Pick(Tones.ForDrone(1), DroneSounds)];
    /// <summary>The sounds that suit each instrument.</summary>
    internal static Tone[][] SoundsFor(Style m) => [Pick(LineSounds[0], m.Bass), Pick(LineSounds[1], m.Lead), Pick(LineSounds[2], m.Chords), Pick(Tones.Kits, m.Kits), ..ForDrones];
    private int _mood, _genre, _way;
    private Style M = Mood.All[0];
    private Tone[][] _sounds = SoundsFor(Mood.All[0]);
    private int _steps = Groove.Steps; // in the bar that is playing
    private readonly int[] _riff = new int[16]; // the single notes played in place of chords
    private int[] _progression = [];
    private int _progress;
    private bool _newBeat;
    private float _hurry; // seconds left of changing faster than usual, after another mood is chosen
    private NoteStep _notes; // the chord now

    // Where in a genre's form it is
    private Section _section = new("", 0);
    private int _sectionAt = -1, _sectionBar, _round;
    private readonly Dictionary<char, Slot[]> _tunes = [];
    private readonly Dictionary<char, int[]> _harmony = [];
    private readonly Dictionary<char, int[]> _cores = []; // sixteen beats of core melody
    private bool _landing; // the figure just played three times ends on the next first beat
    /// <summary>The part of the piece it is in, such as "Chorus"; empty for ambient.</summary>
    public string SectionName => _genre > 0 ? _section.Name : "";
    /// <summary>Whether this part of the piece leaves an instrument out, in the order of <see cref="PartNames"/>.</summary>
    public bool SitsOut(int part) => part < Drones && Off.Contains("blcd"[part]);
    internal int SectionBar => _sectionBar;
    /// <summary>The chord now, as a step of the scale.</summary>
    internal int Degree => _degree;
    /// <summary>What is silent in this part. See <see cref="Section"/>.</summary>
    internal string Off => _genre > 0 ? _section.Off : "";

    public Endless(int? seed = null) => _random = seed is { } s ? new(s) : new();

    /// <summary>True while it is making the music.</summary>
    public bool On => _on;
    public int Scale => _scale;
    public int Root => _root;
    public string KeyName => $"{Scales.Roots[_root]} {Scales.All[_scale].Name}";
    /// <summary>How much of an instrument is heard, 0..1.</summary>
    public float Presence(int part) => _presence[part];
    /// <summary>The sound an instrument has or is turning into; null while it keeps the user's.</summary>
    public string? SoundOf(int part) => _keepSounds ? null : _to[part]?.Name;
    /// <summary>Changes everything at the next bar.</summary>
    public void Skip() => _skip = true;

    private bool Chance(double c) => _random.NextDouble() < c;
    private T Any<T>(T[] of) => of[_random.Next(of.Length)];

    // ---- Controls -------------------------------------------------------------------------------------------

    /// <summary>Lays the music's sounds and levels over the controls. Called before each block; <paramref name="p"/> is a working copy.</summary>
    internal void Apply(float[] p, float seconds)
    {
        bool on = p[(int)ParamId.Endless] >= 0.5f && p[(int)ParamId.Play] >= 0.5f;
        if (on && !_on) _started = false;
        _on = on;
        _amount = Math.Clamp(_amount + (on ? seconds / 6f : -seconds / 3f), 0f, 1f);
        if (_amount <= 0f) return;
        if (on)
        {
            int drums = (int)p[(int)ParamId.EndlessDrums], mood = (int)p[(int)ParamId.EndlessMood], genre = (int)p[(int)ParamId.EndlessGenre], way = (int)p[(int)ParamId.EndlessStyle];
            if (drums != _drums) _newBeat = true;
            (_pace, _busy, _drums) = (p[(int)ParamId.EndlessPace], p[(int)ParamId.EndlessBusy], drums);
            if (mood != _mood || genre != _genre || way != _way)
            {
                bool other = genre != _genre || way != _way;
                (_mood, _genre, _way, M) = (mood, genre, way, Genre.Of(genre, mood, way));
                _sounds = SoundsFor(M);
                for (int i = 0; i < Parts && other; i++) _wanted[i] = M.Uses(i) ? 1f : 0f;
                if (_started) { _skip = true; _hurry = 20f; if (_askedScale is >= 0 and < 2) _askedScale = -2; } // a key of its own changes with them
            }
            _keepSounds = p[(int)ParamId.EndlessSounds] >= 0.5f;
            _chordBars = M.ChordEvery > 0 ? M.ChordEvery : 8 >> Math.Min(3, (int)(_pace * 4f));
            _sceneSeconds = 60f / Params.Bpm(p[(int)ParamId.Tempo]) * _steps / 4f * _chordBars * 4f;
            if (!_started) Start(p);
            Key(p);
            for (int i = 0; i < Parts; i++)
            {
                float quick = _hurry > 0f ? 4f : 1f, step = quick * seconds / Math.Clamp(_sceneSeconds * 0.4f, 4f, 25f);
                _presence[i] += Math.Clamp((i == Drums && _drums == 0 ? 0f : _wanted[i]) - _presence[i], -step, step);
                _melt[i] = Math.Min(1f, _melt[i] + quick * seconds / Math.Clamp(_sceneSeconds * 0.7f, 5f, 60f));
            }
            _hurry -= seconds;
            // The shape of the bar and the key are its own; the rest fades in over what is set.
            (p[(int)ParamId.Scale], p[(int)ParamId.ScaleRoot], p[(int)ParamId.KeyLock], p[(int)ParamId.GrooveLength]) = (_scale, _root, 0, _steps - 1);
            if (M.Swing >= 0f) p[(int)ParamId.Swing] = M.Swing;
            for (int l = 0; l < Lines; l++) p[(int)ParamId.LineChord1 + l * Params.LineStride] = 0;
        }

        void Turn(ParamId id, float to) => p[(int)id] += (to - p[(int)id]) * _amount;
        void AtLeast(ParamId id, float least) => Turn(id, Math.Max(p[(int)id], least));
        void Fade(ParamId id, float level) => p[(int)id] *= 1f + (level - 1f) * _amount;

        for (int i = 0; i < Parts && !_keepSounds; i++)
        {
            if (_to[i] is not { } to || _from[i] is not { } from) continue;
            float t = Eased(i);
            for (int k = 0; k < to.Values.Length; k++)
            {
                var (id, value) = to.Values[k];
                if (Params.Get(id).Options is null) { if (!IsDroneMovement(id)) Turn(id, from.Values[k].Value + (value - from.Values[k].Value) * t); }
                else if (i == Drums) p[(int)id] = t < 0.5f ? from.Values[k].Value : value;
            }
        }
        if (!_keepSounds && _amount > 0.5f) for (int i = 0; i < Waves.FirstLfo; i++) p[(int)ParamId.WaveShape1 + i] = 0; // its sounds are made with the instruments' own waves
        static ParamId Of(ParamId first, int line) => first + line * Params.LineStride;
        for (int l = 0; l < Lines; l++) Fade(Of(ParamId.LineLevel1, l), _presence[l]);
        Fade(ParamId.DrumLevel, _presence[Drums] * (_drums == 1 ? 0.65f : 0.9f));
        for (int d = 0; d < 2; d++) Fade(ParamId.Volume1 + d * (ParamId.XWave2 - ParamId.XWave1), (0.35f + 0.65f * _presence[Drones + d]) * M.Drones);
        if (!_keepSounds)
        {
            Turn(Of(ParamId.LineAttack1, Chords), M.Struck ? M.Attack : Math.Max(p[(int)Of(ParamId.LineAttack1, Chords)], M.Attack));
            AtLeast(Of(ParamId.LineDecay1, Chords), M.Decay);
            AtLeast(Of(ParamId.LineReverb1, Chords), Math.Min(1f, 0.6f * M.Wet));
            if (M.Pulse.Length == 0) AtLeast(Of(ParamId.LineAttack1, Bass), 0.45f);
            else Turn(Of(ParamId.LineAttack1, Bass), 0.1f);
            if (_genre == 0) AtLeast(Of(ParamId.LineDecay1, Lead), 0.6f);
            AtLeast(Of(ParamId.LineEcho1, Lead), 0.45f * M.Wet);
            AtLeast(Of(ParamId.LineReverb1, Lead), 0.55f * M.Wet);
            AtLeast(ParamId.EchoRepeats, 0.5f);
            if (_genre == 0) AtLeast(ParamId.DrumReverb, 0.5f);
            else Turn(ParamId.DrumReverb, 0.35f * M.Wet);
            if (M.Wet > 1f) Turn(Of(ParamId.LineEcho1, Chords), 0.6f);
        }
        if (!on) return;
        // The drones move to the nearest home note, and the second one to the fifth where the scale has one.
        p[(int)ParamId.PitchLink] = 0;
        AtLeast(ParamId.Glide, 0.8f);
        int fifth = Array.IndexOf(Scales.All[_scale].Notes, 7) >= 0 ? 7 : 0;
        for (int d = 0; d < 2; d++)
        {
            int id = (int)ParamId.Pitch1 + d * (ParamId.XWave2 - ParamId.XWave1);
            float now = 69f + 12f * MathF.Log2(Params.PitchHz(p[id]) / 440f), home = _root + (d == 1 ? fifth : 0);
            float note = home + 12f * MathF.Round((now - home) / 12f);
            while (note < 24f) note += 12f;
            p[id] = Math.Clamp(Params.ExpInverse(440f * MathF.Pow(2f, (note - 69f) / 12f), Params.PitchMin, Params.PitchMax), 0f, 1f);
        }
    }

    private float Eased(int part) => _melt[part] * _melt[part] * (3f - 2f * _melt[part]);

    /// <summary>What the LFOs do to a drone stays as set: turned up, it could pull the pitch out of the key.</summary>
    private static bool IsDroneMovement(ParamId id) => id is ParamId.OscDepth1 or ParamId.OscDepth2 or ParamId.CutDepth1 or ParamId.CutDepth2;

    /// <summary>Follows the chosen key. With none chosen it finds one itself, and when wandering it only starts there.</summary>
    private void Key(float[] p)
    {
        int scale = (int)p[(int)ParamId.Scale], root = (int)p[(int)ParamId.ScaleRoot];
        if (scale == _askedScale && root == _askedRoot) return;
        bool sameHome = _askedScale == -2; // only the mood changed
        (_askedScale, _askedRoot) = (scale, root);
        (_scale, _root) = scale >= 2 ? (scale, root) : (Any(M.Scales), sameHome ? _root : _random.Next(12));
        (_sinceKey, _newKey) = (0, true);
    }

    // ---- Composing ------------------------------------------------------------------------------------------

    private void Start(float[] p)
    {
        _started = true;
        (_bar, _chords, _degree, _sinceKey, _askedScale, _skip, _newBeat, _hurry) = (0, 0, 0, 0, -1, false, false, 0f);
        NewProgression();
        Pattern.CopyFrom(new Pattern());
        Pattern.SetBars(Groove.HomeBars);
        for (int i = 0; i < Parts; i++)
        {
            _from[i] = _to[i] = Any(_sounds[i]);
            (_melt[i], _presence[i], _wanted[i]) = (1f, 0f, 1f);
        }
        _steps = M.Steps;
        for (int i = 0; i < Parts; i++) if (!M.Uses(i)) _wanted[i] = 0f;
        if (_genre == 0) _wanted[Any<int>(M.Drums == 2 ? [Lead, Drones + 1] : [Bass, Lead, Drums])] = 0f; // leaves someone to come in later
        NewForm();
        NewPhrase();
        NewBeat();
        Key(p);
    }

    /// <summary>Writes the bar that is about to play, and returns which of the pattern's bars it is.</summary>
    internal int NextBar(float[] p)
    {
        bool skipped = _skip, chord = _bar % _chordBars == 0;
        if (_newKey && _bar > 0) (chord, _degree) = (true, 0); // nothing of the old key goes on sounding
        bool settled = _newKey;
        (_skip, _newKey) = (false, false);
        if (skipped)
        {
            for (int i = 0; i < Parts; i++) NewSound(i);
            _bar = 0; // the chord starts afresh
            _steps = M.Steps;
            chord = true;
            NewForm();
            NewPhrase();
            NewBeat();
            NewProgression();
            _degree = 0;
        }
        else if (_newBeat) NewBeat();
        _newBeat = false;
        if (_genre > 0) chord = NextInForm(p[(int)ParamId.EndlessKey] >= 0.5f, skipped, settled);
        else if (chord && !settled && (_chords++ > 0 || skipped)) NextChord(p[(int)ParamId.EndlessKey] >= 0.5f, skipped);
        else if (_bar > 0) Grow();
        int at = _bar % Groove.HomeBars;
        Write(at, chord);
        _bar++;
        return at;
    }

    private void NextChord(bool wander, bool skipped)
    {
        _sinceKey++;
        if (wander && (_sinceKey >= 8 && Chance(0.4) || skipped))
        {
            // To a near key: a fourth or fifth away, or another scale on the same note.
            if (Chance(0.6)) _root = (_root + (Chance(0.5) ? 5 : 7)) % 12;
            else _scale = Any(M.Scales);
            (_sinceKey, _degree) = (0, 0);
            NewProgression();
        }
        else if (_progression.Length > 0 && Scales.All[_scale].Notes.Length == 7)
        {
            if (!skipped && ++_progress >= _progression.Length * 2) { NewProgression(); _progress = 0; }
            _degree = _progression[_progress % _progression.Length];
        }
        else if (_degree != 0 && Chance(0.4)) _degree = 0;
        else
        {
            int to = _degree + Any([-3, -2, -1, 2, 3, 4]);
            _degree = to is < -4 or > 5 ? 0 : to;
        }
        if (_chords % 3 == 0) ChangeSounds();
    }

    private void ChangeSounds()
    {
        // One or two instruments change: another sound, or a rest, or back again. The others carry on, so it never jumps.
        int first = _random.Next(Parts), second = Chance(0.4) ? _random.Next(Parts) : first;
        foreach (int i in first == second ? new[] { first } : [first, second])
        {
            if (!M.Uses(i)) continue;
            if (_wanted[i] <= 0f) { _wanted[i] = 1f; NewSound(i, true); }
            else if (Chance(0.45) && !(i == Drums && M.Drums == 2) && !M.Core.Contains(i) && _wanted.Count(w => w > 0f) > 3 && (i > Chords || _wanted[Lead] + _wanted[Chords] > 1f)) _wanted[i] = 0f;
            else NewSound(i);
            if (i == Lead && _genre == 0 && Chance(0.5)) NewPhrase();
            if (i == Drums) NewBeat();
        }
    }

    private void NewProgression() => (_progression, _progress) = (M.Progressions.Length > 0 ? Any(M.Progressions) : [], 0);

    /// <summary>Starts melting an instrument into another sound; at once when it is silent.</summary>
    private void NewSound(int part, bool silent = false)
    {
        var next = Any(_sounds[part]);
        var now = next;
        if (!(silent && _presence[part] <= 0f) && _from[part] is { } from && _to[part] is { } to)
        {
            // From wherever it has got to, in case it was still on its way.
            float t = Eased(part);
            now = to with { Values = [.. to.Values.Select((v, k) => (v.Id, Params.Get(v.Id).Options is not null ? t < 0.5f ? from.Values[k].Value : v.Value : from.Values[k].Value + (v.Value - from.Values[k].Value) * t))] };
        }
        (_from[part], _to[part], _melt[part]) = (now, next, 0f);
    }

    /// <summary>What the scale asks of a melody, in music without chords.</summary>
    private Raga? Ways => M.Voicing is { Length: 0 } ? Raga.Of.GetValueOrDefault(_scale) : null;

    private Slot NewNote(int s)
    {
        if (M.Run)
        {
            // On from the note before, mostly to a neighbour, coming home to the chord on strong beats.
            int before = -1;
            for (int i = s - 1; i >= 0 && before < 0; i--) if (_phrase[i].On) before = i;
            var raga = Ways;
            int size = Scales.All[_scale].Notes.Length, low = (_section.Centre ?? 0) - 3, high = _section.Centre is { } centre ? centre + 4 : 9;
            int[] strong = raga is null ? M.Strong : [0, raga.King, raga.King, raga.Queen, size, size + raga.King];
            int from = before < 0 ? strong.MinBy(n => Math.Abs(n - (low + high) / 2)) : _phrase[before].Step, to = from + Any([-2, -1, -1, 1, 1, 2]);
            if (s % M.Beats == 0 && Chance(0.45)) to = strong.MinBy(n => Math.Abs(n - to) + (n == from ? 1 : 0));
            if (to > high) to = high - 2;
            if (to < low) to = low + 2;
            while (to > from && raga?.NotUp.Contains((to % size + size) % size) == true) to++;
            return new(true, to, (short)Any(M.Lengths));
        }
        // Mostly notes of the chord on the beat, and neighbours between.
        int step = s % 4 == 0 || Chance(0.6) ? Any(M.Strong) : Any(M.Between);
        return new(true, step - (M.Contour == 0 && Chance(0.25) ? Scales.All[_scale].Notes.Length : 0), (short)Any(M.Lengths));
    }

    private void NewPhrase()
    {
        if (_genre == 0)
        {
            _phrase = new Slot[Any(M.Phrases)];
            for (int s = 0; s < _phrase.Length; s += M.Grid) if (Chance(HowLikely(s))) _phrase[s] = NewNote(s);
            if (_phrase.All(n => !n.On)) _phrase[0] = NewNote(0);
            Shape();
        }
        if (M.Voicing is { Length: 0 }) for (int i = 0; i < _riff.Length; i++) _riff[i] = i > 7 && i % 8 < 5 ? _riff[i - 8] : Any(i % 2 == 0 ? M.Strong : M.Between); // says it again with another ending
    }

    /// <summary>How likely a melody note is at a place in the phrase.</summary>
    private double HowLikely(int s) => M.Fill < 0f ? (s % 4 == 0 ? 0.14 : 0.05) + _busy * 0.4 : (M.Fill * (s % M.Beats == 0 ? 1 : 0.8) + (_busy - 0.4) * 0.4) * _section.Full;

    /// <summary>Puts each bar's notes in order, rising or falling, when the mood asks for it.</summary>
    private void Shape()
    {
        if (M.Contour == 0) return;
        for (int from = 0; from < _phrase.Length; from += _steps)
        {
            var at = Enumerable.Range(from, Math.Min(_steps, _phrase.Length - from)).Where(s => _phrase[s].On).ToArray();
            var steps = at.Select(s => _phrase[s].Step * M.Contour).Order().ToArray();
            for (int i = 0; i < at.Length; i++) _phrase[at[i]] = _phrase[at[i]] with { Step = steps[i] * M.Contour };
        }
    }

    private void NewBeat()
    {
        Array.Clear(_beatOn);
        if (M.Beat.Length > 0)
        {
            foreach (var (row, steps) in M.Beat)
            {
                _beatOn[row] = true;
                _beats[row].Length = steps.Length;
                for (int s = 0; s < steps.Length; s++) _beats[row].Hits[s] = steps[s] switch { 'x' => Hit.On, 'o' => Hit.Maybe, _ => Hit.Off };
            }
            // And something of its own on top
            if (M.Extra.Length == 0) return;
            int extra = Any(M.Extra);
            if (_beatOn[extra] || !Chance(0.3 + _busy * 0.5)) return;
            _beatOn[extra] = true;
            Array.Clear(_beats[extra].Hits);
            _beats[extra].Length = 32;
            for (int i = 0; i < 3; i++) _beats[extra].Hits[_random.Next(16) * 2] = Hit.Maybe;
            return;
        }
        int[] rows = _drums == 2 ? [Groove.Kick, Groove.Rim, Groove.Hat, Groove.Ride, Groove.Bell, Groove.Clap, Groove.LowTom] : [Groove.Rim, Groove.Bell, Groove.Hat, Groove.Ride, Groove.LowTom, Groove.HighTom];
        int many = 2 + _random.Next(2) + (_busy > 0.6f ? 1 : 0);
        for (int i = 0; i < many; i++) _beatOn[Any(rows)] = true;
        if (_drums == 2) _beatOn[Groove.Kick] = true;
        for (int d = 0; d < Groove.DrumCount; d++)
        {
            if (!_beatOn[d]) continue;
            var hits = _beats[d].Hits;
            Array.Clear(hits);
            if (d == Groove.Kick) { hits[0] = hits[8] = Hit.On; if (Chance(0.5)) hits[Any([6, 10, 14])] = Hit.Maybe; _beats[d].Length = 16; continue; }
            int length = Any([12, 16, 20, 24, 28, 32]), count = 1 + _random.Next(2 + (int)(_busy * 5f));
            for (int i = 0; i < count; i++) hits[_random.Next(length / 2) * 2] = Chance(0.5) ? Hit.On : Hit.Maybe;
            _beats[d].Length = length;
        }
    }

    /// <summary>Small changes between the big ones: a note or a hit comes, goes or moves.</summary>
    private void Grow()
    {
        if (_genre > 0 && _cores.TryGetValue(_section.Tune, out var core) && Chance(0.3)) core[1 + _random.Next(core.Length - 1)] = _random.Next(-1, 5);
        if (Chance(0.45) && !_section.Falls && RestsAt(_sectionBar) is false)
        {
            int s = _genre == 0 ? _random.Next(_phrase.Length / M.Grid) * M.Grid : _sectionBar * _steps % _phrase.Length + _random.Next(_steps / M.Grid) * M.Grid, on = _phrase.Count(n => n.On);
            double most = M.Fill < 0f ? 2 + _phrase.Length * (0.1 + _busy * 0.25) : 1 + _phrase.Length / M.Grid * Math.Clamp(HowLikely(1) + 0.08, 0.1, 1);
            if (!_phrase[s].On) { if (on < most) _phrase[s] = NewNote(s); }
            else if (on > 1 && Chance(M.Fill < 0f || on > most * 0.8 ? 0.4 : 0.1)) _phrase[s] = default;
            else if (M.Run) _phrase[s] = NewNote(s);
            else _phrase[s] = _phrase[s] with { Step = Math.Clamp(_phrase[s].Step + (Chance(0.5) ? 1 : -1), -8, 12) };
            Shape();
            Cadence();
        }
        if (M.Voicing is { Length: 0 } && Chance(0.25)) _riff[_random.Next(_riff.Length)] = Any(M.Strong);
        int d = _random.Next(Groove.DrumCount);
        if (!_beatOn[d] || d == Groove.Kick || M.Beat.Any(b => b.Row == d) || !Chance(0.6)) return;
        var (length, hits) = _beats[d];
        int at = _random.Next(length / 2) * 2;
        hits[at] = hits[at] != Hit.Off ? Hit.Off : Chance(0.5) ? Hit.On : Hit.Maybe;
    }

    private void Write(int at, bool chord)
    {
        var p = Pattern;
        int first = at * Groove.Ticks;
        for (int t = first; t < first + Groove.Ticks; t++)
        {
            for (int d = 0; d < Groove.RowCount; d++) p.Hits[d, t] = Hit.Off;
            for (int l = 0; l < Lines; l++) p.Ticks[l, t] = default;
        }
        int low = _root > 6 ? _root - 12 : _root;
        int Note(int home, int step) => Scales.Step(home + low, _scale, step);
        static int Within(int n, int from, int to) { while (n > to) n -= 12; while (n < from) n += 12; return n; }

        bool Silent(char part) => Off.Contains(part);
        int next = _genre > 0 ? NextDegree() : _degree; // the chord of the bar after this one
        if (chord || _chordBars > 4 && at == 0)
        {
            short length = (short)Math.Min(Groove.HomeTicks, (_genre > 0 ? ChordLasts() : _chordBars) * _steps * Groove.TicksPerStep);
            // The chord stays in one place on the keyboard, so its notes move as little as possible from one to the next.
            NoteStep notes = default;
            foreach (int step in M.Voicing is { Length: > 0 } voicing ? voicing : _busy > 0.5f || Chance(0.3) ? new[] { 0, 2, 4, 6 } : [0, 2, 4]) notes = notes.With((byte)Within(Note(48, _degree + step), 52 + M.Higher, 68 + M.Higher));
            _notes = notes;
            if (!M.Struck && M.Uses(Chords) && !Silent('c')) p.Ticks[Chords, first] = notes with { Length = length };
            if (M.Pulse.Length == 0 && M.HeldBass) p.Ticks[Bass, first] = new((byte)Within(Note(36, _degree), 29, 46), Length: (short)(length * 3 / 4));
        }
        else if (M.Pulse.Length == 0 && M.HeldBass && Chance(_busy * 0.5)) p.Ticks[Bass, first + (Chance(0.5) ? 32 : 0)] = new((byte)Within(Note(36, _degree + Any([0, 0, 4])), 29, 50), Length: 24);

        // Struck chords and a moving bass, each note lasting until shortly before the next.
        NoteStep Stab(int degree)
        {
            NoteStep notes = default;
            foreach (int step in M.Voicing!) notes = notes.With((byte)Within(Note(48, degree + step), 52 + M.Higher, 68 + M.Higher));
            return notes;
        }
        for (int i = 0; i < M.Strum.Length && !Silent('c') && !M.Layered; i++)
        {
            int degree = M.Strum[i] >= M.Ahead ? next : _degree;
            p.Ticks[Chords, first + M.Strum[i] * Groove.TicksPerStep]
                = (M.Voicing is { Length: 0 } ? new((byte)Within(Note(48, degree + _riff[(_bar % 2 * 8 + i) % _riff.Length]), 50 + M.Higher, 74 + M.Higher)) : degree == _degree ? _notes : Stab(degree)) with { Length = Until(M.Strum, i) };
        }
        for (int i = 0; i < M.Pulse.Length && !Silent('b') && !M.Layered; i++)
        {
            bool last = i == M.Pulse.Length - 1;
            int step = M.Pulse[i] >= M.Ahead ? next : _degree;
            if (last && (M.Walking == Walking.Always || M.Walking == Walking.UpToChange && next != _degree)) step = next + (M.Walking == Walking.Always && Chance(0.5) ? 1 : -1); // a neighbour of where it is going
            else step += M.Walk.Length > 0 ? M.Walk[i % M.Walk.Length] : i > 0 && last && Chance(0.3) ? 4 : 0;
            p.Ticks[Bass, first + M.Pulse[i] * Groove.TicksPerStep] = new((byte)Within(Note(36, step), 29, 46), Length: Until(M.Pulse, i));
        }
        short Until(int[] steps, int i) => (short)Math.Max(2, ((i + 1 < steps.Length ? steps[i + 1] : _steps) - steps[i]) * Groove.TicksPerStep - 2);
        if (M.Layered) Layers(first, step => (byte)Within(Note(36, step), 29, 50), step => (byte)Within(Note(48, step), 50 + M.Higher, 74 + M.Higher), step => (byte)Within(Note(60, step), 57 + M.LeadHigher, 84 + M.LeadHigher));

        int from = (_genre > 0 ? _sectionBar : _bar) * _steps;
        bool lastBar = _genre > 0 && _sectionBar == _section.Bars - 1, home = _landing;
        _landing = lastBar && _section.Tihai && _steps == Groove.Steps;
        for (int s = 0; s < _steps; s++)
        {
            int t = first + s * Groove.TicksPerStep;
            if (_landing && s % 2 == 0) p.Ticks[Lead, t] = LeadAt(2 - s % 6 / 2, 7); // the same three notes three times, the last one on the next first beat
            else if (home && s == 0) p.Ticks[Lead, t] = LeadAt(0, 14);
            else if (!_landing && !Silent('l') && !RestsAt(_sectionBar) && !M.Layered && _phrase[(from + s) % _phrase.Length] is { On: true } n && Chance(_genre == 0 ? 0.88 : M.Run ? 1 : 0.96))
            {
                int step = _genre > 0 && M.Run ? InChord(n.Step, s) : _degree + n.Step;
                p.Ticks[Lead, t] = LeadAt(step, n.Length) with { Slide = M.Slides > 0f && Chance(M.Slides) };
            }
            for (int d = 0; d < Groove.DrumCount && _drums > 0 && !(Silent('d')); d++)
                if (_beatOn[d] && !(d == Groove.Kick && Silent('k'))) p.Hits[d, t] = _beats[d].Hits[(from + s) % _beats[d].Length];
            if (_beatOn[Groove.Crash] && _bar % M.CrashEvery != 0) p.Hits[Groove.Crash, t] = Hit.Off;
            if (_drums == 0 || Silent('d')) continue;
            if (_section.Build && _genre > 0)
            {
                int quarter = _sectionBar * 4 / _section.Bars; // slow, then twice and four times as quick
                if (s % (quarter < 2 ? 4 : quarter == 2 ? 2 : 1) == 0) p.Hits[Groove.Snare, t] = lastBar && s >= _steps / 2 ? Hit.Accent : Hit.On;
            }
            else if (M.Fills && (_genre > 0 ? lastBar : _bar % 8 == 7) && s >= _steps - 4) p.Hits[s % 4 < 2 ? Groove.HighTom : s % 4 == 2 ? Groove.Tom : Groove.LowTom, t] = Hit.On;
            if (s == 0 && _genre > 0 && M.Fills && _sectionBar == 0 && _bar > 0) p.Hits[Groove.Crash, t] = Hit.On; // every part opens with a crash
        }

        NoteStep LeadAt(int step, short length)
        {
            int note = Within(Note(60, step), 57 + M.Higher + M.LeadHigher, (M.Run ? 88 : 81) + M.Higher + M.LeadHigher), above = ((note - _root) % 12 + 12) % 12;
            // Blue notes, between the keys on a guitar. A key you chose is kept to.
            if (M.Blue && _askedScale < 2 && (above == 4 && Chance(0.45) || above == 7 && Chance(0.12))) note--;
            return new((byte)note, Length: length);
        }
    }

    // ---- The form of a genre ----------------------------------------------------------------------------------

    /// <summary>Starts a genre's piece from the top, with nothing of the one before.</summary>
    private void NewForm()
    {
        (_sectionAt, _sectionBar, _round, _landing) = (-1, 0, 0, false);
        _section = new("", 0);
        _tunes.Clear(); _harmony.Clear(); _cores.Clear();
    }

    /// <summary>Moves on a bar. Sounds and keys change where one part ends and the next begins. True when a chord is to be struck.</summary>
    private bool NextInForm(bool wander, bool skipped, bool newKey)
    {
        bool enter = _sectionAt < 0 || ++_sectionBar >= _section.Bars;
        if (enter)
        {
            _sectionBar = 0;
            if (++_sectionAt >= M.Form.Length)
            {
                _sectionAt = 0;
                _round++;
                if (M.Rounds == 0) { if (Chance(0.5)) _tunes.Remove(Any(M.Form).Tune); if (Chance(0.3)) _harmony.Remove(Any(M.Form).Tune); }
                else if (_round % M.Rounds == 0) { _tunes.Clear(); _harmony.Clear(); }
                if (wander && !newKey && Chance(0.6)) // to a near key
                {
                    if (Chance(0.7)) _root = (_root + (Chance(0.5) ? 5 : 7)) % 12;
                    else { _scale = Any(M.Scales); _tunes.Clear(); }
                }
            }
            _section = M.Form[_sectionAt];
            if (_bar > 0 && !skipped && Chance(0.35 + _pace * 0.5)) ChangeSounds();
        }
        if (newKey && _bar > 0) _tunes.Clear();
        if (!_tunes.ContainsKey(_section.Tune) || enter && _section.Fresh) NewTune();
        else _phrase = _tunes[_section.Tune];
        if (!enter) Grow();
        int before = _degree;
        _degree = DegreeAt(_sectionAt, _sectionBar);
        return enter || newKey || _degree != before || _sectionBar % Groove.HomeBars == 0;
    }

    /// <summary>The chord of a bar, as a step of the scale.</summary>
    private int DegreeAt(int section, int bar)
    {
        var part = M.Form[section];
        if (part.Chords is not { } chords)
        {
            if (!_harmony.TryGetValue(part.Tune, out chords)) _harmony[part.Tune] = chords = Any(M.Progressions);
            bar /= _chordBars;
        }
        int degree = chords[bar % chords.Length];
        var notes = Scales.All[_scale].Notes;
        if (M.FlatSeven && degree == 4 && notes.Contains(10)) degree = 6;
        if (degree == 3 && notes.Contains(6) && !notes.Contains(5)) degree = 1; // with a raised fourth, the chord there is sour
        if (notes.Length == 7) return degree;
        int semitones = Scales.All[2].Notes[degree]; // in other scales, the nearest there is
        return Enumerable.Range(0, notes.Length).MinBy(i => Math.Abs(notes[i] - semitones));
    }

    private int NextDegree() => _sectionBar + 1 < _section.Bars ? DegreeAt(_sectionAt, _sectionBar + 1) : DegreeAt((_sectionAt + 1) % M.Form.Length, 0);

    /// <summary>Bars until the next chord is struck.</summary>
    private int ChordLasts()
    {
        int bars = 1;
        while ((_sectionBar + bars) % Groove.HomeBars != 0 && _sectionBar + bars < _section.Bars && DegreeAt(_sectionAt, _sectionBar + bars) == _degree) bars++;
        return bars;
    }

    private bool RestsAt(int bar) => _genre > 0 && _section.Rest[bar % _section.Rest.Length] != 'x';

    /// <summary>Makes up the melody of a part, with bars that come back the way the genre repeats them.</summary>
    private void NewTune()
    {
        _phrase = _tunes[_section.Tune] = new Slot[_section.Bars * _steps];
        var first = new Dictionary<char, int>();
        for (int bar = 0; bar < _section.Bars; bar++)
        {
            int at = bar * _steps;
            char like = M.Repeats[bar % 4];
            if (like == M.Repeats[3] && bar % 4 == 3 && like != 'a' && bar / 4 % 2 == 1) like = 'z'; // another ending
            if (!_section.Fresh && first.TryGetValue(like, out int same)) { Array.Copy(_phrase, same * _steps, _phrase, at, _steps); continue; }
            first[like] = bar;
            for (int s = at; s < at + _steps; s += M.Grid)
            {
                if (_section.Falls) { if (s % 2 == 0 || Chance(0.4)) _phrase[s] = new(true, 9 - (s - at) * 12 / _steps, 3); }
                else if (Chance(HowLikely(s - at))) _phrase[s] = NewNote(s);
            }
        }
        Shape();
        if (_phrase.All(n => !n.On)) _phrase[0] = NewNote(0);
        Cadence();
    }

    /// <summary>A tune stops on the fifth halfway, as a question, and on the home note at the end.</summary>
    private void Cadence()
    {
        if (_genre == 0 || !M.Cadence || !M.Run || _section.Falls) return;
        var notes = Scales.All[_scale].Notes;
        int beat = Math.Max(1, _steps / 2 / M.Beats) * M.Beats, last = _phrase.Length / _steps - 1, half = last / 2, home = (_section.Centre ?? 0) >= 4 ? notes.Length : 0;
        while (last > 0 && RestsAt(last)) last--;
        End(last, home);
        if (last >= 7 && !RestsAt(half)) End(half, Ways?.King ?? Math.Max(0, Array.FindIndex(notes, n => n >= 7)));
        if (Ways is { NotUp.Length: > 0 } raga)
            for (int s = 1, before = _phrase[0].On ? _phrase[0].Step : 99; s < _phrase.Length; s++)
            {
                if (!_phrase[s].On) continue;
                int to = _phrase[s].Step;
                while (to > before && raga.NotUp.Contains((to % notes.Length + notes.Length) % notes.Length)) to++;
                _phrase[s] = _phrase[s] with { Step = before = to };
            }

        void End(int bar, int step)
        {
            int at = bar * _steps + beat;
            Array.Clear(_phrase, at, _steps - beat);
            _phrase[at] = new(true, step, (short)Math.Min(24, (_steps - beat) * Groove.TicksPerStep - 2));
        }
    }

    /// <summary>On strong beats a tune takes the nearest note of the chord, so it fits whatever chord comes under it.</summary>
    private int InChord(int step, int s)
    {
        if (s % M.Beats != 0 || M.Voicing is not { Length: > 0 }) return step;
        int size = Scales.All[_scale].Notes.Length;
        bool Fits(int n) => (((n - _degree) % size + size) % size) is 0 or 2 or 4;
        for (int away = 0; away < size; away++) { if (Fits(step - away)) return step - away; if (Fits(step + away)) return step + away; }
        return step;
    }

    /// <summary>One bar of a core melody: the low instrument plays it plainly, the middle one says each note before it comes, the high one weaves around it.</summary>
    private void Layers(int first, Func<int, byte> low, Func<int, byte> middle, Func<int, byte> high)
    {
        if (!_cores.TryGetValue(_section.Tune, out var core))
        {
            _cores[_section.Tune] = core = new int[16];
            for (int i = 1; i < core.Length; i++) core[i] = Math.Clamp(core[i - 1] + Any([-2, -1, -1, 1, 1, 2]), -1, 5); // starts, and so comes round, on the home note with the gong
        }
        for (int s = 0; s < _steps; s++)
        {
            int t = first + s * Groove.TicksPerStep, beat = _sectionBar % 4 * 4 + s / 4, note = core[beat], coming = core[(beat + 1) % 16];
            if (s % 4 == 0) Pattern.Ticks[Bass, t] = new(low(note), Length: 14);
            if (s % 2 == 0) Pattern.Ticks[Chords, t] = new(middle(s % 4 == 0 ? note : coming), Length: 6);
            if (_section.Full >= 1f || s % 2 == 0) Pattern.Ticks[Lead, t] = new(high((s % 4) switch { 1 => note + 1, 3 => coming - 1, _ => note }), Length: 3);
        }
    }
}
