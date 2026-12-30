namespace DroneSynth.Core;

/// <summary>Thirteen drums made from oscillators and noise. Each can come from any of six kits.</summary>
internal sealed class DrumKit(float sampleRate)
{
    private struct Drum
    {
        public float Env, Fall, Sweep, Phase, Phase2, Hz, Level, Velocity, Filter1, Filter2, Held;
        public int Age, Sound;
    }

    /// <summary>What sets a kit apart, against 1 for the classic one: pitch drop, noise, drive, brightness, body, and how coarse the sound is.</summary>
    private readonly record struct Style(float Sweep, float Noise, float Drive, float Bright, float Body, int Crush);

    public static readonly string[] Names = ["CLASSIC", "808", "909", "ACOUSTIC", "LO-FI", "INDUSTRIAL"];
    private static readonly Style[] Styles =
    [
        new(1f, 1f, 1f, 1f, 1f, 0), new(0.35f, 0.35f, 0.7f, 1.1f, 1.3f, 0), new(1.35f, 1.5f, 1.5f, 0.9f, 0.8f, 0),
        new(0.45f, 1.5f, 0.75f, 0.6f, 0.7f, 0), new(0.8f, 1.1f, 1.6f, 0.45f, 1f, 7), new(2f, 2f, 5f, 0.7f, 1.3f, 3),
    ];

    private static readonly float[] Pan = [0f, 0f, 0.1f, 0.2f, 0.25f, -0.25f, -0.3f, 0.3f, -0.4f, 0.05f, -0.2f, 0.35f, 0.2f];
    private static readonly float[] Metal = [1f, 1.342f, 1.231f, 1.664f, 1.952f, 2.503f];
    private static readonly float[] Plate = [1f, 1.483f, 1.932f, 2.546f, 2.63f, 3.897f]; // cymbals clash more than hats
    private readonly Drum[] _d = new Drum[Groove.DrumCount];
    private readonly float[] _metal = new float[Metal.Length], _crash = new float[Plate.Length], _ride = new float[Plate.Length], _foot = new float[Metal.Length];
    private readonly float _sweepFall = MathF.Exp(-1f / (0.02f * sampleRate)), _burstFall = MathF.Exp(-1f / (0.004f * sampleRate));
    private Noise _noise = new(20931);

    /// <summary>Level, tuning and decay of one drum, all 0..1, and the kit it comes from.</summary>
    public void Set(int drum, float level, float tune, float decay, int sound)
    {
        ref var d = ref _d[drum];
        d.Level = level * level * 1.5f;
        d.Sound = sound;
        var (low, high, shortest, longest) = drum switch
        {
            Groove.Kick => (32f, 90f, 0.10f, 1.6f),
            Groove.Snare => (110f, 330f, 0.06f, 0.7f),
            Groove.Clap => (600f, 2000f, 0.08f, 0.8f),
            Groove.Hat => (250f, 600f, 0.02f, 0.25f),
            Groove.OpenHat => (250f, 600f, 0.15f, 1.5f),
            Groove.Tom => (55f, 240f, 0.12f, 1.2f),
            Groove.LowTom => (38f, 165f, 0.15f, 1.4f),
            Groove.HighTom => (85f, 370f, 0.10f, 1.0f),
            Groove.Rim => (900f, 2600f, 0.015f, 0.12f),
            Groove.Crash => (180f, 520f, 0.5f, 5f),
            Groove.Pedal => (200f, 480f, 0.03f, 0.6f),
            Groove.Ride => (260f, 700f, 0.3f, 3.5f),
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
        if (drum is not (Groove.Hat or Groove.OpenHat or Groove.Crash or Groove.Ride or Groove.Pedal)) d.Phase = d.Phase2 = 0f;
        if (drum is Groove.Hat or Groove.Pedal) _d[Groove.OpenHat].Env = 0f; // closing the hat, by stick or foot, stops the open one
    }

    /// <summary>Stops the open hat, for a closed one that is a sample.</summary>
    public void Close() => _d[Groove.OpenHat].Env = 0f;

    /// <summary>Fills in this sample's output of every drum.</summary>
    public void Step(Span<float> left, Span<float> right)
    {
        // The hats share six clashing oscillators; the one that is sounding sets their pitch.
        if (_d[3].Env >= 1e-4f || _d[4].Env >= 1e-4f) Turn(_metal, Metal, _d[4].Env >= 1e-4f ? _d[4].Hz : _d[3].Hz);
        if (_d[Groove.Pedal].Env >= 1e-4f) Turn(_foot, Metal, _d[Groove.Pedal].Hz);
        if (_d[Groove.Crash].Env >= 1e-4f) Turn(_crash, Plate, _d[Groove.Crash].Hz);
        if (_d[Groove.Ride].Env >= 1e-4f) Turn(_ride, Plate, _d[Groove.Ride].Hz);
        for (int i = 0; i < _d.Length; i++)
        {
            ref var d = ref _d[i];
            left[i] = right[i] = 0f;
            if (d.Env < 1e-4f) continue;
            ref readonly var style = ref Styles[d.Sound];
            float x = Voice(i, ref d, style);
            if (d.Sound > 0) x = Finish(x, ref d, style);
            x *= d.Level * d.Velocity * MathF.Min(1f, ++d.Age / 24f); // half a millisecond in, no click
            d.Env *= d.Fall;
            d.Sweep *= _sweepFall;
            left[i] = x * (1f - MathF.Max(0f, Pan[i]));
            right[i] = x * (1f + MathF.Min(0f, Pan[i]));
        }
    }

    private void Turn(float[] phases, float[] ratios, float hz)
    {
        for (int k = 0; k < ratios.Length; k++)
        {
            phases[k] += hz * ratios[k] / sampleRate;
            phases[k] -= MathF.Floor(phases[k]);
        }
    }

    /// <summary>Drive, and the steps of an old sampler.</summary>
    private static float Finish(float x, ref Drum d, in Style style)
    {
        if (style.Drive > 1f) x = Fast.Tanh(x * style.Drive) / MathF.Sqrt(style.Drive);
        if (style.Crush == 0) return x;
        if (d.Age % style.Crush == 0) d.Held = MathF.Round(x * 24f) / 24f;
        return d.Held;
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
    private static float Clash(float[] phases)
    {
        float m = 0f;
        foreach (float phase in phases) m += phase < 0.5f ? 1f : -1f;
        return m;
    }

    private float Voice(int i, ref Drum d, in Style s)
    {
        switch (i)
        {
            case Groove.Kick:
                float body = Sine(ref d.Phase, d.Hz * (1f + 4.5f * s.Sweep * d.Sweep * d.Sweep));
                return Fast.Tanh(1.8f * MathF.Min(1f, s.Drive) * body * d.Env) * 0.9f + _noise.Next() * d.Sweep * d.Sweep * d.Sweep * 0.12f * s.Noise;
            case Groove.Snare:
                float tone = Sine(ref d.Phase, d.Hz * (1f + 0.5f * s.Sweep * d.Sweep)) + 0.6f * Sine(ref d.Phase2, d.Hz * 1.83f);
                return tone * d.Env * d.Env * 0.35f * s.Body + HighPass(ref d.Filter1, _noise.Next(), Coef(1200 * s.Bright)) * d.Env * 0.5f * s.Noise;
            case Groove.Clap:
                // Three quick bursts, then the tail
                int burst = (int)(0.011f * sampleRate), age = d.Age;
                float env = age < burst * 3 ? MathF.Pow(_burstFall, age % burst) : d.Env;
                float n = HighPass(ref d.Filter1, _noise.Next(), Coef(d.Hz * 0.7f * s.Bright));
                return LowPass(ref d.Filter2, n, Coef(d.Hz * 2.2f * s.Bright)) * env * 2.5f;
            case Groove.Hat or Groove.OpenHat:
                float m = HighPass(ref d.Filter1, Clash(_metal) * 0.2f * s.Body + _noise.Next() * 0.4f * s.Noise, Coef(6500 * s.Bright));
                return HighPass(ref d.Filter2, m, Coef(6500 * s.Bright)) * d.Env * 2.6f;
            case Groove.Pedal:
                // Two cymbals pressed together: darker and softer than the stick, with a little of the stand's thump
                float close = MathF.Min(1f, d.Age / (0.003f * sampleRate));
                float chick = HighPass(ref d.Filter1, Clash(_foot) * 0.17f * s.Body + _noise.Next() * 0.4f * s.Noise, Coef(3400 * s.Bright));
                return LowPass(ref d.Filter2, chick, Coef(9000 * s.Bright)) * close * d.Env * d.Env * 1.5f + Sine(ref d.Phase, d.Hz * 0.6f) * d.Sweep * d.Sweep * 0.14f;
            case Groove.Tom or Groove.LowTom or Groove.HighTom:
                float skin = Fast.Tanh(1.3f * Sine(ref d.Phase, d.Hz * (1f + 0.9f * s.Sweep * d.Sweep)) * d.Env) * 1.05f;
                return d.Sound == 0 ? skin : skin + LowPass(ref d.Filter1, _noise.Next(), Coef(d.Hz * 8f * s.Bright)) * d.Env * d.Env * 0.35f * s.Noise;
            case Groove.Rim:
                return (Sine(ref d.Phase, d.Hz * s.Bright) + 0.7f * s.Body * Sine(ref d.Phase2, d.Hz * 0.31f)) * d.Env * 0.5f;
            case Groove.Crash:
                // Bright noise over clashing metal, brightest at the strike
                float c = HighPass(ref d.Filter1, Clash(_crash) * 0.12f * s.Body + _noise.Next() * 0.55f * s.Noise, Coef(2600 * s.Bright));
                return c * (0.75f * d.Env + 0.5f * d.Sweep);
            case Groove.Ride:
                // The stick's ping, then a long quiet wash
                float ping = Sine(ref d.Phase, d.Hz * 6.1f) + 0.6f * Sine(ref d.Phase2, d.Hz * 9.47f);
                float wash = HighPass(ref d.Filter1, Clash(_ride) * 0.13f * s.Body + _noise.Next() * 0.16f * s.Noise, Coef(4800 * s.Bright));
                return wash * d.Env * 1.1f + ping * d.Env * d.Env * d.Env * 0.16f + ping * d.Sweep * 0.12f;
            default:
                float a = Sine(ref d.Phase, d.Hz) > 0 ? 1f : -1f, b = Sine(ref d.Phase2, d.Hz * 1.48f) > 0 ? 1f : -1f;
                return LowPass(ref d.Filter2, HighPass(ref d.Filter1, a + b, Coef(d.Hz)), Coef(d.Hz * 5f * s.Bright)) * d.Env * 0.3f;
        }
    }

    public void Reset() => Array.Clear(_d);
}
