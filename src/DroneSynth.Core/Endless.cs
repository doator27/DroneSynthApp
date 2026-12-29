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
    private readonly (int Length, Hit[] Hits)[] _beats = [.. Enumerable.Range(0, Groove.DrumCount).Select(_ => (16, new Hit[32]))];
    private readonly bool[] _beatOn = new bool[Groove.DrumCount];

    private readonly float[] _presence = new float[Parts], _wanted = new float[Parts], _melt = new float[Parts];
    private readonly Tone?[] _from = new Tone?[Parts], _to = new Tone?[Parts];

    private static Tone[] Pick(IEnumerable<Tone> tones, params string[] names) => [.. names.Select(n => tones.First(t => t.Name == n))];
    private static readonly string[] DroneSounds = ["Deep hum", "Warm saw", "Hollow tube", "Breathing", "Shape shifter", "Pure tone", "Dark engine"];
    private static Tone[][] SoundsFor(Style m) =>
    [
        Pick(Tones.ForLine(0), m.Bass), Pick(Tones.ForLine(1), m.Lead), Pick(Tones.ForLine(2), m.Chords), Pick(Tones.Kits, m.Kits),
        Pick(Tones.ForDrone(0), DroneSounds), Pick(Tones.ForDrone(1), DroneSounds),
    ];
    /// <summary>For each mood and each genre, the sounds that suit each instrument.</summary>
    private static readonly Tone[][][] MoodSounds = [.. Mood.All.Select(SoundsFor)], GenreSounds = [.. Genre.All.Select(SoundsFor)];
    private int _mood, _genre;
    private Style M = Mood.All[0];
    private Tone[][] Sounds => _genre > 0 ? GenreSounds[_genre] : MoodSounds[_mood];
    private int _steps = Groove.Steps; // in the bar that is playing
    private readonly int[] _riff = new int[16]; // the single notes played in place of chords
    private int[] _progression = [];
    private int _progress;
    private bool _newBeat;
    private float _hurry; // seconds left of changing faster than usual, after another mood is chosen
    private NoteStep _notes; // the chord now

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
            int drums = (int)p[(int)ParamId.EndlessDrums], mood = (int)p[(int)ParamId.EndlessMood], genre = (int)p[(int)ParamId.EndlessGenre];
            if (drums != _drums) _newBeat = true;
            (_pace, _busy, _drums) = (p[(int)ParamId.EndlessPace], p[(int)ParamId.EndlessBusy], drums);
            if (mood != _mood || genre != _genre)
            {
                bool other = genre != _genre;
                (_mood, _genre, M) = (mood, genre, Genre.Of(genre, mood));
                for (int i = 0; i < Parts && other; i++) _wanted[i] = M.Uses(i) ? 1f : 0f;
                if (_started) { _skip = true; _hurry = 20f; if (_askedScale is >= 0 and < 2) _askedScale = -2; } // a key of its own changes with them
            }
            _keepSounds = p[(int)ParamId.EndlessSounds] >= 0.5f;
            _chordBars = 8 >> Math.Min(3, (int)(_pace * 4f));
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
            _from[i] = _to[i] = Any(Sounds[i]);
            (_melt[i], _presence[i], _wanted[i]) = (1f, 0f, 1f);
        }
        _steps = M.Steps;
        for (int i = 0; i < Parts; i++) if (!M.Uses(i)) _wanted[i] = 0f;
        if (_genre == 0) _wanted[Any<int>(M.Drums == 2 ? [Lead, Drones + 1] : [Bass, Lead, Drums])] = 0f; // leaves someone to come in later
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
            NewPhrase();
            NewBeat();
            NewProgression();
            _degree = 0;
        }
        else if (_newBeat) NewBeat();
        _newBeat = false;
        if (chord && !settled && (_chords++ > 0 || skipped)) NextChord(p[(int)ParamId.EndlessKey] >= 0.5f, skipped);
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
        else if (_progression.Length > 0 && (Scales.All[_scale].Notes.Length == 7 || _genre > 0 && _progression.Length == 1))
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
        if (_chords % (_genre > 0 ? Math.Max(3, 12 / _chordBars) : 3) != 0) return; // a genre's chords can change every bar, its band shouldn't

        // One or two instruments change: another sound, or a rest, or back again. The others carry on, so it never jumps.
        int first = _random.Next(Parts), second = Chance(0.4) ? _random.Next(Parts) : first;
        foreach (int i in first == second ? new[] { first } : [first, second])
        {
            if (!M.Uses(i)) continue;
            if (_wanted[i] <= 0f) { _wanted[i] = 1f; NewSound(i, true); }
            else if (Chance(0.45) && !(i == Drums && M.Drums == 2) && !M.Core.Contains(i) && _wanted.Count(w => w > 0f) > 3 && (i > Chords || _wanted[Lead] + _wanted[Chords] > 1f)) _wanted[i] = 0f;
            else NewSound(i);
            if (i == Lead && Chance(0.5)) NewPhrase();
            if (i == Drums) NewBeat();
        }
    }

    private void NewProgression() => (_progression, _progress) = (M.Progressions.Length > 0 ? Any(M.Progressions) : [], 0);

    /// <summary>Starts melting an instrument into another sound; at once when it is silent.</summary>
    private void NewSound(int part, bool silent = false)
    {
        var next = Any(Sounds[part]);
        var now = next;
        if (!(silent && _presence[part] <= 0f) && _from[part] is { } from && _to[part] is { } to)
        {
            // From wherever it has got to, in case it was still on its way.
            float t = Eased(part);
            now = to with { Values = [.. to.Values.Select((v, k) => (v.Id, Params.Get(v.Id).Options is not null ? t < 0.5f ? from.Values[k].Value : v.Value : from.Values[k].Value + (v.Value - from.Values[k].Value) * t))] };
        }
        (_from[part], _to[part], _melt[part]) = (now, next, 0f);
    }

    private Slot NewNote(int s)
    {
        if (M.Run)
        {
            // On from the note before, mostly to a neighbour, coming home to the chord on strong beats.
            int before = -1;
            for (int i = s - 1; i >= 0 && before < 0; i--) if (_phrase[i].On) before = i;
            int from = before < 0 ? Any(M.Strong) : _phrase[before].Step, to = from + Any([-2, -1, -1, 1, 1, 2]);
            if (s % M.Beats == 0 && Chance(0.45)) to = M.Strong.MinBy(n => Math.Abs(n - to) + (n == from ? 1 : 0));
            if (to > 9) to -= 3;
            if (to < -3) to += 3;
            return new(true, to, (short)Any(M.Lengths));
        }
        // Mostly notes of the chord on the beat, and neighbours between.
        int step = s % 4 == 0 || Chance(0.6) ? Any(M.Strong) : Any(M.Between);
        return new(true, step - (M.Contour == 0 && Chance(0.25) ? Scales.All[_scale].Notes.Length : 0), (short)Any(M.Lengths));
    }

    private void NewPhrase()
    {
        _phrase = new Slot[Any(M.Phrases)];
        for (int s = 0; s < _phrase.Length; s += M.Grid) if (Chance(HowLikely(s))) _phrase[s] = NewNote(s);
        if (_phrase.All(n => !n.On)) _phrase[0] = NewNote(0);
        Shape();
        if (M.Voicing is { Length: 0 }) for (int i = 0; i < _riff.Length; i++) _riff[i] = i > 7 && i % 8 < 5 ? _riff[i - 8] : Any(i % 2 == 0 ? M.Strong : M.Between); // says it again with another ending
    }

    /// <summary>How likely a melody note is at a place in the phrase.</summary>
    private double HowLikely(int s) => M.Fill < 0f ? (s % 4 == 0 ? 0.14 : 0.05) + _busy * 0.4 : M.Fill * (s % M.Beats == 0 ? 1 : 0.8) + (_busy - 0.4) * 0.4;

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
        if (Chance(0.45))
        {
            int s = _random.Next(_phrase.Length / M.Grid) * M.Grid, on = _phrase.Count(n => n.On);
            double most = M.Fill < 0f ? 2 + _phrase.Length * (0.1 + _busy * 0.25) : 1 + _phrase.Length / M.Grid * Math.Clamp(HowLikely(1) + 0.08, 0.1, 1);
            if (!_phrase[s].On) { if (on < most) _phrase[s] = NewNote(s); }
            else if (on > 1 && Chance(M.Fill < 0f || on > most * 0.8 ? 0.4 : 0.1)) _phrase[s] = default;
            else _phrase[s] = _phrase[s] with { Step = Math.Clamp(_phrase[s].Step + (Chance(0.5) ? 1 : -1), -8, 12) };
            Shape();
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

        if (chord || _chordBars > 4 && at == 0)
        {
            short length = (short)Math.Min(Groove.HomeTicks, _chordBars * _steps * Groove.TicksPerStep);
            // The chord stays in one place on the keyboard, so its notes move as little as possible from one to the next.
            NoteStep notes = default;
            foreach (int step in M.Voicing is { Length: > 0 } voicing ? voicing : _busy > 0.5f || Chance(0.3) ? new[] { 0, 2, 4, 6 } : [0, 2, 4]) notes = notes.With((byte)Within(Note(48, _degree + step), 52 + M.Higher, 68 + M.Higher));
            _notes = notes;
            if (!M.Struck && M.Uses(Chords)) p.Ticks[Chords, first] = notes with { Length = length };
            if (M.Pulse.Length == 0 && M.HeldBass) p.Ticks[Bass, first] = new((byte)Within(Note(36, _degree), 29, 46), Length: (short)(length * 3 / 4));
        }
        else if (M.Pulse.Length == 0 && M.HeldBass && Chance(_busy * 0.5)) p.Ticks[Bass, first + (Chance(0.5) ? 32 : 0)] = new((byte)Within(Note(36, _degree + Any([0, 0, 4])), 29, 50), Length: 24);

        // Struck chords and a moving bass, each note lasting until shortly before the next.
        for (int i = 0; i < M.Strum.Length; i++) p.Ticks[Chords, first + M.Strum[i] * Groove.TicksPerStep] 
                = (M.Voicing is { Length: 0 } ? new((byte)Within(Note(48, _degree + _riff[(_bar % 2 * 8 + i) % _riff.Length]), 50 + M.Higher, 74 + M.Higher)) : _notes) with { Length = Until(M.Strum, i) };
        for (int i = 0; i < M.Pulse.Length; i++)
            p.Ticks[Bass, first + M.Pulse[i] * Groove.TicksPerStep] = new((byte)Within(Note(36, _degree + (M.Walk.Length > 0 ? M.Walk[i % M.Walk.Length] : i > 0 && i == M.Pulse.Length - 1 && Chance(0.3) ? 4 : 0)), 29, 46), Length: Until(M.Pulse, i));
        short Until(int[] steps, int i) => (short)Math.Max(2, ((i + 1 < steps.Length ? steps[i + 1] : _steps) - steps[i]) * Groove.TicksPerStep - 2);

        int from = _bar * _steps;
        for (int s = 0; s < _steps; s++)
        {
            int t = first + s * Groove.TicksPerStep;
            if (_phrase[(from + s) % _phrase.Length] is { On: true } n && Chance(_genre == 0 ? 0.88 : 0.96))
                p.Ticks[Lead, t] = new((byte)Within(Note(60, _degree + n.Step), 57 + M.Higher + M.LeadHigher, (M.Run ? 88 : 81) + M.Higher + M.LeadHigher), Slide: M.Slides > 0f && Chance(M.Slides), Length: n.Length);
            for (int d = 0; d < Groove.DrumCount && _drums > 0; d++)
                if (_beatOn[d]) p.Hits[d, t] = _beats[d].Hits[(from + s) % _beats[d].Length];
            if (_beatOn[Groove.Crash] && _bar % M.CrashEvery != 0) p.Hits[Groove.Crash, t] = Hit.Off;
            if (M.Fills && _drums > 0 && _bar % 8 == 7 && s >= _steps - 4) p.Hits[s % 4 < 2 ? Groove.HighTom : s % 4 == 2 ? Groove.Tom : Groove.LowTom, t] = Hit.On;
        }
    }
}
