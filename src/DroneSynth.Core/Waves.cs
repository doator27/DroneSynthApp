using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DroneSynth.Core;

/// <summary>
/// The shapes any drone, synth line or LFO can be given: the built-in ones, and the user's own drawings.
/// A shape is one cycle as <see cref="Points"/> heights from -1 to 1, and is never changed in place.
/// </summary>
public static class Waves
{
    public const int Points = 256, Mine = 8;
    /// <summary>What can have a shape, in the order of <see cref="ParamId.WaveShape1"/> and on.</summary>
    public static readonly string[] Parts = ["Drone I", "Drone II", "Bass", "Lead", "Chords", "LFO I", "LFO II"];
    public const int FirstLine = 2, FirstLfo = 5;
    /// <summary>From here on, parts are the drones after the second.</summary>
    public const int FirstMore = 7;
    /// <summary>From here on, their LFOs. The place just before stands for all of those at once.</summary>
    public const int FirstMoreLfo = FirstMore + MoreDrone.Most + 1, AllMoreLfos = FirstMoreLfo - 1;

    private static readonly (string Name, Func<float, float> At)[] BuiltIn =
    [
        ("SINE", Sin), ("TRIANGLE", p => LfoWaves.Eval(1, 1, p)), ("SQUARE", p => p < 0.5f ? 1f : -1f), ("PULSE", p => p < 0.2f ? 1f : -1f), ("SAW", p => 2f * p - 1f),
        ("ROUND", p => LfoWaves.Eval(1, 4, p)), ("EXPO", p => LfoWaves.Eval(2, 3, p)), ("LOG TRI", p => LfoWaves.Eval(2, 4, p)), ("2xTRI", p => LfoWaves.Eval(1, 5, p)), ("2xSAW", p => LfoWaves.Eval(2, 5, p)),
        ("2xEXP", p => LfoWaves.Eval(1, 6, p)), ("4xEXP", p => LfoWaves.Eval(2, 7, p)), ("2xPAT", p => LfoWaves.Eval(2, 6, p)), ("4xPAT", p => LfoWaves.Eval(1, 7, p)),
        ("ORGAN", p => 0.5f * Sin(p) + 0.35f * Sin(2 * p) + 0.25f * Sin(4 * p) + 0.15f * Sin(8 * p)), ("VOICE", p => Sin(p) * 0.35f + Sin(5 * p) * 0.45f + Sin(6 * p) * 0.3f + Sin(17 * p) * 0.1f),
        ("REED", p => MathF.Tanh(3f * Sin(p) + 1.5f * Sin(2 * p) + 0.8f)), ("BELL", p => 0.5f * Sin(p) + 0.35f * Sin(7 * p) + 0.2f * Sin(11 * p)),
    ];
    private static float Sin(float p) => MathF.Sin(p * MathF.Tau);

    /// <summary>The choices: the instrument's own wave, the built-in shapes, then the drawn ones.</summary>
    public static readonly string[] Names = ["OWN", .. BuiltIn.Select(b => b.Name), .. Enumerable.Range(1, Mine).Select(n => $"MINE {n}")];
    public static int FirstMine => BuiltIn.Length + 1;

    private static readonly float[][] Shapes = [.. BuiltIn.Select(b => Sample(b.At))];
    private static readonly Lazy<WaveTable>[] Tables = [.. Shapes.Select(s => new Lazy<WaveTable>(() => new(s)))];
    public static readonly float[] Sine = Shapes[0];

    public static float[] Sample(Func<float, float> at) => [.. Enumerable.Range(0, Points).Select(i => Math.Clamp(at((i + 0.5f) / Points), -1f, 1f))];
    /// <summary>A built-in shape's points; an option from 1 up to <see cref="FirstMine"/>.</summary>
    public static float[] Shape(int option) => Shapes[option - 1];
    internal static WaveTable Table(int option) => Tables[option - 1].Value;

    /// <summary>The height at a phase of 0..1.</summary>
    public static float At(float[] shape, float p)
    {
        float x = p * Points - 0.5f;
        if (x < 0f) x += Points;
        int i = (int)x;
        float a = shape[i & (Points - 1)], b = shape[(i + 1) & (Points - 1)];
        return a + (b - a) * (x - i);
    }

    /// <summary>The wave a drone or line makes by itself with its shape knob at x: square, triangle or saw, or between them.</summary>
    public static float[] Own(float x) => Sample(p =>
    {
        float tri = 1f - 4f * MathF.Abs(p - 0.5f);
        return x < 0.5f ? (p < 0.5f ? 0.8f : -0.8f) * (1f - 2f * x) + tri * 2f * x : tri * (2f - 2f * x) + (2f * p - 1f) * (2f * x - 1f);
    });

    // ---- Changing a drawing ---------------------------------------------------------------------------------

    /// <summary>Draws a straight line between two places, each a phase of 0..1 and a height.</summary>
    public static float[] Draw(float[] shape, float x0, float y0, float x1, float y1)
    {
        var s = (float[])shape.Clone();
        if (x0 > x1) (x0, y0, x1, y1) = (x1, y1, x0, y0);
        int from = Math.Clamp((int)(x0 * Points), 0, Points - 1), to = Math.Clamp((int)(x1 * Points), 0, Points - 1);
        for (int i = from; i <= to; i++) s[i] = Math.Clamp(to == from ? y1 : y0 + (y1 - y0) * (i - from) / (to - from), -1f, 1f);
        return s;
    }

    /// <summary>Rounds the corners a little.</summary>
    public static float[] Smooth(float[] shape)
    {
        const int reach = 5;
        return [.. Enumerable.Range(0, Points).Select(i => Enumerable.Range(-reach, 2 * reach + 1).Sum(d => shape[(i + d + Points) % Points]) / (2 * reach + 1))];
    }
    public static float[] Flip(float[] shape) => [.. shape.Select(v => -v)];
    /// <summary>Two cycles where there was one, so an octave higher.</summary>
    public static float[] Double(float[] shape) => [.. Enumerable.Range(0, Points).Select(i => shape[i * 2 % Points])];
    public static float[] Random(Random r)
    {
        var parts = Enumerable.Range(1, 10).Select(n => (n, Level: (float)(r.NextDouble() * r.NextDouble()) / MathF.Sqrt(n), At: (float)r.NextDouble())).ToArray();
        float edge = r.Next(3) == 0 ? 2f : 0f;
        var s = Sample(p => 0f);
        for (int i = 0; i < Points; i++) s[i] = parts.Sum(h => h.Level * Sin(h.n * (i + 0.5f) / Points + h.At));
        float most = Math.Max(0.01f, s.Max(MathF.Abs));
        return [.. s.Select(v => Math.Clamp(v / most * (1f + edge), -1f, 1f))];
    }

    // ---- Files ----------------------------------------------------------------------------------------------

    public static string ToText(float[] shape) => Convert.ToBase64String(MemoryMarshal.AsBytes<short>(shape.Select(v => (short)MathF.Round(v * 32000f)).ToArray()));
    /// <summary>Null for text that isn't a shape.</summary>
    public static float[]? FromText(string? text)
    {
        var bytes = new byte[Points * 2];
        if (text is null || !Convert.TryFromBase64String(text, bytes, out int n) || n != bytes.Length) return null;
        return [.. MemoryMarshal.Cast<byte, short>(bytes).ToArray().Select(v => Math.Clamp(v / 32000f, -1f, 1f))];
    }
}

/// <summary>
/// A shape ready to be played at any pitch: the same cycle ten times over, each with half as many overtones as the one before,
/// so that high notes don't turn harsh with overtones the sample rate can't hold.
/// </summary>
public sealed class WaveTable
{
    public const int Size = 2048, Levels = 10, Overtones = 512;
    private readonly float[][] _levels = new float[Levels][];
    internal float[] this[int level] => _levels[level];
    internal static readonly float[] Sine = [.. Enumerable.Range(0, Size + 2).Select(i => MathF.Sin(i * MathF.Tau / Size))];

    public WaveTable(float[] shape)
    {
        var (re, im) = (new float[Size], new float[Size]);
        for (int i = 0; i < Size; i++) re[i] = Waves.At(shape, i / (float)Size);
        float mean = re.Average();
        for (int i = 0; i < Size; i++) re[i] -= mean;
        // As loud as the other waves, however small it is drawn. A flat line is silence.
        float peak = re.Max(MathF.Abs), rms = MathF.Sqrt(re.Sum(v => v * v) / Size), gain = peak < 0.01f ? 0f : Math.Min(1f / peak, 0.65f / rms);
        Transform(re, im);
        for (int level = 0; level < Levels; level++)
        {
            int keep = Overtones >> level;
            var (a, b) = (new float[Size], new float[Size]);
            for (int n = 1; n <= keep; n++)
            {
                (a[n], b[n]) = (re[n], -im[n]);
                (a[Size - n], b[Size - n]) = (re[Size - n], -im[Size - n]);
            }
            Transform(a, b); // backwards, as the sign of im was turned round
            var t = _levels[level] = new float[Size + 2];
            for (int i = 0; i < Size + 2; i++) t[i] = a[i % Size] / Size * gain;
        }
    }

    /// <summary>The level to play a pitch with, given in cycles per sample at the plain sample rate.</summary>
    internal static int LevelFor(float dt)
    {
        int level = 0;
        while (level < Levels - 1 && (Overtones >> level) * dt > 0.45f) level++;
        return level;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static float Read(float[] table, float p)
    {
        float x = p * Size;
        int i = (int)x;
        ref float at = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(table), i);
        return at + (Unsafe.Add(ref at, 1) - at) * (x - i);
    }

    /// <summary>Fast Fourier transform in place.</summary>
    private static void Transform(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int half = 1; half < n; half *= 2)
            for (int k = 0; k < half; k++)
            {
                float c = Turn[Size / 4 + k * (Size / 2 / half)], s = -Turn[k * (Size / 2 / half)];
                for (int i = k; i < n; i += half * 2)
                {
                    int j = i + half;
                    float x = re[j] * c - im[j] * s, y = re[j] * s + im[j] * c;
                    (re[j], im[j]) = (re[i] - x, im[i] - y);
                    (re[i], im[i]) = (re[i] + x, im[i] + y);
                }
            }
    }
    private static readonly float[] Turn = [.. Enumerable.Range(0, Size + 1).Select(i => MathF.Sin(i * MathF.Tau / Size))];
}

/// <summary>Moves an oscillator from one wave to another over a few hundredths of a second, so a change doesn't click. Null is the oscillator's own wave.</summary>
internal struct WaveFade
{
    public WaveTable? From, To;
    public float Mix;
    public readonly bool Plain => From is null && To is null;

    public void Update(WaveTable? wanted, float step)
    {
        if (ReferenceEquals(From, To))
        {
            if (ReferenceEquals(To, wanted)) return;
            (To, Mix) = (wanted, 0f);
        }
        Mix += step;
        if (Mix >= 1f) (From, Mix) = (To, 0f);
    }
}
