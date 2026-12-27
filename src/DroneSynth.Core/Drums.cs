namespace DroneSynth.Core;

/// <summary>Eight drums made from oscillators and noise, in the style of early analog drum machines.</summary>
internal sealed class DrumKit(float sampleRate)
{
    private struct Drum
    {
        public float Env, Fall, Sweep, Phase, Phase2, Hz, Level, Velocity, Filter1, Filter2;
        public int Age;
    }

    private static readonly float[] Pan = [0f, 0f, 0.1f, 0.2f, 0.25f, -0.25f, -0.3f, 0.3f];
    private static readonly float[] Metal = [1f, 1.342f, 1.231f, 1.664f, 1.952f, 2.503f];
    private readonly Drum[] _d = new Drum[Groove.DrumCount];
    private readonly float[] _metal = new float[Metal.Length];
    private readonly float _sweepFall = MathF.Exp(-1f / (0.02f * sampleRate)), _burstFall = MathF.Exp(-1f / (0.004f * sampleRate));
    private Noise _noise = new(20931);

    /// <summary>Level, tuning and decay of one drum, all 0..1.</summary>
    public void Set(int drum, float level, float tune, float decay)
    {
        ref var d = ref _d[drum];
        d.Level = level * level * 1.5f;
        var (low, high, shortest, longest) = drum switch
        {
            0 => (32f, 90f, 0.10f, 1.6f),
            1 => (110f, 330f, 0.06f, 0.7f),
            2 => (600f, 2000f, 0.08f, 0.8f),
            3 => (250f, 600f, 0.02f, 0.25f),
            4 => (250f, 600f, 0.15f, 1.5f),
            5 => (55f, 240f, 0.12f, 1.2f),
            6 => (900f, 2600f, 0.015f, 0.12f),
            _ => (350f, 900f, 0.08f, 1.0f),
        };
        d.Hz = Params.Exp(tune, low, high);
        d.Fall = MathF.Exp(-4.6f / (Params.Exp(decay, shortest, longest) * sampleRate)); // down to 1% in that time
    }

    public void Trigger(int drum, float velocity)
    {
        ref var d = ref _d[drum];
        d.Env = d.Sweep = 1f;
        d.Velocity = velocity;
        d.Age = 0;
        if (drum is not (3 or 4)) d.Phase = d.Phase2 = 0f;
        if (drum == 3) _d[4].Env = 0f; // closing the hat stops the open one
    }

    /// <summary>Fills in this sample's output of every drum.</summary>
    public void Step(Span<float> left, Span<float> right)
    {
        // The hats share six clashing oscillators; the one that is sounding sets their pitch.
        if (_d[3].Env >= 1e-4f || _d[4].Env >= 1e-4f)
        {
            float hz = _d[4].Env >= 1e-4f ? _d[4].Hz : _d[3].Hz;
            for (int k = 0; k < Metal.Length; k++)
            {
                _metal[k] += hz * Metal[k] / sampleRate;
                _metal[k] -= MathF.Floor(_metal[k]);
            }
        }
        for (int i = 0; i < _d.Length; i++)
        {
            ref var d = ref _d[i];
            left[i] = right[i] = 0f;
            if (d.Env < 1e-4f) continue;
            float x = Voice(i, ref d) * d.Level * d.Velocity * MathF.Min(1f, ++d.Age / 24f); // half a millisecond in, no click
            d.Env *= d.Fall;
            d.Sweep *= _sweepFall;
            left[i] = x * (1f - MathF.Max(0f, Pan[i]));
            right[i] = x * (1f + MathF.Min(0f, Pan[i]));
        }
    }

    private float Sine(ref float phase, float hz)
    {
        phase += hz / sampleRate;
        phase -= MathF.Floor(phase);
        return MathF.Sin(phase * 2f * MathF.PI);
    }

    private float Coef(float hz) => 1f - MathF.Exp(-2f * MathF.PI * hz / sampleRate);
    private static float LowPass(ref float state, float x, float coef) => state += (x - state) * coef;
    private static float HighPass(ref float state, float x, float coef) => x - LowPass(ref state, x, coef);

    private float Voice(int i, ref Drum d)
    {
        switch (i)
        {
            case 0:
                float body = Sine(ref d.Phase, d.Hz * (1f + 4.5f * d.Sweep * d.Sweep));
                return MathF.Tanh(1.8f * body * d.Env) * 0.9f + _noise.Next() * d.Sweep * d.Sweep * d.Sweep * 0.12f;
            case 1:
                float tone = Sine(ref d.Phase, d.Hz * (1f + 0.5f * d.Sweep)) + 0.6f * Sine(ref d.Phase2, d.Hz * 1.83f);
                return tone * d.Env * d.Env * 0.35f + HighPass(ref d.Filter1, _noise.Next(), Coef(1200)) * d.Env * 0.5f;
            case 2:
                // Three quick bursts, then the tail
                int burst = (int)(0.011f * sampleRate), age = d.Age;
                float env = age < burst * 3 ? MathF.Pow(_burstFall, age % burst) : d.Env;
                float n = HighPass(ref d.Filter1, _noise.Next(), Coef(d.Hz * 0.7f));
                return LowPass(ref d.Filter2, n, Coef(d.Hz * 2.2f)) * env * 2.5f;
            case 3 or 4:
                float m = 0f;
                foreach (float phase in _metal) m += phase < 0.5f ? 1f : -1f;
                m = HighPass(ref d.Filter1, m * 0.2f + _noise.Next() * 0.4f, Coef(6500));
                return HighPass(ref d.Filter2, m, Coef(6500)) * d.Env * 2.6f;
            case 5:
                return MathF.Tanh(1.3f * Sine(ref d.Phase, d.Hz * (1f + 0.9f * d.Sweep)) * d.Env) * 1.05f;
            case 6:
                return (Sine(ref d.Phase, d.Hz) + 0.7f * Sine(ref d.Phase2, d.Hz * 0.31f)) * d.Env * 0.5f;
            default:
                float a = Sine(ref d.Phase, d.Hz) > 0 ? 1f : -1f, b = Sine(ref d.Phase2, d.Hz * 1.48f) > 0 ? 1f : -1f;
                return LowPass(ref d.Filter2, HighPass(ref d.Filter1, a + b, Coef(d.Hz)), Coef(d.Hz * 5f)) * d.Env * 0.3f;
        }
    }

    public void Reset() => Array.Clear(_d);
}
