namespace DroneSynth.Core;

/// <summary>
/// A scale: its short panel name, full name, where it is at home, and its notes in semitones above the home note.
/// Cents fine-tunes each note for music that doesn't sit on the piano's keys.
/// </summary>
public sealed record Scale(string Code, string Name, string From, int[] Notes, int[]? Cents = null);

/// <summary>Scales for the key lock.</summary>
public static class Scales
{
    /// <summary>Presets keep a scale's position in this list, so only ever add to the end.</summary>
    public static readonly Scale[] All =
    [
        new("OFF", "Any note", "", []),
        new("CHROM", "Chromatic", "All twelve notes", [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11]),
        new("MAJOR", "Major", "Bright and settled", [0, 2, 4, 5, 7, 9, 11]),
        new("MINOR", "Minor", "Darker and sadder", [0, 2, 3, 5, 7, 8, 10]),
        new("DORIA", "Dorian", "Folk, jazz; Kafi in India", [0, 2, 3, 5, 7, 9, 10]),
        new("PENT+", "Major pentatonic", "China, Scotland, West Africa and beyond", [0, 2, 4, 7, 9]),
        new("PENT-", "Minor pentatonic", "Blues, rock, the Andes", [0, 3, 5, 7, 10]),
        new("5THS", "Fifths", "Only the home note and its fifth", [0, 7]),
        new("HARM", "Harmonic minor", "Europe, classical", [0, 2, 3, 5, 7, 8, 11]),
        new("MELO", "Melodic minor", "Europe, jazz", [0, 2, 3, 5, 7, 9, 11]),
        new("PHRYG", "Phrygian", "Spain; Bhairavi in India", [0, 1, 3, 5, 7, 8, 10]),
        new("LYDIA", "Lydian", "Floating, film music", [0, 2, 4, 6, 7, 9, 11]),
        new("MIXO", "Mixolydian", "Celtic, rock", [0, 2, 4, 5, 7, 9, 10]),
        new("LOCRI", "Locrian", "Tense and unresolved", [0, 1, 3, 5, 6, 8, 10]),
        new("BLUES", "Blues", "African American", [0, 3, 5, 6, 7, 10]),
        new("WHOLE", "Whole tone", "Dreamlike, no home", [0, 2, 4, 6, 8, 10]),
        new("DIMIN", "Diminished", "Suspense, jazz", [0, 2, 3, 5, 6, 8, 9, 11]),
        new("HUNG", "Hungarian minor", "Hungary, Romani music", [0, 2, 3, 6, 7, 8, 11]),
        new("NEAPO", "Neapolitan minor", "Italy", [0, 1, 3, 5, 7, 8, 11]),
        new("HIJAZ", "Hijaz", "Arab world, Turkey, klezmer, flamenco", [0, 1, 4, 5, 7, 8, 10]),
        new("HIJKR", "Hijaz Kar", "Arab world, Turkey; Bhairav in India", [0, 1, 4, 5, 7, 8, 11]),
        new("NIKRZ", "Nikriz", "Turkey, Arab world, Ukraine", [0, 2, 3, 6, 7, 9, 10]),
        new("RAST", "Rast", "Arab world, with quarter tones", [0, 2, 4, 5, 7, 9, 11], [0, 0, -50, 0, 0, 0, -50]),
        new("BAYAT", "Bayati", "Arab world, with quarter tones", [0, 2, 3, 5, 7, 8, 10], [0, -50, 0, 0, 0, 0, 0]),
        new("SABA", "Saba", "Arab world, with quarter tones", [0, 2, 3, 4, 7, 8, 10], [0, -50, 0, 0, 0, 0, 0]),
        new("CHAHR", "Chahargah", "Iran, with quarter tones", [0, 2, 4, 5, 7, 9, 11], [0, -50, 0, 0, 0, -50, 0]),
        new("TODI", "Todi", "North India", [0, 1, 3, 6, 7, 8, 11]),
        new("PURVI", "Purvi", "North India", [0, 1, 4, 6, 7, 8, 11]),
        new("MARWA", "Marwa", "North India", [0, 1, 4, 6, 9, 11]),
        new("MALKN", "Malkauns", "North India", [0, 3, 5, 8, 10]),
        new("HAMSA", "Hamsadhwani", "South India", [0, 2, 4, 7, 11]),
        new("CHARU", "Charukeshi", "South India", [0, 2, 4, 5, 7, 8, 10]),
        new("HIRAJ", "Hirajoshi", "Japan; Tizita minor in Ethiopia", [0, 2, 3, 7, 8]),
        new("IN", "In", "Japan; Ambassel in Ethiopia", [0, 1, 5, 7, 8]),
        new("IWATO", "Iwato", "Japan", [0, 1, 5, 6, 10]),
        new("YO", "Yo", "Japan, folk songs", [0, 2, 5, 7, 9]),
        new("RYUKY", "Ryukyu", "Okinawa; Bati in Ethiopia", [0, 4, 5, 7, 11]),
        new("ANCHI", "Anchihoye", "Ethiopia", [0, 1, 5, 6, 9]),
        new("SLEND", "Slendro", "Java and Bali, close to gamelan tuning", [0, 2, 5, 7, 10], [0, 40, -20, 20, -40]),
        new("PELOG", "Pelog", "Java and Bali, close to gamelan tuning", [0, 1, 3, 7, 8], [0, 20, -30, -25, -15]),
        new("THAI", "Thai", "Thailand, seven even steps", [0, 2, 3, 5, 7, 9, 10], [0, -29, 43, 14, -14, -43, 29]),
    ];
    public static readonly string[] Names = [.. All.Select(s => s.Code)];
    public static readonly string[] Roots = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];

    private static readonly float[][] Keys = [.. All.Select(s => s.Notes.Select(n => (float)n).ToArray())];
    private static readonly float[][] Pitches = [.. All.Select(s => s.Notes.Select((n, i) => n + (s.Cents?[i] ?? 0) / 100f).ToArray())];
    /// <summary>For each scale and home note, how far each of the twelve notes is moved, in octaves.</summary>
    private static readonly float[][][] Tunings = [.. All.Select(s => Enumerable.Range(0, 12).Select(root =>
    {
        var t = new float[12];
        for (int i = 0; i < s.Notes.Length; i++) t[(s.Notes[i] + root) % 12] = (s.Cents?[i] ?? 0) / 1200f;
        return t;
    }).ToArray())];

    public static float MidiHz(int midi) => 440f * MathF.Pow(2f, (midi - 69) / 12f);
    internal static float[] Tuning(int scale, int root) => Tunings[scale][root];

    /// <summary>The scale notes are kept in, or 0 when they may be anything.</summary>
    public static int Active(ReadOnlySpan<float> values) => values[(int)ParamId.KeyLock] >= 0.5f ? 0 : (int)values[(int)ParamId.Scale];

    /// <summary>The nearest scale note to a MIDI note, leaving out any fine tuning; unchanged when the scale is off.</summary>
    public static int SnapMidi(int midi, int scale, int root) => scale == 0 ? midi
        : (int)MathF.Round(69 + 12 * (Nearest(MathF.Log2(440f) + (midi - 69) / 12f, Keys[scale], root) - MathF.Log2(440f)));

    /// <summary>The scale's notes upwards from a MIDI note.</summary>
    public static int Step(int home, int scale, int steps)
    {
        var notes = All[scale].Notes;
        int octave = (int)Math.Floor(steps / (double)notes.Length);
        return home + octave * 12 + notes[steps - octave * notes.Length];
    }

    private static readonly float C0 = MathF.Log2(440f) - 4.75f;

    /// <summary>Moves a pitch, given as log2 of its frequency, to the nearest note of the scale.</summary>
    public static float Snap(float log2Hz, int scale, int root) => scale == 0 ? log2Hz : Nearest(log2Hz, Pitches[scale], root);

    private static float Nearest(float log2Hz, float[] notes, int root)
    {
        float semis = (log2Hz - C0) * 12f - root;
        int octave = (int)MathF.Floor(semis / 12f);
        float within = semis - octave * 12f, best = float.MaxValue;
        foreach (float n in notes)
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
