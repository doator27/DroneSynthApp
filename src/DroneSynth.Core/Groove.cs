using System.Text;

namespace DroneSynth.Core;

/// <summary>What a drum does on a step. Maybe plays about half the time.</summary>
public enum Hit : byte { Off, On, Accent, Maybe }

/// <summary>One step of a synth line. Note is a MIDI number; 0 is a rest.</summary>
public readonly record struct NoteStep(byte Note, bool Accent = false, bool Slide = false)
{
    public const int Lowest = 24, Highest = 96;
    public bool IsRest => Note == 0;
}

/// <summary>Which parts are heard in a song slot. The drones always are.</summary>
public enum Parts : byte { All, Drums, Lines, Drones }

/// <summary>One place in a song: a pattern (1..4, 0 = empty), how many bars, and what is heard.</summary>
public readonly record struct SongSlot(byte Pattern, byte Bars = 1, Parts Parts = Parts.All)
{
    public const int Longest = 16;
    public override string ToString() => Pattern == 0 ? "-" : $"{(char)('A' + Pattern - 1)}{Bars}{(Parts == Parts.All ? "" : ":" + Parts)}";
}

/// <summary>One bar: eight drums, four samples and three synth lines, sixteen steps each. Samples are the last drum rows.</summary>
public sealed class Pattern
{
    public Hit[,] Drums { get; } = new Hit[Groove.RowCount, Groove.Steps];
    public NoteStep[,] Notes { get; } = new NoteStep[Groove.LineCount, Groove.Steps];

    public void CopyFrom(Pattern other)
    {
        Array.Copy(other.Drums, Drums, Drums.Length);
        Array.Copy(other.Notes, Notes, Notes.Length);
    }

    /// <summary>Sets a drum from text: x hit, X accent, ? maybe, anything else off. Short text repeats.</summary>
    public Pattern Drum(int drum, string steps)
    {
        for (int i = 0; i < Groove.Steps && steps.Length > 0; i++)
            Drums[drum, i] = steps[i % steps.Length] switch { 'x' => Hit.On, 'X' => Hit.Accent, '?' => Hit.Maybe, _ => Hit.Off };
        return this;
    }

    /// <summary>Sets a line from text: MIDI numbers with optional ! (accent) and ~ (slide), or - for a rest.</summary>
    public Pattern Line(int line, string steps)
    {
        var parts = steps.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < Groove.Steps && parts.Length > 0; i++)
        {
            string s = parts[i % parts.Length];
            bool ok = int.TryParse(s.TrimEnd('!', '~'), out int n) && n is >= NoteStep.Lowest and <= NoteStep.Highest;
            Notes[line, i] = ok ? new((byte)n, s.Contains('!'), s.Contains('~')) : default;
        }
        return this;
    }

    public string DrumText(int drum)
    {
        var s = new StringBuilder();
        for (int i = 0; i < Groove.Steps; i++) s.Append(".xX?"[(int)Drums[drum, i]]);
        return s.ToString();
    }

    public string LineText(int line) => string.Join(' ', Enumerable.Range(0, Groove.Steps).Select(i => Notes[line, i])
        .Select(n => n.IsRest ? "-" : $"{n.Note}{(n.Accent ? "!" : "")}{(n.Slide ? "~" : "")}"));
}

/// <summary>The four patterns and the song that belong to a sound.</summary>
public sealed class Groove
{
    public const int DrumCount = 8, LineCount = 3, Steps = 16, PatternCount = 4, SampleCount = 4, RowCount = DrumCount + SampleCount, SongLength = 16;
    public static readonly string[] DrumNames = ["KICK", "SNARE", "CLAP", "HAT", "OPENHAT", "TOM", "RIM", "BELL", "SMP 1", "SMP 2", "SMP 3", "SMP 4"];
    public static readonly string[] LineNames = ["BASS", "LEAD", "CHORDS"];
    /// <summary>The note a step gets when it is first switched on.</summary>
    public static readonly byte[] HomeNotes = [36, 60, 48];

    private readonly Pattern[] _patterns = [new(), new(), new(), new()];
    public Pattern this[int i] => _patterns[i];
    public SongSlot[] Song { get; } = new SongSlot[SongLength];

    public string SongText
    {
        get => string.Join(' ', Song);
        set
        {
            Array.Clear(Song);
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < Math.Min(SongLength, parts.Length); i++)
            {
                var bits = parts[i].Split(':');
                if (bits[0].Length < 2 || bits[0][0] is < 'A' or > 'D' || !int.TryParse(bits[0][1..], out int bars)) continue;
                var heard = bits.Length > 1 && Enum.TryParse<Parts>(bits[1], out var p) && Enum.IsDefined(p) ? p : Parts.All;
                Song[i] = new((byte)(bits[0][0] - 'A' + 1), (byte)Math.Clamp(bars, 1, SongSlot.Longest), heard);
            }
        }
    }

    public Groove Clone()
    {
        var g = new Groove();
        for (int i = 0; i < PatternCount; i++) g[i].CopyFrom(_patterns[i]);
        Array.Copy(Song, g.Song, SongLength);
        return g;
    }
}

/// <summary>Makes beats and lines that fit together.</summary>
public static class GrooveMaker
{
    private static readonly string[][] Kicks = [["X...x...X...x..."], ["X.....x...x....."], ["X..x..x...x..x.."], ["X.......x.x.....", "X..x....x......."]];

    public static void Beat(Random r, Pattern p)
    {
        bool Chance(double c) => r.NextDouble() < c;
        var kicks = Kicks[r.Next(Kicks.Length)];
        p.Drum(0, kicks[r.Next(kicks.Length)]);
        string back = Chance(0.7) ? "....X.......X..." : "........X.......";
        bool clap = Chance(0.4);
        p.Drum(1, clap ? "." : back).Drum(2, clap ? back : ".");
        p.Drum(3, new[] { "x.x.x.x.x.x.x.x.", "xxXxxxXxxxXxxxXx", "x.xxx.xxx.xxx.xx", "..x...x...x...x." }[r.Next(4)]);
        p.Drum(4, Chance(0.5) ? "..x...x...x...x." : "..............x.");
        for (int d = 5; d < Groove.DrumCount; d++)
            for (int i = 0; i < Groove.Steps; i++)
                p.Drums[d, i] = Chance(0.09) ? Hit.On : Chance(0.08) ? Hit.Maybe : Hit.Off;
        for (int i = 0; i < Groove.Steps; i++) // a few ghost notes
            if (p.Drums[1, i] == Hit.Off && Chance(0.07)) p.Drums[1, i] = Hit.Maybe;
    }

    /// <summary>New bass, lead and chords that belong together. See <see cref="Line"/>.</summary>
    public static void Lines(Random r, Pattern p, int scale, int root, bool stray = false)
    {
        for (int l = 0; l < Groove.LineCount; l++) for (int i = 0; i < Groove.Steps; i++) p.Notes[l, i] = default;
        foreach (int l in new[] { 2, 0, 1 }) Line(r, p, l, scale, root, stray); // chords first: the others follow them
    }

    /// <summary>
    /// A new part for one line in the key (minor when no scale is chosen). Bass and chords follow each other's notes at the start and middle
    /// of the bar. With <paramref name="stray"/>, some notes step outside the key.
    /// </summary>
    public static void Line(Random r, Pattern p, int line, int scale, int root, bool stray = false)
    {
        bool Chance(double c) => r.NextDouble() < c;
        if (scale < 2) scale = 3;
        int size = Scales.All[scale].Notes.Length, home = (line switch { 0 => 36, 1 => 60, _ => 48 }) + (root > 6 ? root - 12 : root);
        int Degree(int note) // the scale step of a note already there
        {
            int within = ((Scales.SnapMidi(note, scale, root) - root) % 12 + 12) % 12;
            return Array.IndexOf(Scales.All[scale].Notes, within);
        }
        byte Note(int degree)
        {
            int n = Scales.Step(home, scale, degree);
            if (stray && Chance(0.25)) n += Chance(0.5) ? 1 : -1;
            while (n < NoteStep.Lowest) n += 12;
            while (n > NoteStep.Highest) n -= 12;
            return (byte)n;
        }

        int[] walk = [0, r.Next(size)];
        for (int half = 0; half < 2 && line != 1; half++)
            if (p.Notes[line == 0 ? 2 : 0, half * 8] is { IsRest: false } other) walk[half] = Degree(other.Note);
        double busy = 0.25 + r.NextDouble() * 0.45;
        int at = r.Next(size), fifth = Array.FindIndex(Scales.All[scale].Notes, n => n is >= 5 and <= 7);
        for (int i = 0; i < Groove.Steps; i++)
        {
            int half = walk[i / 8];
            bool beat = i % 4 == 0;
            switch (line)
            {
                case 0:
                    int jump = Chance(0.2) ? size : Chance(0.2) && fifth > 0 ? fifth : Chance(0.15) ? 1 : 0;
                    p.Notes[0, i] = i % 8 == 0 ? new(Note(half), Chance(0.5)) : Chance(beat ? busy + 0.2 : busy) ? new(Note(half + jump), beat && Chance(0.4), Chance(0.2)) : default;
                    break;
                case 1:
                    at = Math.Clamp(at + r.Next(-2, 3), -2, size + 2);
                    if (i == 0 && Chance(0.5)) at = 0;
                    p.Notes[1, i] = Chance(i % 2 == 0 ? busy + 0.15 : busy * 0.5) ? new(Note(at), Chance(0.2), Chance(0.12)) : default;
                    break;
                default:
                    p.Notes[2, i] = i % 8 == 0 ? new(Note(half)) : i % 8 == 6 && Chance(busy * 0.4) ? new(Note(half)) : default;
                    break;
            }
        }
        if (line == 1 && Enumerable.Range(0, Groove.Steps).All(i => p.Notes[1, i].IsRest)) p.Notes[1, 0] = new(Note(at));
    }
}
