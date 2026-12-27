namespace DroneSynth.Core;

/// <summary>One sequenced synth part: up to four oscillators through a shared filter, with a decay envelope.</summary>
internal sealed class SynthLine(float sampleRate)
{
    public const float Normal = 0.7f;
    public static readonly string[] ChordNames = ["ONE", "OCT", "5TH", "MIN", "MAJ", "MIN7", "MAJ7", "SUS4"];
    private static readonly int[][] Chords = [[0], [0, 12], [0, 7], [0, 3, 7], [0, 4, 7], [0, 3, 7, 10], [0, 4, 7, 11], [0, 5, 7]];

    private readonly Oscillator[] _osc = new Oscillator[4];
    private readonly float[] _pitch = new float[4], _goal = new float[4]; // octaves above 1 Hz
    private StateFilter _filter;
    private int _voices, _count;
    private float _amp, _filterEnv, _velocity, _glide = 1f, _g = 0.1f, _dc, _level;
    private bool _attacking, _held;
    private float _release;
    // Settings, updated once per block
    private float _wave, _cutoff, _k, _env, _attack, _fall, _filterFall, _volume;

    /// <summary>Pitch of the lowest note, in octaves above C2, for the BASS jack.</summary>
    public float Volts => _voices == 0 ? 0f : _pitch[0] - C2;
    private static readonly float C2 = MathF.Log2(Scales.MidiHz(36));

    /// <summary>How far each of the twelve notes is moved, in octaves, for scales that need it.</summary>
    public float[] Tuning { private get; set; } = Scales.Tuning(0, 0);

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
        for (int i = 0; i < notes.Length; i++)
        {
            _goal[i] = MathF.Log2(Scales.MidiHz(notes[i])) + Tuning[((notes[i] % 12) + 12) % 12];
            if (!slide || i >= _voices) _pitch[i] = _goal[i];
        }
        _voices = notes.Length;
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

    public float Step()
    {
        if (_voices == 0 || (!_attacking && _amp < 1e-4f)) return 0f;
        if (_attacking) { _amp += (1.05f - _amp) * _attack; if (_amp >= 1f) { _amp = 1f; _attacking = false; } }
        else if (!_held || _amp > 0.55f) _amp *= MathF.Min(_fall, _release);
        _filterEnv *= _filterFall;

        float x = 0f;
        for (int i = 0; i < _voices; i++)
        {
            _pitch[i] += (_goal[i] - _pitch[i]) * _glide;
            float dt = MathF.Min(0.4f, MathF.Pow(2f, _pitch[i]) / sampleRate);
            x += _osc[i].Step(dt, _wave, 0.5f, 0f, 1, -1f);
        }
        x *= 0.6f / MathF.Sqrt(_voices);
        if ((_count++ & 7) == 0)
            _g = MathF.Tan(MathF.PI * MathF.Min(_cutoff * MathF.Pow(2f, _env * _filterEnv), 15000f) / sampleRate);
        x = MathF.Tanh(1.4f * _filter.Step(x, _g, _k, false, true));
        _dc += (x - _dc) * 0.001f;
        _level += (_volume * _velocity - _level) * 0.01f;
        return (x - _dc) * _amp * _level;
    }

    public void Reset() { _filter.Reset(); _amp = 0f; _attacking = _held = false; _dc = 0f; }
}
