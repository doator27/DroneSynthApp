namespace DroneSynth.Core;

/// <summary>
/// Writes bass, lead and chords that belong together. All three follow one chord progression, the bass lands with the kick, and the lead
/// repeats a short idea and comes to rest at the end. A part made on its own goes by what the others already play.
/// </summary>
internal sealed class LineMaker
{
    private const int Bass = 0, Lead = 1, Chords = 2, Tick = Groove.TicksPerStep;
    /// <summary>Progressions as semitones above the home note. Each scale uses its nearest chords.</summary>
    private static readonly int[][] Progressions =
    [
        [0, 9, 5, 7], [0, 8, 3, 10], [0, 7, 9, 5], [0, 5, 8, 7], [0, 10, 8, 10], [0, 3, 10, 5], [0, 5, 0, 7], [0, 0, 5, 7], [0, 8, 5, 10], [0, 5, 10, 3], [0, 4, 5, 7], [0, 2, 5, 0],
    ];

    private readonly Random _random;
    private readonly Pattern _p;
    private readonly int[] _scale;
    private readonly int _index, _root, _size;
    private readonly bool _stray;
    private readonly double _busy;
    private readonly int[] _good; // steps of the scale that carry a steady chord

    public LineMaker(Random random, Pattern pattern, int scale, int root, bool stray)
    {
        (_random, _p, _index, _root, _stray) = (random, pattern, scale < 2 ? 3 : scale, root > 6 ? root - 12 : root, stray);
        _scale = Scales.All[_index].Notes;
        _size = _scale.Length;
        _busy = random.NextDouble();
        int[] steady = [.. Enumerable.Range(0, _size).Where(d => Above(d, 7, 7) > 0)];
        _good = steady.Contains(0) ? steady : [0, .. steady];
    }

    private bool Chance(double c) => _random.NextDouble() < c;
    private T Any<T>(IReadOnlyList<T> from) => from[_random.Next(from.Count)];

    // ---- Harmony --------------------------------------------------------------------------------------------

    private int Semitones(int degree) => Scales.Step(0, _index, degree);
    /// <summary>How many scale steps up a note lies between two distances in semitones, or 0 when the scale has none.</summary>
    private int Above(int degree, int from, int to)
    {
        for (int s = 1; s <= _size; s++) if (Semitones(degree + s) - Semitones(degree) is var up && up >= from && up <= to) return s;
        return 0;
    }
    /// <summary>The chord on a step of the scale: that note, its third and its fifth, as far as the scale has them.</summary>
    private int[] Tones(int degree)
    {
        int third = Above(degree, 3, 4), fifth = Above(degree, 7, 7);
        if (third == 0) third = Above(degree, 5, 5);
        if (fifth == 0) fifth = Above(degree, 6, 8);
        return [.. new[] { 0, third, fifth }.Distinct().Select(s => (degree + s) % _size)];
    }
    private int Degree(int midi) => Array.IndexOf(_scale, ((Scales.SnapMidi(midi, _index, (_root + 12) % 12) - _root) % 12 + 12) % 12);

    private static int Apart(int a, int b) => Math.Min(((a - b) % 12 + 12) % 12, ((b - a) % 12 + 12) % 12);
    private int[] Progression()
    {
        int Miss(int[] p) => p.Sum(n => _good.Min(d => Apart(_scale[d], n)));
        int least = Progressions.Min(Miss);
        return Fit(Any([.. Progressions.Where(p => Miss(p) <= least)]));
    }
    private int[] Fit(int[] p) => [.. p.Select(n => _good.MinBy(d => Apart(_scale[d], n)))];

    private int BarOf(int line) => _p.MeterOf(Groove.LineTrack(line)).Bar / Tick;
    private int StepsOf(int line) => _p.Span(line) / Tick;
    private int BeatOf(int line) => _p.MeterOf(Groove.LineTrack(line)).Beat / Tick is var b && b > 1 ? b : 4;
    /// <summary>The beat nearest the middle of a bar.</summary>
    private int MiddleOf(int line) => Math.Max(1, (BarOf(line) / 2 + BeatOf(line) - 1) / BeatOf(line)) * BeatOf(line) is var m && m < BarOf(line) ? m : BarOf(line);
    private bool IsEmpty(int line) => Enumerable.Range(0, _p.Span(line)).All(t => _p.NoteAt(line, t).IsRest);
    /// <summary>The first note a line starts within a sixteenth.</summary>
    private NoteStep NoteIn(int line, int step)
    {
        for (int t = step * Tick; t < (step + 1) * Tick; t++) if (_p.NoteAt(line, t) is { IsRest: false } n) return n;
        return default;
    }

    /// <summary>The chord on every sixteenth, as steps of the scale: what the others already play, or something new.</summary>
    private int[] Harmony(int line)
    {
        if (line != Chords && !IsEmpty(Chords)) return Heard(Chords, 1);
        if (line != Bass && !IsEmpty(Bass)) return Heard(Bass, MiddleOf(Bass));
        return line == Lead || IsEmpty(Lead) ? Fresh(line == Lead ? Chords : line) : Under();
    }

    /// <summary>Chords for a melody that is there already: for each of its bars the one that suits it best, home if several do.</summary>
    private int[] Under()
    {
        int bar = BarOf(Lead), beat = BeatOf(Lead), now = 0;
        var harmony = new int[StepsOf(Lead)];
        for (int from = 0; from < harmony.Length; from += bar)
        {
            double Suits(int chord)
            {
                double sum = chord == 0 ? 0.5 : _random.NextDouble() * 0.4;
                for (int s = from; s < from + bar; s++)
                    if (NoteIn(Lead, s) is { IsRest: false } n && Tones(chord).Contains(Degree(n.Note))) sum += s == from ? 3 : s % beat == 0 ? 2 : 1;
                return sum;
            }
            if (Enumerable.Range(from, bar).Any(s => !NoteIn(Lead, s).IsRest)) now = _good.MaxBy(Suits);
            Array.Fill(harmony, now, from, bar);
        }
        return harmony;
    }

    private int[] Fresh(int line)
    {
        int bar = BarOf(line), steps = StepsOf(line), bars = steps / bar, middle = MiddleOf(line);
        var chords = Progression();
        // Short patterns may change chord halfway through the bar, and one bar can also stay on its chord.
        bool halves = middle < bar && (bars == 1 ? Chance(0.75) : bars == 2 && Chance(0.4));
        if (bars * (halves ? 2 : 1) == 2) chords = [chords[0], Chance(0.5) ? chords[^1] : chords[1]];
        return [.. Enumerable.Range(0, steps).Select(s => chords[(halves ? s / bar * 2 + (s % bar >= middle ? 1 : 0) : s / bar) % chords.Length])];
    }

    /// <summary>The chords another line implies, each lasting until the next. A bass is asked only at the start and middle of its bars.</summary>
    private int[] Heard(int line, int each)
    {
        int steps = StepsOf(line), bar = BarOf(line), now = -1;
        var harmony = new int[steps];
        for (int pass = 0; pass < 2; pass++) // twice, so that the last chord also covers a silent beginning
            for (int s = 0; s < steps; s++)
            {
                if ((each == 1 || s % bar == 0 || s % bar == each) && NoteIn(line, s) is { IsRest: false } n) now = Root(n);
                else if (now < 0 && NoteIn(line, s) is { IsRest: false } first) now = Root(first);
                harmony[s] = now;
            }
        // A chord struck just after a beat counts from that beat.
        int beat = BeatOf(line);
        for (int s = 0; s < steps && each == 1; s++)
            if (s % beat is > 0 and <= 2 && !NoteIn(line, s).IsRest)
                for (int b = s - 1; b >= s - s % beat && NoteIn(line, b).IsRest; b--) harmony[b] = harmony[s];
        return harmony;
    }
    private int Root(NoteStep n)
    {
        if (!n.IsChord) return Degree(n.Note);
        int[] notes = [.. n.All().Select(m => Degree(m))];
        return Enumerable.Range(0, _size).MaxBy(d => notes.Count(m => Tones(d).Contains(m)) * 4 + (notes[0] == d ? 3 : 0) + (notes.Contains(d) ? 1 : 0));
    }

    // ---- Parts ----------------------------------------------------------------------------------------------

    /// <summary>A step of the scale as a note between two others.</summary>
    private byte Note(int degree, int low, int high)
    {
        int n = Scales.Step(60 + _root, _index, degree);
        while (n > high) n -= 12;
        while (n < low) n += 12;
        return (byte)n;
    }
    /// <summary>When any note goes, a passing one may slip to the note outside the key just below or above it.</summary>
    private byte Pass(byte note)
    {
        if (!_stray || !Chance(0.5)) return note;
        foreach (int near in new[] { note - 1, note + 1 }) if (Scales.SnapMidi(near, _index, (_root + 12) % 12) != near) return (byte)near;
        return note;
    }

    /// <summary>Writes a line in one of its styles, see <see cref="PartStyle"/>.</summary>
    public void Write(int line, int style = 0)
    {
        var harmony = Harmony(line);
        _p.ClearLine(line);
        if (line == Bass) WriteBass(harmony, style);
        else if (line == Chords) WriteChords(harmony, style);
        else WriteLead(harmony, style);
    }

    private static bool Changes(int[] harmony, int s) => s % harmony.Length == 0 || harmony[s % harmony.Length] != harmony[s % harmony.Length - 1];

    private static readonly string[] Stutters = ["x.xx.xx.", "xx.xx.x.", "xxx.xxx."];

    private void WriteChords(int[] harmony, int style)
    {
        int bar = BarOf(Chords), steps = StepsOf(Chords), beat = BeatOf(Chords), middle = MiddleOf(Chords), low = 43 + _random.Next(4);
        // One rhythm all through: held chords, or strokes.
        int[] Every(int gap, int from = 0) => [.. Enumerable.Range(0, bar).Where(i => i % gap == from)];
        int[]? strokes = style switch
        {
            1 => null,
            2 => [0],
            3 => Every(beat),
            4 => Every(beat, Math.Max(1, beat / 2)),
            5 => Any<int[]>([[0, 3, 6, 10], [0, 3, 8, 11], [0, 6, 10, 14], [0, 3, 6, 9, 12]]),
            6 => Every(2),
            7 => [.. Enumerable.Range(0, bar).Where(i => Stutters[low % Stutters.Length][i % 8] == 'x')],
            8 => [.. Every(beat).Skip(1)],
            9 => Every(beat * 2, beat),
            10 => [0, beat + 2],
            11 => [0, 3, 6, 10, 12, 14],
            12 => [.. Every(beat, beat / 2), .. Every(beat, beat / 2 + 1)],
            13 => [.. Enumerable.Range(0, bar).Where(i => i % 4 != 1)],
            14 => Every(3),
            15 => [Math.Max(0, bar - beat / 2)],
            _ => _random.Next(5) switch { 0 => [0, middle], 1 => [0, 3, 6], 2 => [0, 6], 3 => [0, beat + 2, middle, middle + beat + 2], _ => null },
        };
        bool exact = style is 4 or 8 or 9 or 12 or 15; // these leave the first beat empty
        if (exact && !strokes!.Any(i => i < bar)) strokes = [0];
        for (int s = 0; s < steps; s++)
        {
            bool change = Changes(harmony, s) || s % bar == 0;
            if (exact ? !strokes!.Contains(s % bar) : !change && strokes?.Contains(s % bar) != true) continue;
            int until = s + 1;
            while (until < steps && !Changes(harmony, until) && until % bar != 0) until++;
            _p.Notes[Chords, s] = new(Note(harmony[s % harmony.Length], low, low + 11), change && strokes is not null && Chance(0.4), Length: (short)(strokes is null ? (until - s) * Tick : 0));
        }
    }

    private static readonly string[] Funk = ["R..R..O...R..O..", "R.O...R..R.O..F.", "R..O.R....O.R.F.", "R.....RO..R...OR"];

    // From the eleventh style on: Root, Third, Fifth, Sixth, Octave, or N for the root of the chord to come.
    private static readonly string[] Figures = ["R.R.T.T.F.F.S.F.", "R.RRR.RRR.RRR.RR", "..R...R...R...R.", ".RRR.RRR.RRR.RRR", "R.....F.....N...", "R.....R.T...F...", "R..F..O..R..F..O", "RRRRRRRRRRRRRRRR", "R.RO..O.R.RO.FO."];

    /// <summary>Bass from a figure: which note each sixteenth takes. The first note of every bar and chord is the root.</summary>
    private void WriteBass(int[] harmony, int style)
    {
        if (style == 0) { FollowKick(harmony); return; }
        if (style == 5) { Walk(harmony); return; }
        int bar = BarOf(Bass), steps = StepsOf(Bass), beat = BeatOf(Bass), low = 29 + _random.Next(4), since = 0;
        string funk = Any(Funk);
        for (int s = 0; s < steps; s++)
        {
            int at = s % bar, chord = style == 9 ? 0 : harmony[s % harmony.Length];
            bool change = Changes(harmony, s) || at == 0;
            if (change) since = 0; else since++;
            char play = change ? 'R' : style switch
            {
                1 or 9 => at % beat == 0 ? 'R' : '.',
                3 => since % (beat * 2) == 0 ? since / (beat * 2) % 2 == 1 ? 'F' : 'R' : '.',
                4 => since % 2 == 0 ? since / 2 % 2 == 1 ? 'O' : 'R' : '.',
                6 => since % 2 == 0 ? 'R' : '.',
                7 => since % 2 == 0 ? "RTFOFT"[since / 2 % 6] : '.',
                8 => funk[at % 16],
                >= 10 => Figures[style - 10][at % 16],
                _ => '.',
            };
            if (style is 12 or 13) play = bar <= 3 ? 'R' : Figures[style - 10][at % 16]; // these leave the beat to the kick
            if (play == '.') continue;
            if (play == 'N') chord = harmony[(s + beat) % steps % harmony.Length];
            byte root = Note(chord, low, low + 11), note = root;
            int fifth = Above(chord, 7, 7), third = Above(chord, 3, 4);
            if (play == 'F' && fifth > 0) note = Note(chord + fifth, root, root + 11);
            else if (play == 'T' && third > 0) note = Note(chord + third, root, root + 11);
            else if (play == 'S' && fifth > 0) note = Note(chord + fifth + 1, root, root + 11);
            else if (play is 'O' or 'F') note = (byte)(root + 12);
            int next = harmony[(s + 2) % steps % harmony.Length];
            // Quick figures step towards the next chord; the calm ones just change.
            if (!change && next != chord && (style is 6 or 8)) note = Pass(Note(next + (Chance(0.5) ? 1 : _size - 1), low, low + 11));
            int until = s + 1;
            while (until < steps && !Changes(harmony, until) && until % bar != 0) until++;
            short length = (short)(style switch { 2 => (until - s) * Tick, 1 or 3 or 9 => Math.Min(until - s, style == 3 ? beat * 2 : beat) * Tick * 3 / 4, _ => 0 });
            _p.Notes[Bass, s] = new(note, change || style is 6 && at % beat == 0, style == 8 && !change && Chance(0.15), length);
        }
    }

    /// <summary>A note on every beat: the root as a chord comes in, then steps and chord notes that arrive next to the following root.</summary>
    private void Walk(int[] harmony)
    {
        int bar = BarOf(Bass), steps = StepsOf(Bass), beat = BeatOf(Bass), direction = Chance(0.6) ? 1 : -1, at = 0;
        int Midi(int degree) => Scales.Step(36 + _root, _index, degree);
        // The nearest place to play a step of the scale, keeping to the bass's range.
        int Near(int degree, int from)
        {
            int best = degree;
            for (int d = degree - _size * 2; d <= degree + _size * 2; d += _size)
                if (Midi(d) is >= 28 and <= 50 && (Midi(best) is < 28 or > 50 || Math.Abs(d - from) < Math.Abs(best - from))) best = d;
            return best;
        }
        for (int s = 0; s < steps; s++)
        {
            bool change = Changes(harmony, s) || s % bar == 0;
            if (!change && s % bar % beat != 0) continue;
            int chord = harmony[s % harmony.Length], until = s + 1;
            while (until < steps && !Changes(harmony, until) && until % bar != 0) until++;
            bool lastBeat = until - s <= beat;
            int next = Near(harmony[until % steps % harmony.Length], at);
            if (change) at = Near(chord, at);
            else if (lastBeat) at = at == next + 1 || at != next - 1 && at < next ? next - 1 : next + 1; // beside the next root, never the same note again
            else
            {
                if (Midi(at) > 45) direction = -1; else if (Midi(at) < 33) direction = 1;
                at += direction;
                var tones = Tones(chord);
                if (Chance(0.6)) while (!tones.Contains((at % _size + _size) % _size)) at += direction;
            }
            int note = Midi(at);
            while (note > 52) note -= 12;
            while (note < 28) note += 12;
            _p.Notes[Bass, s] = new(!change && lastBeat ? Pass((byte)note) : (byte)note, change && Chance(0.4), Length: (short)(Math.Min(beat, until - s) * Tick * 7 / 8));
        }
    }

    private void FollowKick(int[] harmony)
    {
        int bar = BarOf(Bass), steps = StepsOf(Bass), beat = BeatOf(Bass);
        bool KickAt(int s) { for (int t = 0; t < Tick; t++) if (_p.HitAt(Groove.Kick, (s * Tick + t) % _p.EndOf(Groove.Kick)) is Hit.On or Hit.Accent) return true; return false; }
        bool kicks = Enumerable.Range(0, steps).Any(KickAt);
        // The same bar comes back each time: which places play, and whether they take the root, the fifth or the octave.
        int[] own = _random.Next(4) switch { 0 => [0, 3, 6, 8, 11, 14], 1 => [0, 2, 4, 6, 8, 10, 12, 14], 2 => [0, 6, 8, 14], _ => [0, 4, 8, 12] };
        var plays = new bool[bar];
        var role = new int[bar];
        for (int i = 0; i < bar; i++)
        {
            plays[i] = kicks ? Chance(i % beat == 0 ? 0.05 + _busy * 0.15 : i % 2 == 0 ? _busy * 0.45 : _busy * 0.12) : own.Contains(i % 16) && (i == 0 || Chance(0.6 + _busy * 0.4));
            role[i] = Chance(i % beat == 0 ? 0.75 : 0.45) ? 0 : 1 + _random.Next(2);
        }
        int low = 29 + _random.Next(4);
        for (int s = 0; s < steps; s++)
        {
            int chord = harmony[s % harmony.Length], at = s % bar;
            bool change = Changes(harmony, s) || at == 0;
            if (!change && !plays[at] && !(kicks && KickAt(s))) continue;
            byte root = Note(chord, low, low + 11), note = root;
            int fifth = Above(chord, 7, 7);
            if (!change) note = role[at] switch { 1 when fifth > 0 => Note(chord + fifth, root, root + 11), 2 => (byte)(root + 12), _ => root };
            // Just before a new chord, step towards it.
            int next = harmony[(s + 1) % steps % harmony.Length];
            if (next == chord) next = harmony[(s + 2) % steps % harmony.Length];
            if (!change && next != chord) note = Pass(Note(Chance(0.6) ? next + _size - 1 : next + 1, low, low + 11));
            else if (!change && at % 2 == 1) note = Pass(note);
            _p.Notes[Bass, s] = new(note, change && Chance(0.6), !change && at % beat != 0 && Chance(0.12));
        }
    }

    private void WriteLead(int[] harmony, int style)
    {
        if (style >= 3) { WriteFigure(harmony, style); return; }
        int bar = BarOf(Lead), steps = StepsOf(Lead), beat = BeatOf(Lead), middle = MiddleOf(Lead);
        // Ideas are a bar long; a single bar is a question and an answer.
        var parts = new List<(int From, int Long)>();
        for (int s = 0; s < steps; s += bar)
            if (steps == bar && middle < bar) { parts.Add((s, middle)); parts.Add((s + middle, bar - middle)); }
            else parts.Add((s, bar));

        var first = Idea(parts[0].Long, beat);
        var second = Idea(parts[^1].Long, beat);
        int[] form = Any<int[]>([[0, 0, 1, 2], [0, 1, 0, 2], [0, 0, 0, 2]]);
        int low = 57 + Math.Max(0, _root) / 2, last = Any(Tones(harmony[0])) + (Chance(0.5) ? _size : 0), start = last;
        for (int i = 0; i < parts.Count; i++)
        {
            var (from, length) = parts[i];
            int kind = style switch { 1 => 0, 2 => i % 2 == 1 ? 3 : 0, _ => i == parts.Count - 1 ? 2 : form[i % 4] };
            var idea = kind == 1 ? second : first;
            // The end takes up the beginning of the idea and comes to rest on a chord note.
            int rest = kind >= 2 ? Math.Max(0, length / 2 / beat * beat) : length;
            if (kind is not (1 or 3)) last = start; // the idea comes back at the same height
            foreach (var (at, move) in idea)
            {
                if (at >= rest || at >= length) break;
                Put(from + at, last + (kind == 3 ? -move : move), at % beat == 0, 0);
            }
            if (kind >= 2) Put(from + rest, last, true, (short)(Math.Max(1, Math.Min(length - rest, beat * 2)) * Tick));
        }

        void Put(int s, int degree, bool strong, short length)
        {
            degree = Math.Clamp(degree, -2, _size + 4);
            var tones = Tones(harmony[s % harmony.Length]);
            if (strong) // on the beat the melody agrees with the chord
                for (int away = 0; away <= _size; away++)
                {
                    int up = degree + away, down = degree - away;
                    if (tones.Contains((down % _size + _size) % _size)) { degree = down; break; }
                    if (tones.Contains((up % _size + _size) % _size)) { degree = up; break; }
                }
            last = degree;
            int note = Scales.Step(60 + _root, _index, degree);
            while (note > 86) note -= 12;
            while (note < low - 6) note += 12;
            _p.Notes[Lead, s] = new(strong ? (byte)note : Pass((byte)note), strong && Chance(0.25), !strong && Chance(0.1), length);
        }
    }

    /// <summary>Leads that are made of the chord or the scale rather than of an idea.</summary>
    private void WriteFigure(int[] harmony, int style)
    {
        int bar = BarOf(Lead), steps = StepsOf(Lead), beat = BeatOf(Lead), middle = MiddleOf(Lead), direction = 1, at = 0, count = 0;
        int gap = style == 3 && _busy > 0.5 ? 1 : 2, high = style == 6 ? 12 : 0;
        int[] few = Any<int[]>([[2], [4, 6], [6, 12], [0, 10], [3, 6]]);
        for (int s = 0; s < steps; s++)
        {
            int within = s % bar, chord = harmony[s % harmony.Length];
            bool change = Changes(harmony, s) || within == 0;
            var tones = Tones(chord);
            int Nearest(int degree) { for (int away = 0; ; away++) foreach (int d in new[] { degree - away, degree + away }) if (tones.Contains((d % _size + _size) % _size)) return d; }
            if (change) (count, direction) = (0, at > _size ? -1 : at < 1 ? 1 : direction);
            bool plays = style switch
            {
                3 => within % gap == 0,
                4 => bar <= beat || within < bar - beat, // a breath before the next bar
                5 => change || middle < bar && within == middle && _busy > 0.4,
                7 or 8 or 9 or 12 or 13 or 14 => within % 2 == 0,
                15 => within % 3 == 0,
                10 => within is 0 or 3 or 6 or 10 or 12 or 15,
                11 => within % (beat * 2) < beat || within % beat == 0,
                _ => few.Contains(within) || within == 0 && few[^1] >= bar && s % (bar * 2) == 0,
            };
            if (!plays) continue;
            if (style == 3)
            {
                // Up through the chord and its octave, then down again.
                int[] ladder = [.. tones.Select(t => t < tones[0] ? t + _size : t), tones[0] + _size];
                int round = Math.Max(1, ladder.Length * 2 - 2), k = count % round;
                at = ladder[k < ladder.Length ? k : round - k];
            }
            else if (style == 4)
            {
                if (count == 0) at = Nearest(at);
                else { if (at >= _size + 3) direction = -1; else if (at <= -1) direction = 1; else if (within % beat == 0 && Chance(0.25)) direction = -direction; at += direction; }
            }
            else if (style == 7) { if (within % beat == 0) at = Nearest(Math.Clamp(at + _random.Next(-2, 3), 0, _size + 2)); }
            else if (style == 8)
            {
                if (count == 0) at = Nearest(at);
                else { at += count % 2 == 1 ? direction * 2 : -direction; if (at > _size + 3) direction = -1; else if (at < 0) direction = 1; }
            }
            else if (style == 9) at = count == 0 ? Nearest(_size + 3) : at - 1;
            else if (style == 12) at = count == 0 ? Nearest(0) : at + 1;
            else if (style == 13) { if (count % 2 == 0) at = Nearest(Math.Clamp(at + _random.Next(-2, 3), -1, _size - 1)); }
            else if (style == 14) { if (count % 2 == 0) at = Nearest(Math.Clamp(at + _random.Next(-2, 3), 2, _size + 3)); }
            else if (style == 11) { if (within % beat == 0) at = Nearest(Math.Clamp(at + _random.Next(-2, 3), 0, _size + 2)); }
            else at = Nearest(Math.Clamp(at + _random.Next(-2, 3), 0, _size + 2));
            count++;
            int until = s + 1;
            while (until < steps && !(Changes(harmony, until) || until % bar == 0 || _busy > 0.4 && until % bar == middle)) until++;
            int note = Scales.Step(60 + _root + high, _index, style == 11 && within % 2 == 1 ? at + 1 : style == 13 && count % 2 == 0 ? at + _size : style == 14 && count % 2 == 0 ? 0 : at);
            while (note > 91) note -= 12;
            byte played = style == 4 && within % beat != 0 ? Pass((byte)note) : (byte)note;
            _p.Notes[Lead, s] = new(played, within % beat == 0 && Chance(0.3), Length: (short)(style == 5 ? (until - s) * Tick : style == 6 ? beat * Tick / 2 : 0));
        }
        if (IsEmpty(Lead)) _p.Notes[Lead, 0] = new((byte)Scales.Step(60 + _root, _index, Tones(harmony[0])[0]));
    }

    /// <summary>A short idea: places in the bar and how the melody moves to each. It leaves room to breathe at the end.</summary>
    private List<(int At, int Move)> Idea(int length, int beat)
    {
        var idea = new List<(int, int)>();
        int[] gaps = _busy > 0.6 ? [1, 2, 2, 2, 3] : _busy > 0.3 ? [2, 2, 3, 4] : [2, 3, 4, 4, 6];
        int direction = Chance(0.5) ? 1 : -1, end = Math.Max(1, length - (length > beat * 2 ? beat : 1));
        bool leapt = false;
        for (int at = Chance(0.75) || length <= beat ? 0 : 2; at < end; at += Any(gaps))
        {
            // Mostly steps; after a leap it turns back.
            int move = idea.Count == 0 ? 0 : leapt ? -direction : Chance(0.15) ? 0 : Chance(0.2) ? direction * 3 : direction;
            leapt = Math.Abs(move) > 1;
            if (leapt || Chance(0.25)) direction = -direction;
            if (leapt) direction = -direction; // the next one goes back by itself
            idea.Add((at, move));
        }
        return idea;
    }
}
