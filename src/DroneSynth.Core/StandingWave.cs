namespace DroneSynth.Core;

/// <summary>
/// Looks for a standing wave: a time after which the whole sound repeats itself. Drones at simple ratios have one, and then their
/// waves, sent both ways along a string, hold still. It listens to the sound rather than reading the knobs, so whatever is playing counts.
/// </summary>
public sealed class StandingWave
{
    /// <summary>How many samples of sound go into one here: 8 kHz is plenty to see repeats with.</summary>
    public const int Thinning = 6;
    public const int Rate = SynthEngine.SampleRate / Thinning, Window = 8192;
    private const int Size = Window * 2, Longest = Window / 2;
    public const float Enough = 0.95f;

    private readonly double[] _re = new double[Size], _im = new double[Size];
    private readonly float[] _match = new float[Longest + 1];

    /// <param name="Heard">False when it is too quiet to tell.</param>
    /// <param name="Period">Length in thinned samples of the shortest repeat, or of the nearest thing to one.</param>
    /// <param name="Match">How alike the sound is after that time, up to 1.</param>
    public readonly record struct Result(bool Heard, float Period, float Match)
    {
        public bool Found => Heard && Match >= Enough;
        public float Hz => Period > 0 ? Rate / Period : 0f;
        public float Milliseconds => Period * 1000f / Rate;
    }

    /// <summary>Needs <see cref="Window"/> samples.</summary>
    public Result Find(ReadOnlySpan<float> x)
    {
        double mean = 0, energy = 0;
        for (int i = 0; i < Window; i++) mean += x[i];
        mean /= Window;
        for (int i = 0; i < Window; i++) { double v = x[i] - mean; _re[i] = v; energy += v * v; }
        if (energy / Window < 1e-7) return default;
        // How alike the sound is to itself after every length of time, all at once
        Array.Clear(_re, Window, Window);
        Array.Clear(_im);
        Transform(_re, _im);
        for (int i = 0; i < Size; i++) (_re[i], _im[i]) = (_re[i] * _re[i] + _im[i] * _im[i], 0);
        Transform(_re, _im);
        double both = 2 * energy;
        for (int lag = 0; lag <= Longest; lag++)
        {
            _match[lag] = (float)(2 * _re[lag] / Size / Math.Max(both, 1e-12));
            double a = x[lag] - mean, b = x[Window - 1 - lag] - mean;
            both -= a * a + b * b;
        }
        // Past the first dip, which is only the sound being like itself a moment ago
        int from = 1;
        while (from < Longest && _match[from] > 0.3f) from++;
        (float At, float Height) Top(int i)
        {
            float a = _match[i - 1], b = _match[i], c = _match[i + 1], bend = a - 2 * b + c, off = bend < -1e-9f ? 0.5f * (a - c) / bend : 0f;
            return (i + off, b - 0.25f * (a - c) * off);
        }
        bool Peak(int i) => _match[i] >= _match[i - 1] && _match[i] > _match[i + 1];
        float best = 0f;
        for (int i = from; i < Longest; i++) if (Peak(i)) best = Math.Max(best, Top(i).Height);
        for (int i = from; i < Longest; i++)
            if (Peak(i) && Top(i) is var top && top.Height >= best - 0.01f) return new(true, top.At, Math.Min(1f, top.Height));
        return new(true, 0f, 0f);
    }

    private static readonly double[] Turn = [.. Enumerable.Range(0, Size / 2).Select(i => Math.Cos(2 * Math.PI * i / Size))];
    private static readonly double[] TurnUp = [.. Enumerable.Range(0, Size / 2).Select(i => -Math.Sin(2 * Math.PI * i / Size))];

    private static void Transform(double[] re, double[] im)
    {
        for (int i = 1, j = 0; i < Size; i++)
        {
            int bit = Size >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int half = 1; half < Size; half *= 2)
            for (int i = 0; i < Size; i += half * 2)
                for (int k = 0, t = 0; k < half; k++, t += Size / 2 / half)
                {
                    int p = i + k, q = p + half;
                    double a = re[q] * Turn[t] - im[q] * TurnUp[t], b = re[q] * TurnUp[t] + im[q] * Turn[t];
                    (re[q], im[q]) = (re[p] - a, im[p] - b);
                    (re[p], im[p]) = (re[p] + a, im[p] + b);
                }
    }

    /// <summary>
    /// The ratios nearest to those given that share a short repeat: fractions with one small number below the line. That is the smallest
    /// that moves no drone more than a quarter tone, or else the one that moves them least.
    /// </summary>
    public static float[] Nearest(IReadOnlyList<float> ratios)
    {
        float[] best = [];
        float least = float.MaxValue;
        foreach (int below in new[] { 1, 2, 3, 4, 5, 6, 8, 12 })
        {
            float[] tuned = [.. ratios.Select(r => MathF.Max(1f, MathF.Round(r * below)) / below)];
            float worst = ratios.Select((r, i) => MathF.Abs(MathF.Log2(tuned[i] / r))).DefaultIfEmpty(0f).Max();
            if (worst < least) (best, least) = (tuned, worst);
            if (worst <= 0.5f / 12f) return tuned;
        }
        return best;
    }
}
