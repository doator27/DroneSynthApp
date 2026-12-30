namespace DroneSynth.Core;

/// <summary>A time signature for one instrument. Bar is its length and Beat the length of a beat, both in 64ths.</summary>
public sealed record Meter(string Name, int Bar, int Beat)
{
    /// <summary>The ones always offered. The first entry has no signature of its own and follows the bar everyone shares.</summary>
    public static readonly Meter[] All =
    [
        new("Bar", Groove.Ticks, 16),
        new("2/4", 32, 16), new("3/4", 48, 16), new("4/4", 64, 16), new("5/4", 80, 16), new("6/4", 96, 16), new("7/4", 112, 16),
        new("3/8", 24, 8), new("5/8", 40, 8), new("6/8", 48, 24), new("7/8", 56, 8), new("9/8", 72, 24), new("11/8", 88, 8), new("12/8", 96, 24),
        new("5/16", 20, 4), new("7/16", 28, 4), new("9/16", 36, 4), new("11/16", 44, 4), new("13/16", 52, 4), new("15/16", 60, 4),
    ];
    /// <summary>What the lower number can be.</summary>
    public static readonly int[] Unders = [2, 4, 8, 16];
    /// <summary>Every signature there can be: those above, then all others from three sixteenths to four bars of 4/4. An instrument keeps its place in this list.</summary>
    public static readonly Meter[] Every =
    [
        .. All, .. Unders.SelectMany(under => Enumerable.Range(1, Most(under)).Select(count => new Meter($"{count}/{under}", count * Groove.Ticks / under,
            under == 8 && count > 3 && count % 3 == 0 ? 24 : Groove.Ticks / under))).Where(m => m.Bar >= 3 * Groove.TicksPerStep && All.All(a => a.Name != m.Name)),
    ];
    /// <summary>The highest upper number over this lower one.</summary>
    public static int Most(int under) => Groove.HomeTicks / (Groove.Ticks / under);
    /// <summary>A signature's place in <see cref="Every"/>, or -1. Takes it as typed, such as "13 / 8".</summary>
    public static int Find(string name)
    {
        name = string.Concat(name.Where(c => !char.IsWhiteSpace(c)));
        return Array.FindIndex(Every, m => m.Name == name);
    }
}
