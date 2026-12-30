namespace DroneSynth.Core;

/// <summary>
/// A kind of triplet: three notes, evenly spread, in the time of two. The second and third fall between the 64ths, so they are kept on the 64th
/// before their place with how many thirds of a 64th they come later. Each stays a note of its own.
/// </summary>
/// <param name="Span">How long the three last together, in 64ths.</param>
public sealed record Triplet(string Name, int Span, string About)
{
    /// <summary>Every kind, from the slowest. The quickest comes between 32nds and 64ths.</summary>
    public static readonly Triplet[] All =
    [
        new("1/2", 64, "3 in a bar"), new("1/4", 32, "3 in 2 beats"), new("1/8", 16, "3 in a beat"), new("1/16", 8, "3 in ½ beat"), new("1/32", 4, "3 in ¼ beat"),
    ];
    /// <summary>What the three notes do, in steps of the scale.</summary>
    public static readonly (string Name, int[] Steps)[] Shapes = [("Same", [0, 0, 0]), ("Up", [0, 1, 2]), ("Down", [0, -1, -2]), ("Chord", [0, 2, 4]), ("Up, back", [0, 1, 0])];

    /// <summary>Where the first, second or third note goes: a 64th, and the thirds of one it comes later.</summary>
    public (int Tick, int Late) Place(int start, int note) => (start + note * Span / 3, note * Span % 3);

    /// <summary>The triplet a note belongs to and where that starts, or null. One of its three notes may have been taken out.
    /// Nothing else may play meanwhile, or notes of different triplets would be taken for one.</summary>
    public static (int Start, Triplet Kind)? Find(Pattern p, int track, int tick)
    {
        if (tick < 0 || p.IsEmptyAt(track, tick)) return null;
        int at = tick * 3 + p.LateOf(track, tick), end = p.EndOf(track);
        for (int need = 3; need >= 2; need--) // whole ones first: two notes of a slow triplet can be those of a quicker one
        for (int i = All.Length - 1; i >= 0; i--)
            for (int which = 0; which < 3; which++)
            {
                int start = at - which * All[i].Span;
                if (start < 0 || start % 3 != 0 || start / 3 + All[i].Span > end) continue;
                int there = 0;
                for (int n = 0; n < 3; n++)
                    if (All[i].Place(start / 3, n) is var (t, late) && !p.IsEmptyAt(track, t) && p.LateOf(track, t) == late) there++;
                if (there < need) continue;
                for (int t = start / 3; t < start / 3 + All[i].Span; t++) if (!p.IsEmptyAt(track, t)) there--;
                if (there == 0) return (start / 3, All[i]);
            }
        return null;
    }
}
