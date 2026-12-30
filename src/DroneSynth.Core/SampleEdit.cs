namespace DroneSynth.Core;

/// <summary>Changes to a sample. Each gives a new one; the old stays as it was, for undo.</summary>
public static class SampleEdit
{
    private const int Least = 32; // frames

    /// <summary>Keeps only a part.</summary>
    public static Sample Trim(Sample s, int from, int to)
    {
        from = Math.Clamp(from, 0, Math.Max(0, s.Frames - Least));
        to = Math.Clamp(to, Math.Min(s.Frames, from + Least), s.Frames);
        var data = s.Data[(from * 2)..(to * 2)];
        // Cutting through a wave clicks, so the new ends are softened over about a millisecond.
        int soft = Math.Min(48, (to - from) / 4);
        for (int i = 0; i < soft; i++)
            for (int c = 0; c < 2; c++)
            {
                if (from > 0) data[i * 2 + c] *= i / (float)soft;
                if (to < s.Frames) data[(to - from - 1 - i) * 2 + c] *= i / (float)soft;
            }
        int a = Math.Max(0, s.LoopStart - from), b = Math.Min(to - from, s.LoopEnd - from);
        return s with { Data = data, LoopStart = b - a >= Least ? a : 0, LoopEnd = !s.Loops ? 0 : b - a >= Least ? b : to - from, Cut = false };
    }

    /// <summary>Takes silence off both ends. The same sample when there is none.</summary>
    public static Sample CutSilence(Sample s)
    {
        float quiet = s.Peak * 0.01f;
        int from = 0, to = s.Frames;
        bool Silent(int i) => MathF.Abs(s.Data[i * 2]) <= quiet && MathF.Abs(s.Data[i * 2 + 1]) <= quiet;
        while (from < to && Silent(from)) from++;
        while (to > from && Silent(to - 1)) to--;
        if (to <= from) return s;
        from = Math.Max(0, from - s.Rate / 500);
        to = Math.Min(s.Frames, to + s.Rate / 100);
        return from == 0 && to == s.Frames ? s : Trim(s, from, to);
    }

    /// <summary>As loud as it can be without distorting.</summary>
    public static Sample Loudest(Sample s)
    {
        float peak = s.Peak;
        return peak < 1e-5f ? s : s with { Data = Array.ConvertAll(s.Data, v => v * (0.97f / peak)) };
    }

    public static Sample Reverse(Sample s)
    {
        int n = s.Frames;
        var data = new float[n * 2];
        for (int i = 0; i < n; i++) (data[i * 2], data[i * 2 + 1]) = (s.Data[(n - 1 - i) * 2], s.Data[(n - 1 - i) * 2 + 1]);
        return s with { Data = data, LoopStart = s.Loops ? n - s.LoopEnd : 0, LoopEnd = s.Loops ? n - s.LoopStart : 0 };
    }

    /// <summary>Rises from silence, or falls to it, over a part.</summary>
    public static Sample Fade(Sample s, int from, int to, bool up)
    {
        var data = (float[])s.Data.Clone();
        for (int i = Math.Max(0, from); i < Math.Min(s.Frames, to); i++)
        {
            float t = (i - from) / (float)Math.Max(1, to - from - 1);
            (data[i * 2], data[i * 2 + 1]) = (data[i * 2] * (up ? t : 1 - t), data[i * 2 + 1] * (up ? t : 1 - t));
        }
        return s with { Data = data };
    }

    /// <summary>Goes round over a part while a note is held; an empty part takes the loop off.</summary>
    public static Sample Loop(Sample s, int from, int to) => to - from < Least ? s with { LoopStart = 0, LoopEnd = 0 } : s with { LoopStart = Math.Max(0, from), LoopEnd = Math.Min(s.Frames, to) };
}
