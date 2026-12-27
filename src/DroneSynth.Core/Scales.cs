namespace DroneSynth.Core;

/// <summary>Scales for the pitch lock.</summary>
public static class Scales
{
    public static readonly string[] Names = ["OFF", "CHROM", "MAJOR", "MINOR", "DORIA", "PENT+", "PENT-", "5THS"];
    public static readonly string[] Roots = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private static readonly int[][] Notes =
    [
        [], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11], [0, 2, 4, 5, 7, 9, 11], [0, 2, 3, 5, 7, 8, 10],
        [0, 2, 3, 5, 7, 9, 10], [0, 2, 4, 7, 9], [0, 3, 5, 7, 10], [0, 7],
    ];

    public static float MidiHz(int midi) => 440f * MathF.Pow(2f, (midi - 69) / 12f);

    /// <summary>The nearest scale note to a MIDI note; unchanged when the scale is off.</summary>
    public static int SnapMidi(int midi, int scale, int root) => scale == 0 ? midi
        : (int)MathF.Round(69 + 12 * (Snap(MathF.Log2(440f) + (midi - 69) / 12f, scale, root) - MathF.Log2(440f)));

    private static readonly float C0 = MathF.Log2(440f) - 4.75f;

    /// <summary>Moves a pitch, given as log2 of its frequency, to the nearest note of the scale.</summary>
    public static float Snap(float log2Hz, int scale, int root)
    {
        if (scale == 0) return log2Hz;
        float semis = (log2Hz - C0) * 12f - root;
        int octave = (int)MathF.Floor(semis / 12f);
        float within = semis - octave * 12f, best = float.MaxValue;
        foreach (int n in Notes[scale])
            for (int shift = 0; shift <= 12; shift += 12) // the root above may be nearest
                if (MathF.Abs(n + shift - within) < MathF.Abs(best - within)) best = n + shift;
        return C0 + (octave * 12f + best + root) / 12f;
    }
}

public static class NoteNames
{
    private static readonly string[] Names = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    public static string Of(int midi) => $"{Names[((midi % 12) + 12) % 12]}{(int)Math.Floor(midi / 12.0) - 1}";
    public static string WithCents(float hz)
    {
        float n = 69 + 12 * MathF.Log2(hz / 440f);
        int near = (int)MathF.Round(n), cents = (int)MathF.Round((n - near) * 100);
        return $"{Of(near)} {(cents >= 0 ? "+" : "")}{cents}c";
    }
}
