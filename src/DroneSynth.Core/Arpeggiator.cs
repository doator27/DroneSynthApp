namespace DroneSynth.Core;

/// <summary>Chooses the notes of an arpeggio one after another.</summary>
public static class Arpeggiator
{
    public static readonly string[] Modes = ["OFF", "UP", "DOWN", "U/D", "RND"];
    public static readonly string[] Rates = ["1/4", "1/8", "1/8T", "1/16", "1/32", "1/64"];
    /// <summary>Length of one arpeggio note in sixteenths.</summary>
    public static double RateSixteenths(int option) => option switch { 0 => 4, 1 => 2, 2 => 4 / 3.0, 3 => 1, 4 => 0.5, _ => 0.25 };

    /// <summary>Note number <paramref name="k"/> of the arpeggio over ascending <paramref name="notes"/>.</summary>
    public static int Note(ReadOnlySpan<int> notes, int mode, int octaves, long k, int random)
    {
        int total = notes.Length * octaves;
        int i = mode switch
        {
            2 => total - 1 - (int)(k % total),
            3 when total > 1 => (int)(k % (2 * total - 2)) is var t && t < total ? t : 2 * total - 2 - t,
            4 => (random & 0x7FFFFFFF) % total,
            _ => (int)(k % total),
        };
        return notes[i % notes.Length] + 12 * (i / notes.Length);
    }
}
