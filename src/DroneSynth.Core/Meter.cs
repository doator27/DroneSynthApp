namespace DroneSynth.Core;

/// <summary>A time signature for one instrument. Bar is its length and Beat the length of a beat, both in 64ths.</summary>
public sealed record Meter(string Name, int Bar, int Beat)
{
    /// <summary>The first entry has no signature of its own and follows the bar everyone shares.</summary>
    public static readonly Meter[] All =
    [
        new("Bar", Groove.Ticks, 16),
        new("2/4", 32, 16), new("3/4", 48, 16), new("4/4", 64, 16), new("5/4", 80, 16), new("6/4", 96, 16), new("7/4", 112, 16),
        new("3/8", 24, 8), new("5/8", 40, 8), new("6/8", 48, 24), new("7/8", 56, 8), new("9/8", 72, 24), new("11/8", 88, 8), new("12/8", 96, 24),
        new("5/16", 20, 4), new("7/16", 28, 4), new("9/16", 36, 4), new("11/16", 44, 4), new("13/16", 52, 4), new("15/16", 60, 4),
    ];
    public static int Find(string name) => Array.FindIndex(All, m => m.Name == name);
}
