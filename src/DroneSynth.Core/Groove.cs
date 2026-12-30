using System.Text;

namespace DroneSynth.Core;

/// <summary>What a drum does on a step. Maybe plays about half the time.</summary>
public enum Hit : byte { Off, On, Accent, Maybe }

/// <summary>
/// One note of a synth line, or up to four that start and end together. Notes are MIDI numbers; 0 is a rest. Length is in 64ths of a bar;
/// 0 lets the note fade by the line's DECAY. Late is how many thirds of a 64th after its place it plays, for triplets.
/// </summary>
public readonly record struct NoteStep(byte Note, bool Accent = false, bool Slide = false, short Length = 0, byte Second = 0, byte Third = 0, byte Fourth = 0, byte Late = 0)
{
    /// <summary>As long as the longest pattern.</summary>
    public const int Longest = Groove.MaxTicks;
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
public readonly record struct SongSlot(byte Pattern, short Bars = 1, Parts Parts = Parts.All)
{
    public const int Longest = Groove.MaxBars;
    public override string ToString() => Pattern == 0 ? "-" : $"{(char)('A' + Pattern - 1)}{Bars}{(Parts == Parts.All ? "" : ":" + Parts)}";
}

/// <summary>
/// Any number of bars up to <see cref="Groove.MaxBars"/>: thirteen drums, four samples and three synth lines, all placed on 64ths. Samples are the last drum rows.
/// </summary>
public sealed class Pattern
{
    /// <summary>What the drums do on every 64th.</summary>
    public HitGrid Hits { get; private set; } = new(new byte[Groove.RowCount, Groove.HomeTicks]);
    /// <summary>The lines' notes on every 64th.</summary>
    public NoteStep[,] Ticks { get; private set; } = new NoteStep[Groove.LineCount, Groove.HomeTicks];
    /// <summary>How many 64ths there is room for now. It grows with the pattern and never shrinks.</summary>
    public int Capacity => Math.Min(Hits.GetLength(1), Ticks.GetLength(1));
    /// <summary>The drums counted in sixteenths.</summary>
    public Sixteenths<Hit> Drums { get; }
    /// <summary>The lines' notes that start on a sixteenth.</summary>
    public Sixteenths<NoteStep> Notes { get; }
    /// <summary>Each instrument's time signature, shared by all the patterns of a groove.</summary>
    private readonly byte[] _meters;
    public Pattern() : this(new byte[Groove.TrackCount]) { }
    internal Pattern(byte[] meters) => (_meters, Drums, Notes) = (meters,
        new((r, t) => Hits[r, t], (r, t, v) => Hits[r, t] = v, () => (Groove.RowCount, Hits.GetLength(1))),
        new((r, t) => Ticks[r, t], (r, t, v) => Ticks[r, t] = v, () => (Groove.LineCount, Ticks.GetLength(1))));
    public int Bars { get; private set; } = 1;
    /// <summary>Length in 64ths.</summary>
    public int End => Bars * Groove.Ticks;
    /// <summary>The time signature of an instrument: a drum row, or <see cref="Groove.LineTrack"/>.</summary>
    public Meter MeterOf(int track) => Meter.Every[_meters[track]];
    /// <summary>True for an instrument with a time signature of its own, which goes round at its own length.</summary>
    public bool IsOwn(int track) => _meters[track] > 0;
    /// <summary>How long an instrument plays before it starts over, in 64ths: as many of its own bars as the pattern has, if they fit.</summary>
    public int EndOf(int track) => LengthIn(MeterOf(track).Bar, Bars);
    private static int LengthIn(int bar, int bars) => bar * Math.Min(bars, (bars <= Groove.HomeBars ? Groove.HomeTicks : Groove.MaxTicks) / bar);
    /// <summary>The length of a synth line, or with -1 of the longest drum row.</summary>
    public int Span(int line)
    {
        if (line >= 0) return EndOf(Groove.LineTrack(line));
        int most = 0;
        for (int d = 0; d < Groove.RowCount; d++) most = Math.Max(most, EndOf(d));
        return most;
    }

    /// <summary>How many thirds of a 64th later than its place something plays: 1 or 2 for notes of a triplet.</summary>
    public int LateOf(int track, int t) => track < Groove.RowCount ? Hits.Late(track, t) : Ticks[track - Groove.RowCount, t].Late;
    /// <summary>Exactly where something plays, in 64ths.</summary>
    public float At(int track, int t) => t + LateOf(track, t) / 3f;
    public bool IsEmptyAt(int track, int t) => track < Groove.RowCount ? Hits[track, t] == Hit.Off : Ticks[track - Groove.RowCount, t].IsRest;
    private void CopyTick(int track, int from, int to)
    {
        if (track < Groove.RowCount) Hits.Copy(track, to, Hits, from);
        else Ticks[track - Groove.RowCount, to] = Ticks[track - Groove.RowCount, from];
    }

    /// <summary>Lays an instrument's bars out again for another time signature. Beats that no longer fit are lost, added ones are empty.</summary>
    internal void Relay(int track, Meter from, Meter to)
    {
        int before = LengthIn(from.Bar, Bars), after = LengthIn(to.Bar, Bars);
        var old = new Pattern();
        old.CopyFrom(this);
        for (int t = 0; t < Capacity; t++)
        {
            int within = t % to.Bar, source = t / to.Bar * from.Bar % before + within;
            bool keep = t < after && within < from.Bar;
            if (track < Groove.RowCount) { if (keep) Hits.Copy(track, t, old.Hits, source); else Hits[track, t] = Hit.Off; }
            else Ticks[track - Groove.RowCount, t] = keep ? old.Ticks[track - Groove.RowCount, source] : default;
        }
    }

    /// <summary>Makes the pattern longer or shorter. New bars carry the music on, unless something is there from before.</summary>
    public void SetBars(int bars)
    {
        bars = Math.Clamp(bars, 1, Groove.MaxBars);
        int[] shared = [.. Enumerable.Range(0, Groove.TrackCount).Where(t => !IsOwn(t))];
        Fit(bars);
        Extend(shared, Groove.Ticks, Bars, bars);
        for (int track = 0; track < Groove.TrackCount; track++)
            if (IsOwn(track) && MeterOf(track).Bar is var bar) Extend([track], bar, EndOf(track) / bar, LengthIn(bar, bars) / bar);
        Bars = bars; // last: the audio thread may be reading
    }

    /// <summary>Fills new bars by going on with the shortest run of bars that repeats all through the music so far.</summary>
    private void Extend(int[] tracks, int bar, int from, int to)
    {
        bool Empty(int t) { foreach (int track in tracks) if (!IsEmptyAt(track, t)) return false; return true; }
        bool Same(int a, int b)
        {
            foreach (int track in tracks)
                if (track < Groove.RowCount ? Hits.Raw[track, a] != Hits.Raw[track, b] : Ticks[track - Groove.RowCount, a] != Ticks[track - Groove.RowCount, b]) return false;
            return true;
        }
        int kept = to * bar;
        while (kept > from * bar && Empty(kept - 1)) kept--;
        kept = (kept + bar - 1) / bar;
        if (kept >= to) return;
        int each = 1;
        for (int t = bar; t < kept * bar; t++) if (!Same(t, t - each * bar)) { each++; t = each * bar - 1; }
        for (int t = kept * bar; t < to * bar; t++) foreach (int track in tracks) CopyTick(track, t - each * bar, t);
    }

    /// <summary>Makes room for a number of bars of every instrument.</summary>
    internal void Fit(int bars)
    {
        int most = bars * Groove.Ticks;
        for (int track = 0; track < Groove.TrackCount; track++) most = Math.Max(most, LengthIn(MeterOf(track).Bar, bars));
        Reserve(most);
    }

    private void Reserve(int ticks)
    {
        if (ticks <= Capacity) return;
        ticks = (ticks + Groove.HomeTicks - 1) / Groove.HomeTicks * Groove.HomeTicks;
        var (hits, notes) = (new byte[Groove.RowCount, ticks], new NoteStep[Groove.LineCount, ticks]);
        CopyRows(Hits.Raw, hits, Capacity);
        CopyRows(Ticks, notes, Capacity);
        (Ticks, Hits) = (notes, new(hits));
    }

    private static void CopyRows<T>(T[,] from, T[,] to, int ticks)
    {
        for (int r = 0; r < from.GetLength(0); r++) Array.Copy(from, r * from.GetLength(1), to, r * to.GetLength(1), ticks);
    }

    /// <summary>How far there is anything, also past the end, where bars that were cut off wait.</summary>
    private int Reach()
    {
        int t = Capacity;
        while (t > Math.Max(End, Groove.HomeTicks))
        {
            for (int track = 0; track < Groove.TrackCount; track++) if (!IsEmptyAt(track, t - 1)) return t;
            t--;
        }
        return t;
    }

    public void CopyFrom(Pattern other)
    {
        int there = other.Reach();
        Reserve(there);
        Fit(other.Bars);
        CopyRows(other.Hits.Raw, Hits.Raw, there);
        CopyRows(other.Ticks, Ticks, there);
        for (int t = there; t < Capacity; t++)
        {
            for (int d = 0; d < Groove.RowCount; d++) Hits[d, t] = Hit.Off;
            for (int l = 0; l < Groove.LineCount; l++) Ticks[l, t] = default;
        }
        Bars = other.Bars;
    }

    /// <summary>What a drum does on a 64th. Safe from the audio thread while the pattern is being changed.</summary>
    public Hit HitAt(int row, int tick) => Hits is var h && tick < h.GetLength(1) ? h[row, tick] : Hit.Off;
    /// <summary>The thirds of a 64th a drum on this 64th comes later.</summary>
    public int LateAt(int row, int tick) => Hits is var h && tick < h.GetLength(1) ? h.Late(row, tick) : 0;
    public NoteStep NoteAt(int line, int tick) => Ticks is var n && tick < n.GetLength(1) ? n[line, tick] : default;

    // For each hit: on its place, or a third or two thirds of a 64th later.
    private static readonly string[] HitLetters = ["...", "xab", "XAB", "?mn"];
    /// <summary>What a letter of drum text stands for.</summary>
    internal static (Hit Hit, int Late) ReadHit(char letter)
    {
        for (int h = 1; h < 4; h++) if (HitLetters[h].IndexOf(letter) is >= 0 and var late) return ((Hit)h, late);
        return default;
    }

    /// <summary>Sets a drum from text: x hit, X accent, ? maybe, anything else off. For triplets a, A, m come a third of a 64th later and b, B, n two. Each letter is a sixteenth, or a 64th after a slash. Short text repeats.</summary>
    public Pattern Drum(int drum, string steps)
    {
        int each = steps.StartsWith('/') ? 1 : Groove.TicksPerStep;
        if (each == 1) steps = steps[1..];
        for (int t = 0, end = EndOf(drum); t < end && steps.Length > 0; t++)
            if (t % each > 0) Hits[drum, t] = Hit.Off;
            else if (ReadHit(steps[t / each % steps.Length]) is var (hit, late)) Hits.Set(drum, t, hit, late);
        return this;
    }

    /// <summary>
    /// Sets a line from text: MIDI numbers with optional + (more notes), ! (accent), ~ (slide), > or >> (a third or two of a 64th later) and :length in 64ths, or - for a rest.
    /// A slash splits a sixteenth into 64ths. Short text repeats.
    /// </summary>
    public Pattern Line(int line, string steps)
    {
        var parts = steps.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0, end = Span(line) / Groove.TicksPerStep; i < end && parts.Length > 0; i++)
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
        foreach (string number in bits[0].TrimEnd('!', '~', '>').Split('+'))
            if (int.TryParse(number, out int n) && n is >= NoteStep.Lowest and <= NoteStep.Highest) note = note.With(n);
        if (note.IsRest) return default;
        int length = bits.Length > 1 && int.TryParse(bits[1], out int l) ? Math.Clamp(l, 0, NoteStep.Longest) : 0;
        return note with { Accent = bits[0].Contains('!'), Slide = bits[0].Contains('~'), Length = (short)length, Late = (byte)Math.Min(2, bits[0].Count(c => c == '>')) };
    }

    public void ClearLine(int line) { for (int t = 0; t < Capacity; t++) Ticks[line, t] = default; }
    public void ClearDrum(int drum) { for (int t = 0; t < Capacity; t++) Hits[drum, t] = Hit.Off; }

    public string DrumText(int drum)
    {
        bool fine = false;
        int end = EndOf(drum);
        for (int t = 0; t < end; t++) fine |= t % Groove.TicksPerStep > 0 && Hits[drum, t] != Hit.Off;
        var s = new StringBuilder(fine ? "/" : "");
        for (int t = 0; t < end; t += fine ? 1 : Groove.TicksPerStep) s.Append(HitLetters[(int)Hits[drum, t]][Hits.Late(drum, t)]);
        return s.ToString();
    }

    public string LineText(int line) => string.Join(' ', Enumerable.Range(0, Span(line) / Groove.TicksPerStep).Select(i =>
        string.Join('/', Enumerable.Range(0, Groove.TicksPerStep).Select(t => Ticks[line, i * Groove.TicksPerStep + t])
            .Select(n => n.IsRest ? "-" : $"{string.Join('+', n.All())}{(n.Accent ? "!" : "")}{(n.Slide ? "~" : "")}{new string('>', n.Late)}{(n.Length > 0 ? $":{n.Length}" : "")}")) is var s
            && s.EndsWith("/-/-/-") ? s[..^6] : s));
}

/// <summary>What every drum does on every 64th, and how many thirds of one later it plays, for triplets.</summary>
public sealed class HitGrid(byte[,] raw) : IEnumerable<byte>
{
    /// <summary>The hit in the lowest two bits, and the thirds above them.</summary>
    internal byte[,] Raw { get; } = raw;
    /// <summary>Changing one kind of hit into another keeps its place in a triplet.</summary>
    public Hit this[int row, int tick]
    {
        get => (Hit)(Raw[row, tick] & 3);
        set => Raw[row, tick] = (byte)(value == Hit.Off || (Raw[row, tick] & 3) == 0 ? (int)value : Raw[row, tick] & ~3 | (int)value);
    }
    public int Late(int row, int tick) => Raw[row, tick] >> 2;
    public void Set(int row, int tick, Hit hit, int late) => Raw[row, tick] = (byte)(hit == Hit.Off ? 0 : (int)hit | late << 2);
    internal void Copy(int row, int to, HitGrid from, int tick) => Raw[row, to] = from.Raw[row, tick];
    public int GetLength(int dimension) => Raw.GetLength(dimension);
    public IEnumerator<byte> GetEnumerator() => Raw.Cast<byte>().GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A pattern's drums or notes counted in sixteenths.</summary>
public sealed class Sixteenths<T>(Func<int, int, T> get, Action<int, int, T> set, Func<(int Rows, int Ticks)> size) : IEnumerable<T>
{
    public T this[int row, int step]
    {
        get => get(row, step * Groove.TicksPerStep);
        set => set(row, step * Groove.TicksPerStep, value);
    }
    public IEnumerator<T> GetEnumerator()
    {
        for (int r = 0; r < size().Rows; r++) for (int s = 0; s < size().Ticks / Groove.TicksPerStep; s++) yield return this[r, s];
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>The four patterns and the song that belong to a sound.</summary>
public sealed class Groove
{
    public const int DrumCount = 13, LineCount = 3, Steps = 16, TicksPerStep = 4, Ticks = Steps * TicksPerStep, HomeBars = 4, HomeTicks = Ticks * HomeBars, MaxBars = 256, MaxTicks = Ticks * MaxBars, PatternCount = 4, SampleCount = 4, RowCount = DrumCount + SampleCount, TrackCount = RowCount + LineCount, SongLength = 16, MaxSlots = 999;
    /// <summary>Instruments are counted with the drums and samples first, then the synth lines.</summary>
    public static int LineTrack(int line) => RowCount + line;
    public static readonly string[] DrumNames = ["KICK", "SNARE", "CLAP", "HAT", "OPENHAT", "TOM", "RIM", "BELL", "LO TOM", "HI TOM", "CRASH", "RIDE", "PEDAL", "SMP 1", "SMP 2", "SMP 3", "SMP 4"];
    public const int Kick = 0, Snare = 1, Clap = 2, Hat = 3, OpenHat = 4, Tom = 5, Rim = 6, Bell = 7, LowTom = 8, HighTom = 9, Crash = 10, Ride = 11, Pedal = 12;
    /// <summary>The drum rows from the deepest to the brightest, then the samples: the order they are shown in.</summary>
    public static readonly int[] RowOrder = [Kick, Snare, Rim, Clap, LowTom, Tom, HighTom, Pedal, Hat, OpenHat, Ride, Crash, Bell, 13, 14, 15, 16];
    public static readonly string[] LineNames = ["BASS", "LEAD", "CHORDS"];
    /// <summary>The note a step gets when it is first switched on.</summary>
    public static readonly byte[] HomeNotes = [36, 60, 48];

    private readonly byte[] _meters = new byte[TrackCount];
    private readonly Pattern[] _patterns;
    public Groove() => _patterns = [new(_meters), new(_meters), new(_meters), new(_meters)];
    /// <summary>An instrument's time signature, as its place in <see cref="Meter.Every"/>. It is the same in every pattern.</summary>
    public int MeterOf(int track) => _meters[track];
    /// <summary>Changes a time signature. With <paramref name="relay"/>, what is there keeps its place within the bar.</summary>
    public void SetMeter(int track, int meter, bool relay = true)
    {
        var (from, to) = (Meter.Every[_meters[track]], Meter.Every[meter]);
        _meters[track] = (byte)meter;
        foreach (var p in _patterns) p.Fit(p.Bars);
        if (relay) foreach (var p in _patterns) p.Relay(track, from, to);
    }
    public Pattern this[int i] => _patterns[i];
    /// <summary>The song's slots: at least sixteen, and as many more as it needs.</summary>
    public SongSlot[] Song { get; private set; } = new SongSlot[SongLength];
    /// <summary>How many slots there are up to the last one in use.</summary>
    public int SongUsed => Array.FindLastIndex(Song, s => s.Pattern > 0) + 1;
    /// <summary>Replaces the song's slots, leaving empty ones after them.</summary>
    public void SetSong(IEnumerable<SongSlot> slots)
    {
        SongSlot[] all = [.. slots.Take(MaxSlots)];
        int used = Array.FindLastIndex(all, s => s.Pattern > 0) + 1;
        var song = new SongSlot[Math.Max(SongLength, (used + SongLength - 1) / SongLength * SongLength)];
        Array.Copy(all, song, used);
        Song = song;
    }
    /// <summary>A slot of the song; those past the end are empty.</summary>
    public SongSlot SlotAt(int i) => i < Song.Length ? Song[i] : default;
    /// <summary>How much room the patterns take, in 64ths.</summary>
    public int Size => _patterns.Sum(p => p.Capacity);

    public string SongText
    {
        get => string.Join(' ', Song);
        set
        {
            var song = new List<SongSlot>();
            var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < Math.Min(MaxSlots, parts.Length); i++)
            {
                song.Add(default);
                var bits = parts[i].Split(':');
                if (bits[0].Length < 2 || bits[0][0] is < 'A' or > 'D' || !int.TryParse(bits[0][1..], out int bars)) continue;
                var heard = bits.Length > 1 && Enum.TryParse<Parts>(bits[1], out var p) && Enum.IsDefined(p) ? p : Parts.All;
                song[i] = new((byte)(bits[0][0] - 'A' + 1), (short)Math.Clamp(bars, 1, SongSlot.Longest), heard);
            }
            SetSong(song);
        }
    }

    public Groove Clone()
    {
        var g = new Groove();
        Array.Copy(_meters, g._meters, TrackCount);
        for (int i = 0; i < PatternCount; i++) g[i].CopyFrom(_patterns[i]);
        g.Song = [.. Song];
        return g;
    }
}

/// <summary>Makes beats and lines that fit together.</summary>
public static class GrooveMaker
{
    private static readonly string[][] Kicks = [["X...x...X...x..."], ["X.....x...x....."], ["X..x..x...x..x.."], ["X.......x.x.....", "X..x....x......."]];

    /// <summary>A sixteen-step part, cut or carried on to the bar of a drum with its own time signature.</summary>
    private static void Put(Pattern p, int row, string part)
    {
        if (p.IsOwn(row)) part = string.Concat(Enumerable.Range(0, p.MeterOf(row).Bar / Groove.TicksPerStep).Select(i => part[i % part.Length]));
        p.Drum(row, part);
    }

    public static void Beat(Random r, Pattern p)
    {
        bool Chance(double c) => r.NextDouble() < c;
        var kicks = Kicks[r.Next(Kicks.Length)];
        Put(p, 0, kicks[r.Next(kicks.Length)]);
        string back = Chance(0.7) ? "....X.......X..." : "........X.......";
        bool clap = Chance(0.4);
        Put(p, 1, clap ? "." : back);
        Put(p, 2, clap ? back : ".");
        Put(p, 3, new[] { "x.x.x.x.x.x.x.x.", "xxXxxxXxxxXxxxXx", "x.xxx.xxx.xxx.xx", "..x...x...x...x." }[r.Next(4)]);
        Put(p, 4, Chance(0.5) ? "..x...x...x...x." : "..............x.");
        int Steps(int row) => p.EndOf(row) / Groove.TicksPerStep;
        for (int d = 5; d < Groove.DrumCount; d++)
        {
            p.ClearDrum(d);
            for (int i = 0; i < Steps(d) && d < Groove.LowTom; i++)
                p.Drums[d, i] = Chance(0.09) ? Hit.On : Chance(0.08) ? Hit.Maybe : Hit.Off;
        }
        for (int i = 0; i < Steps(Groove.Snare); i++) // a few ghost notes
            if (p.Drums[1, i] == Hit.Off && Chance(0.07)) p.Drums[1, i] = Hit.Maybe;
        if (Chance(0.3)) p.Drums[Groove.Crash, 0] = Hit.On;
        if (Chance(0.4)) // the toms run down into the next time round
            foreach (var (tom, back2) in new[] { (Groove.HighTom, 4), (Groove.Tom, 3), (Groove.LowTom, 2) }) if (Steps(tom) >= back2) p.Drums[tom, Steps(tom) - back2] = Hit.On;
        if (Chance(0.3)) Drum(r, p, Groove.Ride);
        if (Chance(0.25)) Drum(r, p, Groove.Pedal);
    }

    /// <summary>A new part for one drum or sample; the others stay.</summary>
    public static void Drum(Random r, Pattern p, int row)
    {
        string[] parts = row switch
        {
            Groove.Kick => ["X...x...X...x...", "X.....x...x.....", "X..x..x...x..x..", "X.......x.x.....", "X..X..X.X..X..X.", "X...x..xX...x..."],
            Groove.Snare or Groove.Clap => ["....X.......X...", "........X.......", "....X..?.?..X...", "....X.......X..x", "...x..X....x..X.", "....X..x....X.xx"],
            Groove.Hat => ["x.x.x.x.x.x.x.x.", "xxXxxxXxxxXxxxXx", "x.xxx.xxx.xxx.xx", "..x...x...x...x.", "x?x?x?x?x?x?x?x?"],
            Groove.Pedal => ["....x.......x...", "x...x...x...x...", "..x...x...x...x.", "......x.......x."],
            Groove.OpenHat => ["..x...x...x...x.", "..............x.", "......x.......x.", "..x.......x....."],
            Groove.LowTom or Groove.Tom or Groove.HighTom => ["..............x.", "......x...x....x", "...x..?....x..?.", "..........x..x..", "............x?x?"],
            Groove.Crash => ["X...............", "X.......?......."],
            Groove.Ride => ["x...x...x...x...", "x...x.x.x...x.x.", "x.X.x.X.x.X.x.X.", "..x...x...x...x."],
            _ => ["..x..x....x..x..", "x..x..x...x.x...", "....x..x......x.", "?..?..?..?..?.?.", "......x.......x."],
        };
        Put(p, row, parts[r.Next(parts.Length)]);
        // Sometimes a hat or snare ends in a roll of 32nds or 64ths.
        if (row is not (Groove.Hat or Groove.Snare) || r.NextDouble() > 0.35) return;
        int each = r.Next(2) + 1;
        for (int end = p.EndOf(row), t = end - 8; t < end; t++) p.Hits[row, t] = t % each == 0 ? Hit.On : Hit.Off;
    }

    /// <summary>What each beat style plays: rows with one or more sixteen-step parts to choose from.</summary>
    private static readonly (int Row, string[] Parts)[][] BeatStyles =
    [
        [],
        [(Groove.Kick, ["X...X...X...X..."]), (Groove.Clap, ["....X.......X..."]), (Groove.OpenHat, ["..x...x...x...x."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "xx.xxx.xxx.xxx.x", "................"]), (Groove.Rim, ["................", "...x..x....x..?."])],
        [(Groove.Kick, ["X.......x.x.....", "X.....x.x.......", "X.x.....x.x....."]), (Groove.Snare, ["....X.......X..."]), (Groove.Hat, ["X.x.X.x.X.x.X.x."]), (Groove.Crash, ["................", "?..............."])],
        [(Groove.Kick, ["X..x......xx....", "X.....x...x..x..", "X.x.......x....."]), (Groove.Snare, ["....X.......X...", "....X..?.?..X..."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "x.xxx.x.x.xxx.x."]), (Groove.OpenHat, ["................", "..............x."])],
        [(Groove.Kick, ["X.....x....x....", "X..x......x..x..", "X.........x....."]), (Groove.Clap, ["........X......."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "x.xxx.x.xxx.x.xx"]), (Groove.OpenHat, ["................", "......x........."]), (Groove.Rim, ["................", "...?.......?...."])],
        [(Groove.Kick, ["X.x.......xx....", "X.x...x...x.....", "X..x..x..x......"]), (Groove.Snare, ["....X..x.x..X..x", "....X..x.x....X.", "....X?.x.?x.X..?"]), (Groove.Hat, ["x.x.x.x.x.x.x.x."]), (Groove.Ride, ["................", "x...x...x...x..."])],
        [(Groove.Kick, ["X...X...X...X...", "X...X...X...X.x."]), (Groove.Hat, ["..X...X...X...X.", "xxXxxxXxxxXxxxXx"]), (Groove.Rim, ["...x..x....x....", "x..x..x...x..x.."]), (Groove.Clap, ["................", "....X.......X..."]), (Groove.LowTom, ["................", "..........x..x.?"])],
        [(Groove.Kick, ["X.........x.....", "X..x............", "X.....x........."]), (Groove.Snare, ["........X......."]), (Groove.Hat, ["x...x...x...x...", "x.x.x.x.x.x.x.x."]), (Groove.LowTom, ["................", "..............xx"])],
        [(Groove.Kick, ["........X......."]), (Groove.Rim, ["........X.......", "........X..?..x."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "..x...x...x...x."]), (Groove.OpenHat, ["................", "......x........."]), (Groove.HighTom, ["................", ".............x.?"])],
        [(Groove.Kick, ["X..xx..xX..xx..x", "X.....x.X.....x."]), (Groove.Rim, ["X..x..x...x..x..", "x..x...x..x..x.."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "xxxxxxxxxxxxxxxx"]), (Groove.Pedal, ["....x.......x..."])],
        [(Groove.Kick, ["X.....x...x.....", "X..x..x.....x..."]), (Groove.Snare, ["....x..?.x..x..?", "...x..?...x...x."]), (Groove.Hat, ["x.xxx.xxx.xxx.xx"]), (Groove.Bell, ["x.x.xx.x.x.x.x.x", "x..x..x..x..x.x."]), (Groove.OpenHat, ["................", "......x.......x."])],
        [(Groove.Kick, ["X...x...X...x..."]), (Groove.Snare, ["X.xxX.xxX.xxXxxx", "X..xx.x.X..xxxxx", "X.x.xxx.X.x.xxxx"]), (Groove.Crash, ["................", "x..............."])],
        [(Groove.Kick, ["X...X...X...X..."]), (Groove.Snare, ["....X.......X...", "....X.......X..?"]), (Groove.OpenHat, ["..X...X...X...X."]), (Groove.Hat, ["xx.xxx.xxx.xxx.x", "x...x...x...x..."])],
        [(Groove.Kick, ["X.........x.....", "X.x.......x.....", "X.........x..x.."]), (Groove.Snare, ["....X.......X...", "....X..?.x..X..?"]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "xxx.xxx.xxx.xxx."]), (Groove.Rim, ["................", ".......?..?....?"])],
        [(Groove.LowTom, ["x...X...x...X...", "....X.......X..x"]), (Groove.Kick, ["x..xx..xx..xx..x"]), (Groove.Hat, ["XxxXXxxXXxxXXxxX", "xxxxxxxxxxxxxxxx"]), (Groove.Rim, ["x.x.xx.x.x.x.xx.", ".x.x.xx.x.x.xx.x"]), (Groove.Bell, ["................", "x.x..x.x..x.x..."])],
        [(Groove.Kick, ["X...X...X...X..."]), (Groove.Snare, ["...x..x....x..x.", "...X..X....X..X."]), (Groove.Hat, ["x.x.x.x.x.x.x.x.", "................"]), (Groove.Rim, ["................", "..............?x"])],
        [(Groove.Kick, ["XxxxXxxxXxxxXxxx", "X.xxX.xxX.xxX.xx", "X.xxx.X.X.xxx.X."]), (Groove.Snare, ["....X.......X..."]), (Groove.Ride, ["X...X...X...X...", "X.x.X.x.X.x.X.x."]), (Groove.Crash, ["................", "X..............."])],
        [(Groove.Kick, ["........X.......", "X.......X......."]), (Groove.Snare, ["....X.......X..."]), (Groove.Hat, ["x.X.x.X.x.X.x.X."]), (Groove.Rim, ["................", "..............xx"])],
        [(Groove.Kick, ["X...x...X...x...", "X.......X......."]), (Groove.Hat, ["X.xxX.xxX.xxX.xx"]), (Groove.Rim, ["..x...x...x...x."]), (Groove.Tom, ["................", ".............xx.", "...?..x........."])],
        [(Groove.Kick, ["X.........x.....", "X.....x...x....."]), (Groove.Clap, ["....X.......X..."]), (Groove.Hat, ["..x..xx...x..xx.", "..x...x..xx...x."]), (Groove.Rim, [".......x.x.....x", "...?...x........"])],
    ];

    /// <summary>A new beat in one of the styles of <see cref="PartStyle.Beat"/>.</summary>
    public static void Beat(Random r, Pattern p, int style)
    {
        if (style <= 0) { Beat(r, p); return; }
        for (int d = 0; d < Groove.DrumCount; d++) p.ClearDrum(d);
        foreach (var (row, parts) in BeatStyles[style]) Put(p, row, parts[r.Next(parts.Length)]);
        if (style == 4) // trap hats end in a roll
            for (int end = p.EndOf(Groove.Hat), each = r.Next(2) + 1, t = end - 8; t < end; t++) p.Hits[Groove.Hat, t] = t % each == 0 ? Hit.On : Hit.Off;
    }

    /// <summary>New bass, lead and chords that belong together. See <see cref="LineMaker"/>. Styles are those of <see cref="PartStyle"/>, one for each line.</summary>
    public static void Lines(Random r, Pattern p, int scale, int root, bool stray = false, int[]? styles = null)
    {
        for (int l = 0; l < Groove.LineCount; l++) p.ClearLine(l);
        var maker = new LineMaker(r, p, scale, root, stray);
        foreach (int l in new[] { 2, 0, 1 }) maker.Write(l, styles?[l] ?? 0); // chords first: the others follow them
    }

    /// <summary>
    /// A new part for one line in the key (minor when no scale is chosen), made to go with the lines and the kick that are there.
    /// With <paramref name="stray"/>, passing notes may step outside the key.
    /// </summary>
    public static void Line(Random r, Pattern p, int line, int scale, int root, bool stray = false, int style = 0) => new LineMaker(r, p, scale, root, stray).Write(line, style);
}
