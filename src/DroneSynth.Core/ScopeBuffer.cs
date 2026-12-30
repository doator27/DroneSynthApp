namespace DroneSynth.Core;

/// <summary>Ring of recent samples, written by the audio thread and read by the displays.</summary>
public sealed class ScopeBuffer(Listening? listening = null)
{
    public const int Size = 1 << 17; // 2.7 s, for headphones that are far behind
    private readonly float[] _data = new float[Size];
    private int _pos;

    public void Write(float v)
    {
        _data[_pos & (Size - 1)] = v;
        _pos++;
    }

    /// <summary>Copies the samples heard most recently, oldest first.</summary>
    public void Latest(Span<float> dest)
    {
        int start = Volatile.Read(ref _pos) - dest.Length - Math.Min(listening?.Behind ?? 0, Size - dest.Length - SynthEngine.SampleRate / 10);
        for (int i = 0; i < dest.Length; i++) dest[i] = _data[(start + i) & (Size - 1)];
    }
}

/// <summary>Windowed FFT giving levels in dB per bin.</summary>
public sealed class Spectrum
{
    public const int Size = 8192;
    private readonly float[] _in = new float[Size], _window = new float[Size];
    private readonly double[] _re = new double[Size], _im = new double[Size];
    public float[] Db { get; } = new float[Size / 2];

    public Spectrum()
    {
        for (int i = 0; i < Size; i++) _window[i] = 0.5f - 0.5f * MathF.Cos(2 * MathF.PI * i / (Size - 1));
    }

    public void Analyze(ScopeBuffer source)
    {
        source.Latest(_in);
        Analyze(_in);
    }

    public void Analyze(ReadOnlySpan<float> samples)
    {
        int bits = System.Numerics.BitOperations.Log2(Size);
        for (int i = 0; i < Size; i++)
        {
            int r = 0;
            for (int b = 0; b < bits; b++) if ((i & (1 << b)) != 0) r |= 1 << (bits - 1 - b);
            _re[r] = samples[i] * _window[i];
            _im[r] = 0;
        }
        for (int len = 2; len <= Size; len <<= 1)
        {
            double a = -2 * Math.PI / len, wr = Math.Cos(a), wi = Math.Sin(a);
            for (int i = 0; i < Size; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int p = i + k, q = p + len / 2;
                    double tr = _re[q] * cr - _im[q] * ci, ti = _re[q] * ci + _im[q] * cr;
                    _re[q] = _re[p] - tr; _im[q] = _im[p] - ti;
                    _re[p] += tr; _im[p] += ti;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
        for (int i = 0; i < Db.Length; i++)
        {
            double m = Math.Sqrt(_re[i] * _re[i] + _im[i] * _im[i]) / (Size / 4.0);
            Db[i] = (float)(20 * Math.Log10(m + 1e-9));
        }
    }
}
