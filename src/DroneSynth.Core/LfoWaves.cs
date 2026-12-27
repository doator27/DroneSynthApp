namespace DroneSynth.Core;

/// <summary>
/// The 14 LFO waveforms. The manual names them and draws small icons but gives no formulas,
/// so the exact curves (especially the square "patterns") are an interpretation.
/// </summary>
public static class LfoWaves
{
    public static readonly string[] Names1 = ["OFF", "TRI", "SQR", "SAW", "ROUND", "2xTRI", "2xEXP", "4xPAT"];
    public static readonly string[] Names2 = ["OFF", "TRI90", "SQR90", "EXP", "LOGTR", "2xSAW", "2xPAT", "4xEXP"];

    private static readonly float[] Pattern4 = [-1f, 0f, -0.33f, 1f, -0.33f, 1f, 0f, -1f];
    private static readonly float[] Pattern2 = [-1f, 0.33f, -0.33f, 1f];

    /// <summary>Output -1..+1 of tap 1 or 2 for a phase in 0..1.</summary>
    public static float Eval(int tap, int wave, float p)
    {
        if (tap == 1)
            return wave switch
            {
                1 => Tri(p),
                2 => Sqr(p),
                3 => 1f - 2f * p,
                4 => 1f - 2f * p * p,
                5 => Tri(Frac(p * 2f)),
                6 => UpDown(p, 2),
                7 => Pattern4[(int)(p * 8f) & 7],
                _ => 0f,
            };
        return wave switch
        {
            1 => Tri(Frac(p + 0.25f)),
            2 => Sqr(Frac(p + 0.25f)),
            3 => 2f * Decay(p) - 1f,
            4 => LogTri(p),
            5 => 1f - 2f * Frac(p * 2f),
            6 => Pattern2[(int)(Frac(p * 2f) * 4f) & 3],
            7 => UpDown(p, 4),
            _ => 0f,
        };
    }

    private static float Frac(float x) => x - MathF.Floor(x);
    private static float Tri(float p) => 1f - 4f * MathF.Abs(p - 0.5f);
    private static float Sqr(float p) => p < 0.5f ? 1f : -1f;
    /// <summary>Exponential fall from 1 to 0 over the cycle.</summary>
    private static float Decay(float p) => (MathF.Exp(-5f * p) - 0.0067379f) / 0.9932621f;
    private static float LogTri(float p)
    {
        float t = Tri(p);
        return MathF.Sign(t) * MathF.Sqrt(MathF.Abs(t));
    }
    /// <summary>Exponential teeth that alternate between pointing up and pointing down.</summary>
    private static float UpDown(float p, int speed)
    {
        float x = p * speed;
        int tooth = (int)x;
        float d = Decay(x - tooth);
        return (tooth & 1) == 0 ? d : -d;
    }
}
