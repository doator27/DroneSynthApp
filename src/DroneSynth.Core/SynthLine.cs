namespace DroneSynth.Core;

/// <summary>One sequenced synth part: up to four oscillators through a shared filter, with a decay envelope.</summary>
internal sealed class SynthLine(float sampleRate)
{
    public const float Normal = 0.7f;
    public static readonly string[] ChordNames = ["ONE", "OCT", "5TH", "MIN", "MAJ", "MIN7", "MAJ7", "SUS4"];
    private static readonly int[][] Chords = [[0], [0, 12], [0, 7], [0, 3, 7], [0, 4, 7], [0, 3, 7, 10], [0, 4, 7, 11], [0, 5, 7]];

    private readonly Oscillator[] _osc = new Oscillator[4];
    private readonly float[] _pitch = new float[4], _goal = new float[4]; // octaves above 1 Hz
    private readonly float[] _dt = new float[4]; // how far each oscillator turns in a sample
    private StateFilter _filter;
    private float _share = 0.6f;
    private float Tune(float pitch) => MathF.Min(0.4f, MathF.Pow(2f, pitch) / sampleRate);
    private int _voices, _count;
    private float _amp, _filterEnv, _velocity, _glide = 1f, _g = 0.1f, _dc, _level;
    private bool _attacking, _held;
    private float _release;
    // Settings, updated once per block
    private WaveFade _shape;
    private readonly int[] _tableLevel = new int[4];
    private float _wave, _cutoff, _k, _env, _attack, _fall, _filterFall, _volume;

    /// <summary>Pitch of the lowest note, in octaves above C2, for the BASS jack.</summary>
    public float Volts => _voices == 0 ? 0f : _pitch[0] - C2;
    private static readonly float C2 = MathF.Log2(Scales.MidiHz(36));

    /// <summary>How far each of the twelve notes is moved, in octaves, for scales that need it.</summary>
    public float[] Tuning { private get; set; } = Scales.Tuning(0, 0);

    /// <summary>A sample to play in place of the oscillators, from the next note on.</summary>
    public Tuned? Source { private get => Volatile.Read(ref _source); set => Volatile.Write(ref _source, value); }
    private Tuned? _source, _playing;
    private readonly double[] _at = new double[4];
    private float _last, _tail; // the end of the note before, fading, so cutting it off doesn't click
    private readonly float _tailFall = MathF.Exp(-1f / (0.003f * sampleRate));

    /// <summary>Another wave than its own, or null. Called once per block of samples.</summary>
    public void SetShape(WaveTable? table)
    {
        _shape.Update(table, 0.02f);
        for (int i = 0; i < _voices && !_shape.Plain; i++) _tableLevel[i] = WaveTable.LevelFor(_dt[i]);
    }

    public void Set(float wave, float cutoff, float reso, float env, float attack, float decay, float level)
    {
        (_wave, _cutoff, _env) = (wave, Params.CutoffHz(cutoff), env * 5f);
        _k = 1.4f * (1f - reso) * (1f - reso) + 0.06f;
        _attack = 1f - MathF.Exp(-3f / (Params.AttackSeconds(attack) * sampleRate));
        float seconds = Params.DecaySeconds(decay);
        _fall = MathF.Exp(-4.6f / (seconds * sampleRate));
        _filterFall = MathF.Exp(-7f / (seconds * sampleRate));
        _volume = level * level * 1.4f;
    }

    /// <summary>The notes of a chord on a root, kept in the scale. Returns how many.</summary>
    public static int Chord(int note, int chord, int scale, int root, Span<int> notes)
    {
        var shape = Chords[chord];
        for (int i = 0; i < shape.Length; i++) notes[i] = Scales.SnapMidi(note + shape[i], scale, root);
        return shape.Length;
    }

    /// <summary>Starts up to four notes together. A held one stays on until <see cref="Release"/>. Velocity is 0..1: a normal step is 0.7 and an accent 1.</summary>
    public void Play(ReadOnlySpan<int> notes, float velocity, bool slide, bool held)
    {
        slide &= _voices > 0;
        var source = Source;
        if (!ReferenceEquals(source, _playing)) (_playing, slide) = (source, false);
        if (!slide || notes.Length > _voices) // a sample starts from its beginning
        {
            if (_playing is not null && !slide) { _tail += _last; _amp = 0f; }
            for (int i = slide ? _voices : 0; i < _at.Length; i++) _at[i] = 0;
        }
        for (int i = 0; i < notes.Length; i++)
        {
            _goal[i] = MathF.Log2(Scales.MidiHz(notes[i])) + Tuning[((notes[i] % 12) + 12) % 12];
            if (!slide || i >= _voices) (_pitch[i], _dt[i]) = (_goal[i], Tune(_goal[i]));
        }
        _voices = notes.Length;
        _share = 0.6f / MathF.Sqrt(_voices);
        (_held, _release) = (held, 1f);
        _glide = 1f - MathF.Exp(-1f / (0.03f * sampleRate));
        _velocity = velocity;
        _attacking = true; // from the current level, so nothing clicks
        if (!slide) _filterEnv = 1f + (velocity - Normal) * (0.25f / (1f - Normal)); // harder is brighter
    }

    /// <summary>Lets the note go: it fades within the given time, or sooner if DECAY is shorter. With <paramref name="now"/> a slow attack stops where it has got to.</summary>
    public void Release(float seconds, bool now = false)
    {
        if (now) _attacking = false;
        _held = false;
        _release = MathF.Exp(-4.6f / (seconds * sampleRate));
    }

    /// <summary>How open the envelope is, 0..1.</summary>
    public float Amp => _amp;
    public bool Sounding => _voices > 0 && (_attacking || _amp >= 1e-4f);

    public float Step()
    {
        _tail *= _tailFall;
        if (_voices == 0 || (!_attacking && _amp < 1e-4f)) { _last = 0f; return _tail is > 1e-5f or < -1e-5f ? _tail : 0f; }
        if (_attacking) { _amp += (1.05f - _amp) * _attack; if (_amp >= 1f) { _amp = 1f; _attacking = false; } }
        else if (!_held || _amp > 0.55f) _amp *= Fast.Min(_fall, _release);
        _filterEnv *= _filterFall;

        bool plain = _shape.Plain;
        float x = 0f;
        for (int i = 0; i < _voices; i++)
        {
            float apart = _goal[i] - _pitch[i];
            if (apart != 0f)
            {
                _pitch[i] = apart is < 1e-5f and > -1e-5f ? _goal[i] : _pitch[i] + apart * _glide;
                _dt[i] = Tune(_pitch[i]);
            }
            if (_playing is { } sample) x += sample.Read(ref _at[i], sample.Step(_dt[i] * sampleRate, sampleRate));
            else x += plain ? _osc[i].Step(_dt[i], _wave, 0.5f, 0f, 1, -1f) : _osc[i].Step(_dt[i], _wave, 0.5f, 0f, 1, -1f, _shape, _tableLevel[i]);
        }
        x *= _share;
        if ((_count++ & 7) == 0)
            _g = Fast.Tan(MathF.PI * MathF.Min(_cutoff * MathF.Pow(2f, _env * _filterEnv), 15000f) / sampleRate);
        x = _filter.Step(x, _g, _k, false, true);
        x = _playing is null ? Fast.Tanh(1.4f * x) : 1.6f * x; // a sample keeps its own character
        _dc += (x - _dc) * 0.001f;
        _level += (_volume * _velocity - _level) * 0.01f;
        return (_last = (x - _dc) * _amp * _level) + _tail;
    }

    public void Reset() { _filter.Reset(); _amp = 0f; _attacking = _held = false; _dc = _tail = _last = 0f; }
}
