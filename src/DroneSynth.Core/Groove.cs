using System.Text;

namespace DroneSynth.Core;

/// <summary>What a drum does on a step. Maybe plays about half the time.</summary>
public enum Hit : byte { Off, On, Accent, Maybe }

/// <summary>
/// One note of a synth line, or up to four that start and end together. Notes are MIDI numbers; 0 is a rest. Length is in 64ths of a bar;
/// 0 lets the note fade by the line's DECAY.
/// </summary>
public readonly record struct NoteStep(byte Note, bool Accent = false, bool Slide = false, short Length = 0, byte Second = 0, byte Third = 0, byte Fourth = 0)
{
    /// <summary>Four bars of 4/4.</summary>
    public const int Longest = 256;
    public const int Lowest = 24, Highest = 96, Most = 4;
    public bool IsRest => Note == 0;
    /// <summary>True when the notes were written out one by one, so the line's CHORD setting is left out.</summary>
    public bool IsChord => Second != 0;
    public int Count => Note == 0 ? 0 : Second == 0 ? 1 : Third == 0 ? 2 : Fourth == 0 ? 3 : 4;
    public byte this[int i] => i switch { 0 => Note, 1 => Second, 2 => Third, _ => Fourth };

    public bool Has(int note)
    {
        for (int i = 0; i < Count; i++) if (this[i] == note) return true;
        return false;
    }

    /// <summary>Adds a note. The lowest comes first; a fifth note is left out.</summary>
    public NoteStep With(int note) => Has(note) || Count == Most ? this : Of([.. All(), (byte)note]);
    public NoteStep Without(int note) => Has(note) ? Of([.. All().Where(n => n != note)]) : this;
    /// <summary>Changes every pitch, keeping them in range.</summary>
    public NoteStep Map(Func<int, int> change) => Of([.. All().Select(n => (byte)Math.Clamp(change(n), Lowest, Highest)).Distinct()]);
    public IEnumerable<byte> All() { for (int i = 0; i < Count; i++) yield return this[i]; }

    private NoteStep Of(byte[] n)
    {
        if (n.Length == 0) return default;
        Array.Sort(n);
        byte At(int i) => i < n.Length ? n[i] : (byte)0;
        return this with { Note = n[0], Second = At(1), Third = At(2), Fourth = At(3) };
    }
}

/// <summary>Which parts are heard in a song slot. The drones always are.</summary>
public enum Parts : byte { All, Drums, Lines, Drones }

/// <summary>One place in a song: a pattern (1..4, 0 = empty), how many bars, and what is heard.</summary>
public readonly record struct SongSlot(byte Pattern, byte Bars = 1, Parts Parts = Parts.All)
{
    public const int Longest = 16;
    public override string ToString() => Pattern == 0 ? "-" : $"{(char)('A' + Pattern - 1)}{Bars}{(Parts == Parts.All ? "" : ":" + Parts)}";
}

/// <summary>
/// One, two or four bars: twelve drums, four samples and three synth lines, all placed on 64ths. Samples are the last drum rows.
/// </summary>
public sealed class Pattern
{
    /// <summary>What the drums do on every 64th.</summary>
    public Hit[,] Hits { get; } = new Hit[Groove.RowCount, Groove.MaxTicks];
    /// <summary>The lines' notes on every 64th.</summary>
    public NoteStep[,] Ticks { get; } = new NoteStep[Groove.LineCount, Groove.MaxTicks];
    /// <summary>The drums counted in sixteenths.</summary>
    public Sixteenths<Hit> Drums { get; }
    /// <summary>The lines' notes that start on a sixteenth.</summary>
    public Sixteenths<NoteStep> Notes { get; }
    public Pattern() => (Drums, Notes) = (new(Hits), new(Ticks));
    public int Bars { get; private set; } = 1;
    /// <summary>Length in 64ths.</summary>
    public int End => Bars * Groove.Ticks;

    /// <summary>Makes the pattern longer or shorter. New bars repeat the music, unless something is there from before.</summary>
    public void SetBars(int bars)
    {
        bars = bars >= 3 ? 4 : Math.Clamp(bars, 1, 2);
        for (int from = End; from < bars * Groove.Ticks; from *= 2)
        {
            bool empty = true;
            for (int t = from; t < from * 2 && empty; t++)
            {
                for (int d = 0; d < Groove.RowCount; d++) empty &= Hits[d, t] == Hit.Off;
                for (int l = 0; l < Groove.LineCount; l++) empty &= Ticks[l, t].IsRest;
            }
            for (int t = 0; t < from && empty; t++)
            {
                for (int d = 0; d < Groove.RowCount; d++) Hits[d, from + t] = Hits[d, t];
                for (int l = 0; l < Groove.LineCount; l++) Ticks[l, from + t] = Ticks[l, t];
            }
        }
        Bars = bars;
    }

    public void CopyFrom(Pattern other)
    {
        Array.Copy(other.Hits, Hits, Hits.Length);
        Array.Copy(other.Ticks, Ticks, Ticks.Length);
        Bars = other.Bars;
    }

    /// <summary>Sets a drum from text: x hit, X accent, ? maybe, anything else off. Each letter is a sixteenth, or a 64th after a slash. Short text repeats.</summary>
    public Pattern Drum(int drum, string steps)
    {
        int each = steps.StartsWith('/') ? 1 : Groove.TicksPerStep;
        if (each == 1) steps = steps[1..];
        for (int t = 0; t < End && steps.Length > 0; t++)
            Hits[drum, t] = t % each > 0 ? Hit.Off : steps[t / each % steps.Length] switch { 'x' => Hit.On, 'X' => Hit.Accent, '?' => Hit.Maybe, _ => Hit.Off };
        return this;
    }

    /// <summary>
    /// Sets a line from text: MIDI numbers with optional + (more notes), ! (accent), ~ (slide) and :length in 64ths, or - for a rest.
    /// A slash splits a sixteenth into 64ths. Short text repeats.
    /// </summary>
    public Pattern Line(int line, string steps)
    {
        var parts = steps.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < Bars * Groove.Steps && parts.Length > 0; i++)
        {
            var fine = parts[i % parts.Length].Split('/');
            for (int t = 0; t < Groove.TicksPerStep; t++) Ticks[line, i * Groove.TicksPerStep + t] = t < fine.Length ? Read(fine[t]) : default;
        }
        return this;
    }

    private static NoteStep Read(string s)
    {
        var bits = s.Split(':');
        NoteStep note = default;
        foreach (string number in bits[0].TrimEnd('!', '~').Split('+'))
            if (int.TryParse(number, out int n) && n is >= NoteStep.Lowest and <= NoteStep.Highest) note = note.With(n);
        if (note.IsRest) return default;
        int length = bits.Length > 1 && int.TryParse(bits[1], out int l) ? Math.Clamp(l, 0, NoteStep.Longest) : 0;
        return note with { Accent = bits[0].Contains('!'), Slide = bits[0].Contains('~'), Length = (short)length };
    }

    public void ClearLine(int line) { for (int t = 0; t < Groove.MaxTicks; t++) Ticks[line, t] = default; }
    public void ClearDrum(int drum) { for (int t = 0; t < Groove.MaxTicks; t++) Hits[drum, t] = Hit.Off; }

    public string DrumText(int drum)
    {
        bool fine = false;
        for (int t = 0; t < End; t++) fine |= t % Groove.TicksPerStep > 0 && Hits[drum, t] != Hit.Off;
        var s = new StringBuilder(fine ? "/" : "");
        for (int t = 0; t < End; t += fine ? 1 : Groove.TicksPerStep) s.Append(".xX?"[(int)Hits[drum, t]]);
        return s.ToString();
    }

    public string LineText(int line) => string.Join(' ', Enumerable.Range(0, Bars * Groove.Steps).Select(i =>
        string.Join('/', Enumerable.Range(0, Groove.TicksPerStep).Select(t => Ticks[line, i * Groove.TicksPerStep + t])
            .Select(n => n.IsRest ? "-" : $"{string.Join('+', n.All())}{(n.Accent ? "!" : "")}{(n.Slide ? "~" : "")}{(n.Length > 0 ? $":{n.Length}" : "")}")) is var s
            && s.EndsWith("/-/-/-") ? s[..^6] : s));
}

/// <summary>A pattern's drums or notes counted in sixteenths.</summary>
public sealed class Sixteenths<T>(T[,] ticks) : IEnumerable<T>
{
    public T this[int row, int step]
    {
        get => ticks[row, step * Groove.TicksPerStep];
        set => ticks[row, step * Groove.TicksPerStep] = value;
    }
    public IEnumerator<T> GetEnumerator()
    {
        for (int r = 0; r < ticks.GetLength(0); r++) for (int s = 0; s < Groove.Steps * Groove.MaxBars; s++) yield return this[r, s];
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>The four patterns and the song that belong to a sound.</summary>
public sealed class Groove
{
    public const int DrumCount = 12, LineCount = 3, Steps = 16, TicksPerStep = 4, Ticks = Steps * TicksPerStep, MaxBars = 4, MaxTicks = Ticks * MaxBars, PatternCount = 4, SampleCount = 4, RowCount = DrumCount + SampleCount, SongLength = 16;
    public static readonly string[] DrumNames = ["KICK", "SNARE", "CLAP", "HAT", "OPENHAT", "TOM", "RIM", "BELL", "LO TOM", "HI TOM", "CRASH", "RIDE", "SMP 1", "SMP 2", "SMP 3", "SMP 4"];
    public const int Kick = 0, Snare = 1, Clap = 2, Hat = 3, OpenHat = 4, Tom = 5, Rim = 6, Bell = 7, LowTom = 8, HighTom = 9, Crash = 10, Ride = 11;
    /// <summary>The drum rows from the deepest to the brightest, then the samples: the order they are shown in.</summary>
    public static readonly int[] RowOrder = [Kick, Snare, Rim, Clap, LowTom, Tom, HighTom, Hat, OpenHat, Ride, Crash, Bell, 12, 13, 14, 15];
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
        int steps = p.Bars * Groove.Steps;
        for (int d = 5; d < Groove.DrumCount; d++)
        {
            p.ClearDrum(d);
            for (int i = 0; i < steps && d < Groove.LowTom; i++)
                p.Drums[d, i] = Chance(0.09) ? Hit.On : Chance(0.08) ? Hit.Maybe : Hit.Off;
        }
        for (int i = 0; i < steps; i++) // a few ghost notes
            if (p.Drums[1, i] == Hit.Off && Chance(0.07)) p.Drums[1, i] = Hit.Maybe;
        if (Chance(0.3)) p.Drums[Groove.Crash, 0] = Hit.On;
        if (Chance(0.4)) // the toms run down into the next time round
            foreach (var (tom, back2) in new[] { (Groove.HighTom, 4), (Groove.Tom, 3), (Groove.LowTom, 2) }) p.Drums[tom, steps - back2] = Hit.On;
        if (Chance(0.3)) Drum(r, p, Groove.Ride);
    }

    /// <summary>A new part for one drum or sample; the others stay.</summary>
    public static void Drum(Random r, Pattern p, int row)
    {
        string[] parts = row switch
        {
            Groove.Kick => ["X...x...X...x...", "X.....x...x.....", "X..x..x...x..x..", "X.......x.x.....", "X..X..X.X..X..X.", "X...x..xX...x..."],
            Groove.Snare or Groove.Clap => ["....X.......X...", "........X.......", "....X..?.?..X...", "....X.......X..x", "...x..X....x..X.", "....X..x....X.xx"],
            Groove.Hat => ["x.x.x.x.x.x.x.x.", "xxXxxxXxxxXxxxXx", "x.xxx.xxx.xxx.xx", "..x...x...x...x.", "x?x?x?x?x?x?x?x?"],
            Groove.OpenHat => ["..x...x...x...x.", "..............x.", "......x.......x.", "..x.......x....."],
            Groove.LowTom or Groove.Tom or Groove.HighTom => ["..............x.", "......x...x....x", "...x..?....x..?.", "..........x..x..", "............x?x?"],
            Groove.Crash => ["X...............", "X.......?......."],
            Groove.Ride => ["x...x...x...x...", "x...x.x.x...x.x.", "x.X.x.X.x.X.x.X.", "..x...x...x...x."],
            _ => ["..x..x....x..x..", "x..x..x...x.x...", "....x..x......x.", "?..?..?..?..?.?.", "......x.......x."],
        };
        p.Drum(row, parts[r.Next(parts.Length)]);
        // Sometimes a hat or snare ends in a roll of 32nds or 64ths.
        if (row is not (Groove.Hat or Groove.Snare) || r.NextDouble() > 0.35) return;
        int each = r.Next(2) + 1;
        for (int t = p.End - 8; t < p.End; t++) p.Hits[row, t] = t % each == 0 ? Hit.On : Hit.Off;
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

        var walk = new int[p.Bars * 2];
        for (int half = 1; half < walk.Length; half++) walk[half] = r.Next(size);
        for (int half = 0; half < walk.Length && line != 1; half++)
            if (p.Notes[line == 0 ? 2 : 0, half * 8] is { IsRest: false } other) walk[half] = Degree(other.Note);
        p.ClearLine(line);
        var notes = p.Notes;
        double busy = 0.25 + r.NextDouble() * 0.45;
        int at = r.Next(size), fifth = Array.FindIndex(Scales.All[scale].Notes, n => n is >= 5 and <= 7);
        for (int i = 0; i < p.Bars * Groove.Steps; i++)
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
        if (line == 1 && Enumerable.Range(0, p.Bars * Groove.Steps).All(i => notes[1, i].IsRest)) notes[1, 0] = new(Note(at));
    }
}
