using System.Text;

namespace DroneSynth.Core;

/// <summary>What a drum does on a step. Maybe plays about half the time.</summary>
public enum Hit : byte { Off, On, Accent, Maybe }

/// <summary>
/// One note of a synth line. Note is a MIDI number; 0 is a rest. Length is in 64ths of a bar; 0 lets the note fade by the line's DECAY.
/// </summary>
public readonly record struct NoteStep(byte Note, bool Accent = false, bool Slide = false, byte Length = 0)
{
    /// <summary>A whole bar of 4/4.</summary>
    public const int Longest = 64;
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

/// <summary>One bar: eight drums, four samples and three synth lines. Drums have sixteen steps, lines sixty-four. Samples are the last drum rows.</summary>
public sealed class Pattern
{
    public Hit[,] Drums { get; } = new Hit[Groove.RowCount, Groove.Steps];
    /// <summary>The lines' notes on every 64th.</summary>
    public NoteStep[,] Ticks { get; } = new NoteStep[Groove.LineCount, Groove.Ticks];
    /// <summary>The lines' notes that start on a sixteenth.</summary>
    public SixteenthNotes Notes => new(Ticks);

    public void CopyFrom(Pattern other)
    {
        Array.Copy(other.Drums, Drums, Drums.Length);
        Array.Copy(other.Ticks, Ticks, Ticks.Length);
    }

    /// <summary>Sets a drum from text: x hit, X accent, ? maybe, anything else off. Short text repeats.</summary>
    public Pattern Drum(int drum, string steps)
    {
        for (int i = 0; i < Groove.Steps && steps.Length > 0; i++)
            Drums[drum, i] = steps[i % steps.Length] switch { 'x' => Hit.On, 'X' => Hit.Accent, '?' => Hit.Maybe, _ => Hit.Off };
        return this;
    }

    /// <summary>Sets a line from text: MIDI numbers with optional ! (accent), ~ (slide) and :length in 64ths, or - for a rest. A slash splits a sixteenth into 64ths.</summary>
    public Pattern Line(int line, string steps)
    {
        var parts = steps.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < Groove.Steps && parts.Length > 0; i++)
        {
            var fine = parts[i % parts.Length].Split('/');
            for (int t = 0; t < Groove.TicksPerStep; t++) Ticks[line, i * Groove.TicksPerStep + t] = t < fine.Length ? Read(fine[t]) : default;
        }
        return this;
    }

    private static NoteStep Read(string s)
    {
        var bits = s.Split(':');
        if (!int.TryParse(bits[0].TrimEnd('!', '~'), out int n) || n is < NoteStep.Lowest or > NoteStep.Highest) return default;
        int length = bits.Length > 1 && int.TryParse(bits[1], out int l) ? Math.Clamp(l, 0, NoteStep.Longest) : 0;
        return new((byte)n, bits[0].Contains('!'), bits[0].Contains('~'), (byte)length);
    }

    public void ClearLine(int line) { for (int t = 0; t < Groove.Ticks; t++) Ticks[line, t] = default; }

    public string DrumText(int drum)
    {
        var s = new StringBuilder();
        for (int i = 0; i < Groove.Steps; i++) s.Append(".xX?"[(int)Drums[drum, i]]);
        return s.ToString();
    }

    public string LineText(int line) => string.Join(' ', Enumerable.Range(0, Groove.Steps).Select(i =>
        string.Join('/', Enumerable.Range(0, Groove.TicksPerStep).Select(t => Ticks[line, i * Groove.TicksPerStep + t])
            .Select(n => n.IsRest ? "-" : $"{n.Note}{(n.Accent ? "!" : "")}{(n.Slide ? "~" : "")}{(n.Length > 0 ? $":{n.Length}" : "")}")) is var s
            && s.EndsWith("/-/-/-") ? s[..^6] : s));
}

/// <summary>A pattern's notes counted in sixteenths.</summary>
public readonly struct SixteenthNotes(NoteStep[,] ticks) : IEnumerable<NoteStep>
{
    public NoteStep this[int line, int step]
    {
        get => ticks[line, step * Groove.TicksPerStep];
        set => ticks[line, step * Groove.TicksPerStep] = value;
    }
    public IEnumerator<NoteStep> GetEnumerator()
    {
        for (int l = 0; l < Groove.LineCount; l++) for (int s = 0; s < Groove.Steps; s++) yield return this[l, s];
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>The four patterns and the song that belong to a sound.</summary>
public sealed class Groove
{
    public const int DrumCount = 8, LineCount = 3, Steps = 16, TicksPerStep = 4, Ticks = Steps * TicksPerStep, PatternCount = 4, SampleCount = 4, RowCount = DrumCount + SampleCount, SongLength = 16;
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
        for (int l = 0; l < Groove.LineCount; l++) p.ClearLine(l);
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
        p.ClearLine(line);
        var notes = p.Notes;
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
                    notes[0, i] = i % 8 == 0 ? new(Note(half), Chance(0.5)) : Chance(beat ? busy + 0.2 : busy) ? new(Note(half + jump), beat && Chance(0.4), Chance(0.2)) : default;
                    break;
                case 1:
                    at = Math.Clamp(at + r.Next(-2, 3), -2, size + 2);
                    if (i == 0 && Chance(0.5)) at = 0;
                    notes[1, i] = Chance(i % 2 == 0 ? busy + 0.15 : busy * 0.5) ? new(Note(at), Chance(0.2), Chance(0.12)) : default;
                    break;
                default:
                    notes[2, i] = i % 8 == 0 ? new(Note(half)) : i % 8 == 6 && Chance(busy * 0.4) ? new(Note(half)) : default;
                    break;
            }
        }
        if (line == 1 && Enumerable.Range(0, Groove.Steps).All(i => notes[1, i].IsRest)) notes[1, 0] = new(Note(at));
    }
}
