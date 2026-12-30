using System.Text.Json;

namespace DroneSynth.Core;

public enum ClipKind { Beat, Fill, Bass, Melody, Chords, Mine }

/// <summary>A piece of music to put into a pattern: drum hits, or notes for one synth line. Places and lengths are in 64ths.</summary>
public sealed record Clip(string Name, string Note, int Length, IReadOnlyList<(int Tick, int Row, Hit Hit, int Late)> Hits, IReadOnlyList<(int Tick, NoteStep Note)> Notes)
{
    public bool IsDrums => Hits.Count > 0;

    /// <summary>Copies part of a pattern. The line is -1 for the drums.</summary>
    public static Clip From(string name, Pattern p, int line, int from, int to)
    {
        var hits = new List<(int, int, Hit, int)>();
        var notes = new List<(int, NoteStep)>();
        for (int t = from; t < Math.Min(to, p.Span(line)); t++)
            if (line >= 0) { if (!p.Ticks[line, t].IsRest) notes.Add((t - from, p.Ticks[line, t])); }
            else for (int d = 0; d < Groove.RowCount; d++) if (t < p.EndOf(d) && p.Hits[d, t] != Hit.Off) hits.Add((t - from, d, p.Hits[d, t], p.Hits.Late(d, t)));
        return new(name, "Yours", to - from, hits, notes);
    }

    /// <summary>
    /// Replaces what is there with the clip. A clip that runs past the end makes the pattern longer, one bar at a time. Drums go on the drum
    /// rows, notes on the line. With <paramref name="fill"/> it repeats until the end of the pattern. On an
    /// instrument with its own time signature each bar of the clip starts on a bar of the instrument.
    /// </summary>
    public void PutInto(Pattern p, int line, int at, bool fill = false)
    {
        int[] tracks = IsDrums ? [.. Enumerable.Range(0, Groove.RowCount)] : [Groove.LineTrack(line)];
        bool Barwise(int track) => p.IsOwn(track) && Length % Groove.Ticks == 0;
        int LengthOn(int track) => Barwise(track) ? Length / Groove.Ticks * p.MeterOf(track).Bar : Length;
        int StartOn(int track) => IsDrums && p.IsOwn(track) && at % Groove.Ticks == 0 ? at / Groove.Ticks * p.MeterOf(track).Bar : at;
        while (p.Bars < Groove.MaxBars && tracks.Any(track => StartOn(track) + LengthOn(track) > p.EndOf(track))) p.SetBars(p.Bars + 1);

        foreach (int track in tracks)
        {
            int end = p.EndOf(track), length = LengthOn(track), bar = p.MeterOf(track).Bar;
            // Where something in the clip goes, counted from the clip's start, or -1 when the instrument's bar is too short for it.
            int Place(int tick) => !Barwise(track) ? tick : tick % Groove.Ticks < bar ? tick / Groove.Ticks * bar + tick % Groove.Ticks : -1;
            for (int start = StartOn(track); start < end; start += length)
            {
                for (int t = start; t < Math.Min(start + length, end); t++)
                    if (IsDrums) p.Hits[track, t] = Hit.Off; else p.Ticks[line, t] = default;
                foreach (var (tick, row, hit, late) in Hits) if (row == track && Place(tick) is >= 0 and var to && start + to < end) p.Hits.Set(row, start + to, hit, late);
                foreach (var (tick, note) in Notes) if (Place(tick) is >= 0 and var to && start + to < end) p.Ticks[line, start + to] = note;
                if (!fill) break;
            }
        }
    }

    private sealed record HitDto(string Drum, int At, Hit Hit, int Late = 0);
    private sealed record NoteDto(int At, int[] Notes, bool Accent, bool Slide, int Length, int Late = 0);
    private sealed record Dto(int Length, List<HitDto>? Hits, List<NoteDto>? Notes);

    public string ToJson() => JsonSerializer.Serialize(new Dto(Length, [.. Hits.Select(h => new HitDto(Groove.DrumNames[h.Row], h.Tick, h.Hit, h.Late))],
        [.. Notes.Select(n => new NoteDto(n.Tick, [.. n.Note.All().Select(b => (int)b)], n.Note.Accent, n.Note.Slide, n.Note.Length, n.Note.Late))]));

    public static Clip FromJson(string name, string text)
    {
        var dto = JsonSerializer.Deserialize<Dto>(text) ?? throw new JsonException("Empty clip");
        int length = Math.Clamp(dto.Length, 1, Groove.MaxTicks);
        var hits = new List<(int, int, Hit, int)>();
        foreach (var h in dto.Hits ?? [])
            if (Array.IndexOf(Groove.DrumNames, h.Drum) is >= 0 and var row && h.At >= 0 && h.At < length && Enum.IsDefined(h.Hit)) hits.Add((h.At, row, h.Hit, Math.Clamp(h.Late, 0, 2)));
        var notes = new List<(int, NoteStep)>();
        foreach (var n in dto.Notes ?? [])
        {
            NoteStep step = default;
            foreach (int m in n.Notes ?? []) if (m is >= NoteStep.Lowest and <= NoteStep.Highest) step = step.With(m);
            if (!step.IsRest && n.At >= 0 && n.At < length) notes.Add((n.At, step with { Accent = n.Accent, Slide = n.Slide, Late = (byte)Math.Clamp(n.Late, 0, 2), Length = (short)Math.Clamp(n.Length, 0, NoteStep.Longest) }));
        }
        if (hits.Count + notes.Count == 0) throw new JsonException("Nothing in this clip");
        return new(name, "Yours", length, hits, notes);
    }
}

/// <summary>Ready-made beats, fills, basslines, melodies and chord progressions. Notes are written as steps of the scale, so they fit any key.</summary>
public static class ClipLibrary
{
    public static readonly (string Name, ClipKind Kind, string Note, string Text)[] All =
    [
        // Drums: a letter for the drum, then sixteenths (or 64ths after a slash). Bars are as long as the text.
        ("Four on the floor", ClipKind.Beat, "House", "K X...X...X...X... C ....X.......X... H ..x...x...x...x."),
        ("Deep house", ClipKind.Beat, "House, with an open hat", "K X...X...X...X... C ....x.......x... O ..x...x...x...x. H x.xxx.xxx.xxx.xx R ...x..x....x..?."),
        ("Techno", ClipKind.Beat, "Driving ride and rumble", "K X...X...X...X... D ..x...x...x...x. H xxxxxxxxxxxxxxxx L ..x..x....x..x.. S ............x..."),
        ("Boom bap", ClipKind.Beat, "Hip hop", "K X......x..x..... S ....X.......X... H x.x.x.x.x.x.x.x. O ..............x."),
        ("Trap", ClipKind.Beat, "Half time, rolling hats", "K X......x..x..... C ........X....... H /x...x...x...x...x...x...xxxx....x...x...x...x...x.x.x.x.x...x..."),
        ("Drum and bass", ClipKind.Beat, "Two-step", "K X.........x..... S ....X.......X... H x.x.x.x.x.x.x.x. D x...x...x...x..."),
        ("Amen style", ClipKind.Beat, "Broken beat, 2 bars", "K X.X.......xx....X.X.......X..... S ....X..x.x..X..x....X..x.x....X. D x.x.x.x.x.x.x.x.x.x.x.x.x.x.x.x. A ..........................X....."),
        ("Reggaeton", ClipKind.Beat, "Dembow", "K X...X...X...X... S ...x..x....x..x. H x.x.x.x.x.x.x.x."),
        ("Dub one drop", ClipKind.Beat, "Kick on three", "K ........X....... S ........X....... H x.xxx.x.x.x?x.x. R ...x......x..?.."),
        ("Rock", ClipKind.Beat, "Straight eighths", "K X.....x.X.x..... S ....X.......X... H x.x.x.x.x.x.x.x. A X..............."),
        ("Motorik", ClipKind.Beat, "Endless road", "K X.x.X.x.X.x.X.x. S ....X.......X... D x.x.x.x.x.x.x.x."),
        ("Electro", ClipKind.Beat, "Eighties machine", "K X..x..x...x..... S ....X.......X... B ..x..x....x..x.. H xxxxxxxxxxxxxxxx"),
        ("Industrial", ClipKind.Beat, "Heavy and broken", "K X..X..X...X.X... S ....X..x....X..X M ..x.......x..... B x.....x...x....."),
        ("Tribal toms", ClipKind.Beat, "Low and rolling", "K X.......X....... L ..x..x....x..x.. M ......x.......x. T ....x.......x.xx R x.x.x.x.x.x.x.x."),
        ("Afrobeat", ClipKind.Beat, "Bell pattern", "K X..x..x...x..x.. S ...x..x....x..x. B x.x.xx.x.x.xx.x. H ..x...x...x...x."),
        ("Bossa", ClipKind.Beat, "Soft rim clave", "K x..xx..xx..xx..x R x..x..x...x..x.. H x.x.x.x.x.x.x.x."),
        ("Jazz swing", ClipKind.Beat, "Triplet ride, hi-hat foot on 2 and 4", "D /x...............x.........b.....x...............x.........b..... P ....x.......x... K ?.......?......."),
        ("Slow 12", ClipKind.Beat, "Triplet hats, like a blues", "K X.......x....... S ....X.......X... H /x....a....b.....x....a....b.....x....a....b.....x....a....b....."),
        ("Waiting", ClipKind.Beat, "Sparse, for drones", "K X............... D ....?.......x... B ..........?..... L ..............x."),
        ("Snare roll", ClipKind.Fill, "Half a bar, up to 64ths", "S /x...x...x...x...x.x.x.x.xxxxxxX"),
        ("Tom run down", ClipKind.Fill, "Half a bar", "T xx...... M ..xx.... L ....xx.. K ......XX"),
        ("Tom gallop", ClipKind.Fill, "A whole bar", "T x.xxx.xx........ M ........x.xx.... L ............x.xx K X.......X......."),
        ("Hat stutter", ClipKind.Fill, "A quarter", "H /xxxx....x.x.xxxx"),
        ("Clap build", ClipKind.Fill, "A whole bar", "C x...x...x.x.xxXX K X...X...X.X.XXXX"),
        ("Crash landing", ClipKind.Fill, "Half a bar", "S x.xxX.X. K X...X.X. A ......X."),
        ("Triplet toms", ClipKind.Fill, "A whole bar", "S /X....a....b..... T /................x....a....b..... M /................................x....a....b..... L /................................................X....A....B....."),
        ("Drop out", ClipKind.Fill, "Half a bar of almost nothing", "K X....... R ......x."),

        // Notes: steps of the scale (0 is home, 7 the octave) on sixteenths, with ! accent, ~ slide and :length in 64ths.
        ("Root pulse", ClipKind.Bass, "Straight eighths", "0:6 . 0:6 . 0:6 . 0:6 . 0:6 . 0:6 . 0:6 . 0:6 ."),
        ("Off-beat", ClipKind.Bass, "Between the kicks", ". . 0:6 . . . 0:6 . . . 0:6 . . . 0:6 ."),
        ("Octave jump", ClipKind.Bass, "Disco", "0 . 7 . 0 . 7 . 0 . 7 . 0 . 7 7"),
        ("Acid", ClipKind.Bass, "Slides and accents", "0! 0 7~ 0 . 2 0! 7~ 0 0 . 3! 2~ 0 6 7~"),
        ("Rolling", ClipKind.Bass, "Techno", ". 0 0 0 . 0 0 0 . 0 0 0 . 0 0 2"),
        ("Long sub", ClipKind.Bass, "One deep note", "0:64 . . . . . . . . . . . . . . ."),
        ("Dub walk", ClipKind.Bass, "2 bars", "0:12 . . 0 . . 2:8 . 0:8 . -1:4 . -3:12 . . . 0:12 . . 0 . . 4:8 . 3:8 . 2:4 . -1:12 . . ."),
        ("Four-bar root move", ClipKind.Bass, "1 6 3 7", "0:16 . . . 0:8 . 0 . 0:16 . . . 0:8 . 0 . -2:16 . . . -2:8 . -2 . -2:16 . . . -2:8 . -2 . 2:16 . . . 2:8 . 2 . 2:16 . . . 2:8 . 2 . -1:16 . . . -1:8 . -1 . -1:16 . . . -1:8 . -1 ."),
        ("Climb", ClipKind.Melody, "Up and back", "0 . 2 . 4 . 7 . 9 . 7 . 4 . 2 ."),
        ("Falling", ClipKind.Melody, "Slow steps down", "7:16 . . . 6:16 . . . 4:16 . . . 2:16 . . ."),
        ("Question", ClipKind.Melody, "2 bars, with an answer", "0:8 . 2:8 . 4:16 . . . 3:8 . 2:8 . 1:16 . . . 0:8 . 2:8 . 4:8 . 6:8 . 7:32 . . . . . . ."),
        ("Night bells", ClipKind.Melody, "Sparse", "7 . . . . . 11 . . . 9 . . . . ."),
        ("Pentatonic run", ClipKind.Melody, "Quick", "0 2 3 4 6 7 6 4 3 2 0 2 3 . 0 ."),
        ("Trill", ClipKind.Melody, "Fast 32nds", "4/./5/. 4/./5/. 4/./5/. 4 . . . . 7:16 . . . 4:16 . . ."),
        ("Long arc", ClipKind.Melody, "4 bars", "0:64 . . . . . . . . . . . . . . . 4:48 . . . . . . . . . . . 5:16 . . . 7:64 . . . . . . . . . . . . . . . 4:32 . . . . . . . 2:32 . . . . . . ."),
        ("Syncopated", ClipKind.Melody, "Pushes the beat", "0 . . 4 . . 3 . . 2 . . 0 . 6 ."),

        // Chords: scale steps, or with 7 for a seventh; after a colon the length in bars.
        ("Home", ClipKind.Chords, "One chord, 1 bar", "1:1"),
        ("Home, wide", ClipKind.Chords, "A seventh, 1 bar", "1+7:1"),
        ("1 5 6 4", ClipKind.Chords, "The pop one, 4 bars", "1:1 5:1 6:1 4:1"),
        ("1 6 3 7", ClipKind.Chords, "Epic in minor, 4 bars", "1:1 6:1 3:1 7:1"),
        ("6 4 1 5", ClipKind.Chords, "Turned round, 4 bars", "6:1 4:1 1:1 5:1"),
        ("1 4 5 4", ClipKind.Chords, "Rock, 4 bars", "1:1 4:1 5:1 4:1"),
        ("2 5 1", ClipKind.Chords, "Jazz sevenths, 4 bars", "2+7:1 5+7:1 1+7:2"),
        ("1 7 6 5", ClipKind.Chords, "Falling, 4 bars", "1:1 7:1 6:1 5:1"),
        ("1 4", ClipKind.Chords, "Rocking, 2 bars", "1:1 4:1"),
        ("1 2", ClipKind.Chords, "Tension, 2 bars", "1:1 2:1"),
        ("1 6 4 5, quick", ClipKind.Chords, "Two chords a bar, 2 bars", "1:0.5 6:0.5 4:0.5 5:0.5"),
        ("House stabs", ClipKind.Chords, "Short, 1 bar", "1+7:.125 _:.25 1+7:.125 _:.25 1+7:.125 _:.125"),
        ("Dub skank", ClipKind.Chords, "Off the beat, 1 bar", "_:.125 1:.125 _:.125 1:.125 _:.125 1:.125 _:.125 1:.125"),
        ("Slow drift", ClipKind.Chords, "Two bars each, 4 bars", "1+7:2 6+7:2"),
    ];

    private const string Letters = "KSCHOMRBLTADP"; // in the order of the drum rows

    /// <summary>Makes a clip for a line in a key. Without a scale it is in minor.</summary>
    public static Clip Make(int index, int line, int scale, int root)
    {
        var (name, kind, note, text) = All[index];
        var hits = new List<(int, int, Hit, int)>();
        var notes = new List<(int, NoteStep)>();
        int length = 0;
        if (scale < 2) scale = 3;
        int size = Scales.All[scale].Notes.Length, home = Groove.HomeNotes[Math.Max(0, line)] + (root > 6 ? root - 12 : root);
        int Fit(int step) // a step of a seven-note scale, in whatever scale this is
        {
            int octave = (int)Math.Floor(step / 7.0), within = step - octave * 7;
            return octave * size + (int)Math.Round(within * size / 7.0);
        }
        byte Pitch(int step)
        {
            int n = Scales.Step(home, scale, step);
            while (n < NoteStep.Lowest) n += 12;
            while (n > NoteStep.Highest) n -= 12;
            return (byte)n;
        }

        var words = text.Split(' ');
        switch (kind)
        {
            case ClipKind.Beat or ClipKind.Fill:
                for (int i = 0; i < words.Length; i += 2)
                {
                    int row = Letters.IndexOf(words[i][0]), each = words[i + 1][0] == '/' ? 1 : Groove.TicksPerStep;
                    string steps = words[i + 1].TrimStart('/');
                    length = Math.Max(length, steps.Length * each);
                    for (int s = 0; s < steps.Length; s++)
                        if (Pattern.ReadHit(steps[s]) is { Hit: not Hit.Off } h) hits.Add((s * each, row, h.Hit, h.Late));
                }
                break;
            case ClipKind.Chords:
                foreach (string word in words)
                {
                    var bits = word.Split(':');
                    int ticks = (int)(double.Parse(bits[1], System.Globalization.CultureInfo.InvariantCulture) * Groove.Ticks);
                    if (bits[0] != "_")
                    {
                        int step = Fit(bits[0][0] - '1');
                        if (bits[0][0] > '5') step -= size; // the high ones sit below home, so the chords stay close together
                        NoteStep chord = default;
                        for (int i = 0; i < (bits[0].EndsWith("+7") ? 4 : 3); i++) chord = chord.With(Pitch(step + i * 2));
                        notes.Add((length, chord with { Length = (short)ticks }));
                    }
                    length += ticks;
                }
                break;
            default:
                foreach (string word in words)
                {
                    var fine = word.Split('/');
                    for (int t = 0; t < fine.Length; t++)
                    {
                        var bits = fine[t].Split(':');
                        if (int.TryParse(bits[0].TrimEnd('!', '~'), out int step))
                            notes.Add((length + t, new(Pitch(Fit(step)), bits[0].Contains('!'), bits[0].Contains('~'), bits.Length > 1 ? short.Parse(bits[1]) : (short)0)));
                    }
                    length += Groove.TicksPerStep;
                }
                break;
        }
        return new(name, note, length, hits, notes);
    }
}
