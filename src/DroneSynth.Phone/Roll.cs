using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>
/// The piano roll. One part at a time with the others faint behind it; while playing, every part at once until one is opened.
/// Tap to add, tap again to remove, drag a note to move it, drag its end to stretch it, drag an empty place to look around.
/// </summary>
public sealed partial class PhoneApp
{
    private const int RollSection = 4;
    private static readonly SKColor[] PartColors = [Theme.Beat, .. Theme.Lines];
    private int _rollSpan;                    // how many 64ths are on screen, 0 until the page is first shown
    private float _rollLeft;                  // the first of them
    private readonly float[] _rollTop = [float.NaN, float.NaN, float.NaN, float.NaN];
    private float _rollHeight;
    private readonly short[] _rollLength = new short[Groove.LineCount]; // what a new note gets, 0 = one step of the grid
    private bool _rollEditing, _rollSelect;
    private (int From, int To) _range;
    private (int Tick, int Row) _chosen = (-1, 0); // Row is a drum row or a note
    private Clip? _clip;

    private enum Grip { Look, Move, Stretch, Range }
    private sealed record RollDrag(Grip Grip, Pattern Before, int Tick, int Row, bool Changed);

    private void RollPage(SKRect r, int part)
    {
        bool playing = _app.Engine.Groove.Step >= 0;
        if (!playing) _rollEditing = false;
        var c = PartColors[part];
        int line = part - 1;
        if (_rollSpan == 0) _rollSpan = _wide ? 64 : 32;

        var bar = r.CutTop(36);
        var second = _wide ? bar.CutRight(bar.Width * 0.46f) : default;
        if (_wide) bar.Right -= 8;
        PatternBar(bar, c, () => { if (line < 0) _app.NewBeat(); else _app.NewLine(line); });
        r.Top += 5;
        if (!_wide) { second = r.CutTop(34); r.Top += 5; }

        if (playing && !_rollEditing) { Everything(second, r); return; }
        RollView(second, line, c, playing);
        var tools = r.CutBottom(38);
        r.Bottom -= 5;
        var a = _kit.Card(r);
        Roll(a, line, c);
        if (_rollSelect) RangeTools(tools, line, c); else RollTools(tools, line, c);
    }

    /// <summary>Length, grid and zoom.</summary>
    private void RollView(SKRect r, int line, SKColor c, bool playing)
    {
        if (playing)
        {
            _kit.Button(r.CutRight(44), "everything", "All", () => _rollEditing = false);
            r.Right -= 5;
        }
        var parts = r.Share(true, 5, 1.1f, 1.2f, 0.8f, 0.5f);
        BarsChoice(parts[0], c);
        GridChoice(parts[1], c);
        if (line >= 0) MeterButton(parts[3], Groove.LineTrack(line), c);
        else _kit.Button(parts[3], "meters", "Time", () => OpenMeter(-1), Enumerable.Range(0, Groove.RowCount).Any(_app.EditPattern.IsOwn) ? c : null, 12);
        _kit.Button(parts[2].Cell(0, 2, gap: 4), "zoom-", "−", () => Zoom(2), size: 18);
        _kit.Button(parts[2].Cell(1, 2, gap: 4), "zoom+", "+", () => Zoom(0.5f), size: 18);
    }

    private void Zoom(float by)
    {
        float middle = _rollLeft + _rollSpan / 2f;
        _rollSpan = Math.Clamp((int)(_rollSpan * by), 8, Groove.MaxTicks);
        _rollLeft = middle - _rollSpan / 2f;
    }

    /// <summary>How long the pattern is.</summary>
    private void BarsChoice(SKRect r, SKColor c)
    {
        _kit.Box(r, Theme.Raised);
        int[] bars = [1, 2, 4];
        for (int i = 0; i < 3; i++)
        {
            var cell = r.Cell(i, 3, gap: 0);
            int n = bars[i];
            bool on = _app.EditPattern.Bars == n;
            if (on) _kit.Box(cell.Inset(2), c, 8);
            _kit.Text(n == 1 ? "1 bar" : $"{n}", cell.Inset(2, 0), 12, on ? Theme.Ink : Theme.Text, on);
            _kit.Zone(new($"bars:{n}", cell) { Tap = _ => { _app.SetBars(n); _part = _drumBar = _note = 0; } });
        }
    }

    private void GridChoice(SKRect r, SKColor c)
    {
        var names = Params.Get(ParamId.NoteGrid).Options!;
        _kit.Box(r, Theme.Raised);
        for (int i = 0; i < names.Length; i++)
        {
            var cell = r.Cell(i, names.Length, gap: 0);
            int grid = i;
            bool on = grid == (int)_app.Get(ParamId.NoteGrid);
            if (on) _kit.Box(cell.Inset(2), c, 8);
            _kit.Text(names[i], cell.Inset(1, 0), 12, on ? Theme.Ink : Theme.Text, on);
            _kit.Zone(new($"{ParamId.NoteGrid}:{i}", cell) { Tap = _ => { _app.Set(ParamId.NoteGrid, grid); _part = _note / (Groove.Steps * Grid); } });
        }
    }

    private void RollTools(SKRect r, int line, SKColor c)
    {
        var p = _app.EditPattern;
        var (tick, row) = _chosen;
        bool there = tick >= 0 && tick < p.Span(line) && (line < 0 ? row < Groove.RowCount && p.Hits[row, tick] != Hit.Off : p.Ticks[line, tick].Has(row));
        _kit.Button(r.Cell(0, 6, gap: 4), "drop", "Drop in", () => OpenLibrary(line), c);
        _kit.Button(r.Cell(1, 6, gap: 4), "select", "Select", () => (_rollSelect, _range) = (true, default));
        if (line < 0)
        {
            var hit = there ? p.Hits[row, tick] : Hit.Off;
            void Make(Hit h) { if (there) _app.SetHit(row, tick, hit == h ? Hit.On : h); }
            _kit.Button(r.Cell(2, 6, gap: 4), "loud", "Loud", () => Make(Hit.Accent), hit == Hit.Accent ? c : null);
            _kit.Button(r.Cell(3, 6, gap: 4), "maybe", "Maybe", () => Make(Hit.Maybe), hit == Hit.Maybe ? c : null);
            int rolls = there ? _app.HitsIn(row, tick) : 0;
            _kit.Button(r.Cell(4, 6, gap: 4), "hit-roll", rolls > 1 ? $"Roll ×{rolls}" : "Roll", () => { if (there) { _app.RollDrum(row, tick); _chosen.Tick = tick - tick % Groove.TicksPerStep; } }, rolls > 1 ? c : null);
            _kit.Button(r.Cell(5, 6, gap: 4), "remove", "Remove", () => { if (there) _app.SetHit(row, tick, Hit.Off); });
            return;
        }
        var note = there ? p.Ticks[line, tick] : default;
        _kit.Button(r.Cell(2, 6, gap: 4), "accent", "Accent", () => { if (there) _app.SetTick(line, tick, note with { Accent = !note.Accent }); }, note.Accent ? c : null);
        _kit.Button(r.Cell(3, 6, gap: 4), "slide", "Slide", () => { if (there) _app.SetTick(line, tick, note with { Slide = !note.Slide }); }, note.Slide ? c : null);
        _kit.Button(r.Cell(4, 6, gap: 4), "fade", there ? LengthName(note.Length) : "Fade", () =>
        {
            if (there) _app.SetTick(line, tick, note with { Length = note.Length == 0 ? (short)Grid : (short)0 });
        }, there && note.Length == 0 ? c : null);
        _kit.Button(r.Cell(5, 6, gap: 4), "remove", "Remove", () => { if (there) _app.SetTick(line, tick, note.Without(row)); });
    }

    /// <summary>What can be done with a selected stretch of time.</summary>
    private void RangeTools(SKRect r, int line, SKColor c)
    {
        var (from, to) = _range;
        bool some = to > from;
        Clip Piece(string name) => Clip.From(name, _app.EditPattern, line, from, to);
        bool Nothing(Clip clip) { bool none = clip.Hits.Count + clip.Notes.Count == 0; if (none) _app.Say("Nothing in there yet"); return none; }
        _kit.Button(r.Cell(0, 5, gap: 4), "done", "Done", () => _rollSelect = false, c);
        _kit.Button(r.Cell(1, 5, gap: 4), "range-copy", "Copy", () =>
        {
            if (!some) { _app.Say("Drag across the notes to select them"); return; }
            if (Piece("Copied") is var clip && !Nothing(clip)) { _clip = clip; _app.Say(Word("Copied. Tap a place, then Paste")); }
        });
        _kit.Button(r.Cell(2, 5, gap: 4), "range-paste", "Paste", () =>
        {
            if (_clip is null) { _app.Say("Copy something first"); return; }
            if (_clip.IsDrums != line < 0) { _app.Say(_clip.IsDrums ? "These are drums: go to Drums to paste them" : "These are notes: choose Bass, Lead or Chords"); return; }
            int at = Math.Clamp(from, 0, _app.EditPattern.Span(line) - 1);
            _app.Change(p => _clip.PutInto(p, line, at));
            _range = (at, Math.Min(_app.EditPattern.Span(line), at + _clip.Length));
        });
        _kit.Button(r.Cell(3, 5, gap: 4), "range-save", "Save", () =>
        {
            if (!some) { _app.Say("Drag across the notes to select them"); return; }
            if (Piece("Mine") is var clip && !Nothing(clip)) _host.AskText("Save clip as", "", name => _app.SaveClip(name, clip));
        });
        _kit.Button(r.Cell(4, 5, gap: 4), "range-delete", "Delete", () =>
        {
            if (some) _app.Change(p =>
            {
                for (int t = from; t < to; t++)
                    if (line >= 0) p.Ticks[line, t] = default;
                    else for (int d = 0; d < Groove.RowCount; d++) p.Hits[d, t] = Hit.Off;
            });
        });
    }

    private static readonly string[] RowNames = ["Kick", "Snare", "Clap", "Hat", "Open", "Mid tom", "Rim", "Bell", "Lo tom", "Hi tom", "Crash", "Ride", "Smp 1", "Smp 2", "Smp 3", "Smp 4"];
    private static readonly bool[] BlackKeys = [false, true, false, true, false, false, true, false, true, false, true, false];

    /// <summary>The rows from top to bottom: drums from bright to deep, or the notes of the key from high to low.</summary>
    private int[] RollRows(int line) => line < 0 ? [.. Groove.RowOrder.Reverse()]
        : [.. Enumerable.Range(NoteStep.Lowest, NoteStep.Highest - NoteStep.Lowest + 1).Reverse().Where(n => _app.InKey(n) == n)];

    /// <summary>Where a held note stops: at its end, or where the line's next note starts. A fading one is drawn as long as a step of the grid.</summary>
    private static int NoteEnd(Pattern p, int line, int t, int grid)
    {
        int end = Math.Min(p.Span(line), t + (p.Ticks[line, t].Length is > 0 and var n ? n : grid));
        for (int i = t + 1; i < end; i++) if (!p.Ticks[line, i].IsRest) return i;
        return end;
    }

    private void Roll(SKRect a, int line, SKColor c)
    {
        var p = _app.EditPattern;
        int part = line + 1, grid = Grid;
        var rows = RollRows(line);
        // Drums can each go round at their own length: the view is as long as the longest, and every row has its own playhead.
        int whole = p.Span(line), bar = line < 0 ? Groove.Ticks : p.MeterOf(Groove.LineTrack(line)).Bar, beat = line < 0 ? 16 : p.MeterOf(Groove.LineTrack(line)).Beat;
        bool own = line >= 0 && p.IsOwn(Groove.LineTrack(line)), showing = _app.Engine.Groove.PlayingPattern == (int)_app.Get(ParamId.Pattern);
        int NowOf(int track) => showing ? _app.Engine.Groove.TickOf(track) : -1;
        int now = line >= 0 ? NowOf(Groove.LineTrack(line)) : showing ? _app.Engine.Groove.Tick : -1;
        int used = ((int)_app.Get(ParamId.GrooveLength) + 1) * Groove.TicksPerStep; // of each bar

        var map = a.CutTop(24);
        a.Top += 5;
        float rowH = line < 0 ? Math.Max(24, a.Height / rows.Length) : 27, span = Math.Min(_rollSpan, whole), most = Math.Max(0, rows.Length * rowH - a.Height);
        _rollLeft = Math.Clamp(_rollLeft, 0, whole - span);
        if (_rollHeight != a.Height) { Array.Fill(_rollTop, float.NaN); _rollHeight = a.Height; } // turned: start again from the usual place
        ref float top = ref _rollTop[part];
        if (float.IsNaN(top)) top = line < 0 ? most : Math.Max(0, Array.FindIndex(rows, n => n <= Groove.HomeNotes[line] + 7)) * rowH - a.Height / 2;
        top = Math.Clamp(top, 0, most);
        var keys = a.CutLeft(50);
        a.Left += 2;
        map.Left = a.Left;

        // The whole pattern, small. Drag it to move along.
        _kit.Box(map, Theme.Raised, 6);
        float Small(float t) => map.Left + map.Width * t / whole;
        for (int t = 0; t < whole; t++)
        {
            int many = 0;
            if (line >= 0) many = p.Ticks[line, t].IsRest ? 0 : 2; else for (int d = 0; d < Groove.RowCount; d++) many += t < p.EndOf(d) && p.Hits[d, t] != Hit.Off ? 1 : 0;
            if (many > 0) _kit.Box(new(Small(t), map.MidY - Math.Min(9, 2 + many * 1.6f), Small(line < 0 ? t + 1.6f : NoteEnd(p, line, t, 4)) - 0.5f, map.MidY + Math.Min(9, 2 + many * 1.6f)), c.WithAlpha(170), 1);
        }
        for (int b = bar; b < whole; b += bar) _kit.Box(new(Small(b) - 0.5f, map.Top, Small(b) + 0.5f, map.Bottom), Theme.Muted, 0);
        _kit.Outline(new(Small(_rollLeft), map.Top, Small(_rollLeft + span), map.Bottom), Theme.Text, 6, 1.5f);
        if (now >= 0) _kit.Box(new(Small(now) - 1, map.Top, Small(now) + 1, map.Bottom), Theme.Go, 0);
        void Look(Finger f) => _rollLeft = (f.At.X - map.Left) / map.Width * whole - span / 2;
        _kit.Zone(new("roll-map", map) { Slop = 2, Down = Look, Move = Look });

        // Rows
        float X(float t) => a.Left + (t - _rollLeft) / span * a.Width;
        float topNow = top;
        float Y(int row) => a.Top + row * rowH - topNow;
        int root = (int)_app.Get(ParamId.ScaleRoot);
        _kit.Canvas.Save();
        _kit.Canvas.ClipRect(new(keys.Left, a.Top, a.Right, a.Bottom));
        for (int i = (int)(top / rowH); i < rows.Length && Y(i) < a.Bottom; i++)
        {
            int n = rows[i];
            bool home = line >= 0 && (n - (_app.ActiveScale > 0 ? root : 0)) % 12 == 0, dark = line >= 0 && _app.ActiveScale == 0 ? BlackKeys[n % 12] : i % 2 == 0;
            var row = new SKRect(a.Left, Y(i), a.Right, Y(i) + rowH - 1);
            _kit.Box(row, home ? Theme.Mix(Theme.Raised, c, 0.18f) : dark ? Theme.Mix(Theme.Raised, Theme.Card, 0.55f) : Theme.Raised, 0);
            string name = line >= 0 ? NoteNames.Of(n) : n >= Groove.DrumCount ? _app.Patch.Samples[n - Groove.DrumCount] ?? RowNames[n] : RowNames[n];
            bool off = line < 0 && _app.Get(Params.RowOn(n)) > 0;
            var key = new SKRect(keys.Left, row.Top, keys.Right, row.Bottom);
            _kit.Box(key, line >= 0 && !BlackKeys[n % 12] ? new(0xD8, 0xDC, 0xE4) : new(0x1B, 0x20, 0x2A), 3);
            if (line < 0 && p.IsOwn(n)) _kit.Text(MeterName(n), key.CutRight(20).Inset(1, 0), 9, c, true);
            _kit.Text(name, key.Inset(4, 0), 11, off ? Theme.Danger : line >= 0 && !BlackKeys[n % 12] ? Theme.Ink : Theme.Text, home, -1);
        }
        _kit.Canvas.Restore();

        _kit.Canvas.Save();
        _kit.Canvas.ClipRect(a);
        int each = a.Width / span * grid >= 7 ? grid : Groove.TicksPerStep;
        for (int t = (int)_rollLeft / each * each; t < _rollLeft + span; t += each)
        {
            bool first = t % bar == 0, strong = t % bar % beat == 0;
            _kit.Box(new(X(t) - (first ? 1 : 0.5f), a.Top, X(t) + (first ? 1 : 0.5f), a.Bottom), first ? Theme.Muted : strong ? Theme.Line : Theme.Card, 0);
            if (line >= 0 && !own && t % Groove.Ticks >= used) _kit.Box(new(X(t), a.Top, X(t + each), a.Bottom), Theme.Card.WithAlpha(170), 0); // left out by a shorter bar
        }
        for (int i = (int)(top / rowH); line < 0 && i < rows.Length && Y(i) < a.Bottom; i++)
        {
            // Each drum's own bars, and what lies past its end.
            int d = rows[i], end = p.EndOf(d), drumBar = p.MeterOf(d).Bar;
            void Shade(int from, int to) => _kit.Box(new(X(from), Y(i), X(to), Y(i) + rowH - 1), Theme.Card.WithAlpha(200), 0);
            if (end < whole) Shade(end, whole);
            if (p.IsOwn(d)) for (int t = drumBar; t <= end; t += drumBar) _kit.Box(new(X(t) - 1, Y(i), X(t) + 1, Y(i) + rowH - 1), c, 0);
            else if (used < Groove.Ticks) for (int t = 0; t < end; t += Groove.Ticks) Shade(t + used, t + Groove.Ticks);
        }

        // The other parts, faint
        var where = new Dictionary<int, int>();
        for (int i = 0; i < rows.Length; i++) where[rows[i]] = i;
        for (int l = 0; l < Groove.LineCount; l++)
        {
            if (l == line) continue;
            for (int t = 0, end = p.Span(l); t < whole; t++) // shorter parts come round again
                foreach (int n in _app.Sounding(l, p.Ticks[l, t % end]))
                {
                    float y = line >= 0 ? where.TryGetValue(n, out int at) ? Y(at) + rowH * 0.25f : -99 : a.Bottom - (n - NoteStep.Lowest) / 80f * a.Height;
                    _kit.Box(new(X(t) + 1, y, X(t - t % end + NoteEnd(p, l, t % end, 4)) - 1, y + (line >= 0 ? rowH * 0.5f : 3)), Theme.Lines[l].WithAlpha(60), 2);
                }
        }
        if (line >= 0)
            for (int i = 0; i < Groove.RowCount; i++)
                for (int t = 0, end = p.EndOf(Groove.RowOrder[i]); t < whole; t++)
                    if (p.Hits[Groove.RowOrder[i], t % end] != Hit.Off) _kit.Box(new(X(t) + 1, a.Bottom - 5 - i * 4, X(t + 2), a.Bottom - 2 - i * 4), Theme.Beat.WithAlpha(75), 1);

        // This part
        var blocks = new List<(int Tick, int Row, SKRect Area)>();
        for (int t = 0; t < whole; t++)
        {
            if (line < 0)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    if (t >= p.EndOf(rows[i]) || p.Hits[rows[i], t] == Hit.Off) continue;
                    var hit = p.Hits[rows[i], t];
                    int end = t + Math.Max(grid, 1);
                    for (int n = t + 1; n < end && n < p.EndOf(rows[i]); n++) if (p.Hits[rows[i], n] != Hit.Off) end = n;
                    var box = new SKRect(X(t) + 1, Y(i) + 2, Math.Max(X(t) + 4, X(end) - 1), Y(i) + rowH - 3);
                    if (hit == Hit.Maybe) _kit.Outline(box, c, 5); else _kit.Box(box, hit == Hit.Accent ? c : Theme.Mix(Theme.Card, c, 0.62f), 5);
                    if (_chosen == (t, rows[i])) _kit.Outline(box, Theme.Text, 5);
                    blocks.Add((t, rows[i], box));
                }
                continue;
            }
            var step = p.Ticks[line, t];
            if (step.IsRest) continue;
            float right = X(NoteEnd(p, line, t, grid)) - 1;
            if (!step.IsChord) // what the line's chord setting adds
                foreach (int n in _app.Sounding(line, step))
                    if (n != _app.InKey(step.Note) && where.TryGetValue(n, out int extra)) _kit.Box(new(X(t) + 1, Y(extra) + 3, right, Y(extra) + rowH - 4), c.WithAlpha(80), 4);
            for (int k = 0; k < step.Count; k++)
            {
                int n = _app.InKey(step[k]);
                if (!where.TryGetValue(n, out int i)) continue;
                var box = new SKRect(X(t) + 1, Y(i) + 2, Math.Max(X(t) + 5, right), Y(i) + rowH - 3);
                _kit.Box(box, step.Accent ? c : Theme.Mix(Theme.Card, c, 0.62f), 5);
                if (step.Length > 0 && box.Width > 18) _kit.Box(new(box.Right - 5, box.Top + 5, box.Right - 3, box.Bottom - 5), Theme.Ink, 1); // the handle to stretch it by
                if (step.Slide) _kit.Box(new(box.Left - 4, box.MidY - 2, box.Left + 4, box.MidY + 2), Theme.Text, 2);
                if (box.Width > 34) _kit.Text(NoteNames.Of(n), box.Inset(5, 0), 11, step.Accent ? Theme.Ink : Theme.Text, true, -1);
                if (_chosen == (t, step[k])) _kit.Outline(box, Theme.Text, 5);
                blocks.Add((t, step[k], box));
            }
        }
        if (_rollSelect && _range.To > _range.From)
        {
            var box = new SKRect(X(_range.From), a.Top, X(_range.To), a.Bottom);
            _kit.Box(box, Theme.Text.WithAlpha(35), 0);
            _kit.Outline(box, Theme.Text, 3);
        }
        if (line >= 0) { if (now >= 0) _kit.Box(new(X(now) - 1, a.Top, X(now) + 1, a.Bottom), Theme.Go, 0); }
        else for (int i = 0; i < rows.Length; i++) if (NowOf(rows[i]) is >= 0 and var at) _kit.Box(new(X(at) - 1, Y(i), X(at) + 1, Y(i) + rowH), Theme.Go, 0);
        _kit.Canvas.Restore();

        // Touches
        int RowAt(float y) => Math.Clamp((int)((y - a.Top + topNow) / rowH), 0, rows.Length - 1);
        int TickAt(float x) => Math.Clamp((int)(_rollLeft + (x - a.Left) / a.Width * span) / grid * grid, 0, whole - 1);
        (int Tick, int Row, SKRect Area)? Under(SKPoint at)
        {
            foreach (var b in blocks) if (b.Area.Contains(at)) return b;
            foreach (var b in blocks) if (b.Area.Inset(-6, -2).Contains(at)) return b; // small ones are hard to hit
            return null;
        }
        float perTick = a.Width / span;
        _kit.Zone(new("roll-keys", new(keys.Left, a.Top, keys.Right, a.Bottom))
        {
            Tap = f => Hear(line, rows[RowAt(f.At.Y)]),
            Move = f => _rollTop[part] -= f.Step.Y,
        });
        _kit.Zone(new("roll", a)
        {
            Second = at =>
            {
                if (_rollSelect || Under(at) is not { } b) return;
                if (line < 0) _app.SetHit(b.Row, b.Tick, Hit.Off); else _app.SetTick(line, b.Tick, p.Ticks[line, b.Tick].Without(b.Row));
                _chosen = (-1, 0);
            },
            Down = f =>
            {
                var hit = _rollSelect ? null : Under(f.At);
                var grip = _rollSelect ? Grip.Range : hit is not { } b ? Grip.Look : line >= 0 && f.At.X > b.Area.Right - Math.Clamp(b.Area.Width * 0.35f, 6, 22) ? Grip.Stretch : Grip.Move;
                var before = new Pattern();
                if (hit is not null) before.CopyFrom(p);
                f.Memory = new RollDrag(grip, before, hit?.Tick ?? TickAt(f.At.X), hit?.Row ?? 0, false);
            },
            Tap = f =>
            {
                int tick = TickAt(f.At.X), row = rows[RowAt(f.At.Y)];
                if (_rollSelect) { _range = (tick, Math.Min(whole, tick + grid)); return; }
                if (Under(f.At) is { } b)
                {
                    if (_chosen != (b.Tick, b.Row)) { _chosen = (b.Tick, b.Row); Hear(line, b.Row); return; }
                    if (line < 0) _app.SetHit(b.Row, b.Tick, Hit.Off); else _app.SetTick(line, b.Tick, p.Ticks[line, b.Tick].Without(b.Row));
                    _chosen = (-1, 0);
                    return;
                }
                if (line < 0 && tick >= p.EndOf(row)) { _app.Say($"{RowNames[row]} starts over before this ({MeterName(row)})"); return; }
                if (line < 0) _app.SetHit(row, tick, Hit.On);
                else
                {
                    var step = p.Ticks[line, tick];
                    if (step.Count == NoteStep.Most) { _app.Say("Four notes at once is the most"); return; }
                    _app.SetTick(line, tick, step.IsRest ? new((byte)row, Length: _rollLength[line] > 0 ? _rollLength[line] : (short)grid) : step.With(row));
                }
                _chosen = (tick, row);
                Hear(line, row);
            },
            Move = f =>
            {
                var d = (RollDrag)f.Memory!;
                float dx = f.At.X - f.Start.X;
                int over = (int)MathF.Round(dx / perTick / grid) * grid;
                switch (d.Grip)
                {
                    case Grip.Look:
                        _rollLeft -= f.Step.X / perTick;
                        _rollTop[part] -= f.Step.Y;
                        break;
                    case Grip.Range:
                        int from = TickAt(Math.Min(f.At.X, f.Start.X)), to = TickAt(Math.Max(f.At.X, f.Start.X)) + grid;
                        _range = (from, Math.Min(whole, to));
                        break;
                    case Grip.Stretch:
                        var held = d.Before.Ticks[line, d.Tick];
                        short length = (short)Math.Clamp((held.Length > 0 ? held.Length : grid) + over, Math.Min(grid, held.Length > 0 ? held.Length : grid), whole - d.Tick);
                        if (p.Ticks[line, d.Tick].Length == length) break;
                        _app.SetTick(line, d.Tick, held with { Length = length }, !d.Changed);
                        _rollLength[line] = length;
                        _chosen = (d.Tick, d.Row);
                        f.Memory = d with { Changed = true };
                        break;
                    default:
                        int down = (int)MathF.Round((f.At.Y - f.Start.Y) / rowH), start = Array.IndexOf(rows, line < 0 ? d.Row : _app.InKey(d.Row));
                        int row = rows[Math.Clamp(start + down, 0, rows.Length - 1)], tick = Math.Clamp(d.Tick + over, 0, (line < 0 ? p.EndOf(row) : whole) - 1);
                        if (_chosen == (tick, row) || (!d.Changed && tick == d.Tick && down == 0)) break;
                        _app.Change(q =>
                        {
                            q.CopyFrom(d.Before); // from where it started, so notes passed on the way stay as they were
                            if (line < 0) { var hit = q.Hits[d.Row, d.Tick]; q.Hits[d.Row, d.Tick] = Hit.Off; q.Hits[row, tick] = hit; return; }
                            var step = q.Ticks[line, d.Tick];
                            q.Ticks[line, d.Tick] = step.Without(d.Row);
                            q.Ticks[line, tick] = q.Ticks[line, tick] is { IsRest: false } other ? other.With(row) : new((byte)row, step.Accent, step.Slide, step.Length);
                        }, !d.Changed);
                        if (_chosen.Row != row) Hear(line, row);
                        _chosen = (tick, row);
                        f.Memory = d with { Changed = true };
                        break;
                }
            },
        });
    }

    /// <summary>Lets a note or drum be heard while nothing is playing.</summary>
    private void Hear(int line, int row) { if (_app.Engine.Groove.Step < 0) _app.Preview(line, row); }

    /// <summary>All the parts of the pattern that is playing. Tap one to change it.</summary>
    private void Everything(SKRect head, SKRect r)
    {
        bool endless = _app.Engine.Groove.PlayingPattern < 0;
        var p = endless ? _app.Engine.Groove.Current : _app.Patch.Groove[_app.Engine.Groove.PlayingPattern];
        IEnumerable<int> Heard(int line, NoteStep n) => endless ? n.All().Select(b => (int)b) : _app.Sounding(line, n); // endless music has a key of its own
        _kit.Text(Word(endless ? $"Endless music in {_app.Engine.Endless.KeyName}" : $"Pattern {(char)('A' + _app.Engine.Groove.PlayingPattern)}, everything. Tap a part to change it"), head.Inset(4, 0), 13, Theme.Muted, align: -1);
        var drums = Groove.RowOrder.Reverse().Where(d => Enumerable.Range(0, p.EndOf(d)).Any(t => p.Hits[d, t] != Hit.Off)).ToArray();
        var areas = r.Share(false, 5, 0.7f, 0.8f, 0.6f, Math.Clamp(drums.Length / 8f, 0.5f, 1.4f));
        for (int i = 0; i < 4; i++)
        {
            int part = i switch { 0 => 2, 1 => 3, 2 => 1, _ => 0 }, line = part - 1; // lead, chords, bass, drums
            var c = PartColors[part];
            var a = areas[i];
            _kit.Box(a, Theme.Card, 10);
            _kit.Zone(new($"part-view:{part}", a) { Tap = _ => (_tab[RollSection], _rollEditing) = (part, true) });
            var name = a.CutLeft(58).Inset(8, 2);
            int whole = p.Span(line), bar = line < 0 ? Groove.Ticks : p.MeterOf(Groove.LineTrack(line)).Bar, beat = line < 0 ? 16 : p.MeterOf(Groove.LineTrack(line)).Beat;
            int now = line < 0 ? -1 : _app.Engine.Groove.TickOf(Groove.LineTrack(line));
            if (line >= 0 && p.IsOwn(Groove.LineTrack(line))) _kit.Text(p.MeterOf(Groove.LineTrack(line)).Name, new(name.Left, name.MidY + 8, name.Right, name.MidY + 22), 11, Theme.Muted, true, -1);
            _kit.Text(Sections[RollSection].Tabs[part], name, 12, c, true, -1);
            a = a.Inset(2, 5);
            float X(float t) => a.Left + a.Width * t / whole;
            for (int t = 0; t < whole; t += t % bar + beat > bar ? bar - t % bar : beat) _kit.Box(new(X(t) - 0.5f, a.Top, X(t) + 0.5f, a.Bottom), t % bar == 0 ? Theme.Muted : Theme.Raised, 0);
            if (line < 0)
            {
                float h = a.Height / Math.Max(1, drums.Length);
                for (int d = 0; d < drums.Length; d++)
                {
                    now = _app.Engine.Groove.TickOf(drums[d]);
                    if (now >= 0) _kit.Box(new(X(now) - 1, a.Top + d * h, X(now) + 1, a.Top + (d + 1) * h), Theme.Go, 0);
                    if (p.EndOf(drums[d]) < whole) _kit.Box(new(X(p.EndOf(drums[d])), a.Top + d * h + 1, a.Right, a.Top + (d + 1) * h - 1), Theme.Raised.WithAlpha(120), 2); // it starts over here
                    for (int t = 0; t < p.EndOf(drums[d]); t++)
                        if (p.Hits[drums[d], t] is not Hit.Off and var hit)
                        {
                            bool lit = now >= t && now < t + 4;
                            _kit.Box(new(X(t) + 0.5f, a.Top + d * h + 1, Math.Max(X(t) + 2.5f, X(t + 3)), a.Top + (d + 1) * h - 1), lit ? Theme.Text : hit == Hit.Accent ? c : c.WithAlpha(150), 2);
                        }
                }
                now = -1;
            }
            else
            {
                int low = 127, high = 0;
                for (int t = 0; t < whole; t++) foreach (int n in Heard(line, p.Ticks[line, t])) (low, high) = (Math.Min(low, n), Math.Max(high, n));
                (low, high) = (low - 1, Math.Max(high + 1, low + 9));
                float h = a.Height / (high - low + 1);
                for (int t = 0; t < whole; t++)
                {
                    if (p.Ticks[line, t].IsRest) continue;
                    int end = NoteEnd(p, line, t, 4);
                    foreach (int n in Heard(line, p.Ticks[line, t]))
                        _kit.Box(new(X(t) + 0.5f, a.Top + (high - n) * h - 1, Math.Max(X(t) + 3, X(end) - 1), a.Top + (high - n + 1) * h + 1), now >= t && now < end ? Theme.Text : c, 2.5f);
                }
            }
            if (now >= 0) _kit.Box(new(X(now) - 1, a.Top - 3, X(now) + 1, a.Bottom + 3), Theme.Go, 0);
        }
    }

    // ---- Drop in --------------------------------------------------------------------------------------------

    private int _dropLine, _dropAt;
    private ClipKind _dropKind;
    private List<Clip> _library = [];

    private int DropBar => _dropLine < 0 ? Groove.Ticks : _app.EditPattern.MeterOf(Groove.LineTrack(_dropLine)).Bar;
    private int DropBars => _dropLine < 0 ? _app.EditPattern.Bars : _app.EditPattern.Span(_dropLine) / DropBar;

    private void OpenLibrary(int line)
    {
        _dropLine = line;
        if (line < 0 != _dropKind is ClipKind.Beat or ClipKind.Fill || _dropKind == ClipKind.Mine) _dropKind = line switch { < 0 => ClipKind.Beat, 0 => ClipKind.Bass, 1 => ClipKind.Melody, _ => ClipKind.Chords };
        int bar = DropBar;
        _dropAt = Math.Clamp((int)(_rollLeft + 8) / bar, 0, DropBars - 1) * bar;
        FillLibrary();
        Open(Sheet.Library);
    }

    private void FillLibrary()
    {
        if (_dropKind != ClipKind.Mine)
        {
            _library = [.. Enumerable.Range(0, ClipLibrary.All.Length).Where(i => ClipLibrary.All[i].Kind == _dropKind).Select(i => _app.LibraryClip(i, _dropLine))];
            return;
        }
        _library = [];
        foreach (string name in _app.Store.Clips())
        {
            Clip? clip = null;
            _app.Try($"read {name}", () => clip = _app.Store.LoadClip(name));
            if (clip is not null && clip.IsDrums == _dropLine < 0) _library.Add(clip);
        }
    }

    private void LibrarySheet(SKRect r)
    {
        var c = PartColors[_dropLine + 1];
        var kinds = _dropLine < 0 ? new[] { (ClipKind.Beat, "Beats"), (ClipKind.Fill, "Fills"), (ClipKind.Mine, "Mine") }
            : [(ClipKind.Bass, "Basslines"), (ClipKind.Melody, "Melodies"), (ClipKind.Chords, "Chords"), (ClipKind.Mine, "Mine")];
        var top = r.CutTop(38);
        for (int i = 0; i < kinds.Length; i++)
        {
            var (kind, name) = kinds[i];
            _kit.Button(top.Cell(i, kinds.Length, gap: 5), $"kind:{kind}", name, () => { _dropKind = kind; _scroll = _scrollSpeed = 0; FillLibrary(); }, kind == _dropKind ? c : null);
        }
        r.Top += 6;
        var place = r.CutTop(34);
        r.Top += 8;
        _kit.Text("Put it at", place.CutLeft(62), 13, Theme.Muted, align: -1);
        int bars = DropBars, chosen = _chosen.Tick >= 0 && _chosen.Tick < _app.EditPattern.Span(_dropLine) && _chosen.Tick % DropBar > 0 ? _chosen.Tick : -1, n = bars + (chosen > 0 ? 1 : 0);
        for (int i = 0; i < n; i++)
        {
            int at = i < bars ? i * DropBar : chosen;
            _kit.Button(place.Cell(i, n, gap: 4), $"place:{i}", i < bars ? $"Bar {i + 1}" : "My note", () => _dropAt = at, _dropAt == at ? c : null);
        }
        if (_library.Count == 0) { _kit.Paragraph(Word("Nothing here yet. In the piano roll tap Select, drag across the part you like, then tap Save."), r.Inset(4, 8), 15, Theme.Muted); return; }
        List(r, _library.Count, (i, whole, seen) =>
        {
            var clip = _library[i];
            var fill = ("Repeat", (SKColor?)c, (Action)(() => _app.Drop(clip, _dropLine, _dropAt, true)));
            if (_dropKind == ClipKind.Mine) Row(whole, seen, $"clip:{i}", clip.Name, LengthName(clip.Length), false, () => _app.Drop(clip, _dropLine, _dropAt, false), fill,
                (_confirmDelete == clip.Name ? "Sure?" : "Delete", Theme.Danger, () => Delete(clip.Name, () => _app.Store.DeleteClip(clip.Name), FillLibrary)));
            else Row(whole, seen, $"clip:{i}", clip.Name, clip.Note, false, () => _app.Drop(clip, _dropLine, _dropAt, false), fill);
        });
    }

    // ---- Sounds ---------------------------------------------------------------------------------------------

    private string _toneTitle = "";
    private Tone[] _tones = [];
    private int _toneDrum = -1;

    private void OpenTones(string title, Tone[] tones, int drum = -1)
    {
        (_toneTitle, _tones, _toneDrum) = (title, tones, drum);
        Open(Sheet.Tones);
    }

    private void TonesSheet(SKRect r) => List(r, _tones.Length, (i, whole, seen) =>
    {
        var t = _tones[i];
        Row(whole, seen, $"tone:{i}", t.Name, t.Note, t.Matches(_app.Patch), () => { _app.Use(t); if (_toneDrum >= 0) _app.Strike(_toneDrum); });
    });

    // ---- MIDI keyboards -------------------------------------------------------------------------------------

    private void OpenMidi() { Open(Sheet.Midi); if (Computer) _app.Midi?.Rescan(); (_app.Midi as IWirelessMidi)?.Search(); }

    private void MidiSheet(SKRect r)
    {
        var wireless = _app.Midi as IWirelessMidi;
        var devices = _app.Midi?.Devices ?? [];
        bool lately = _app.LastMidi > 0 && Environment.TickCount64 - _app.LastMidi < 1000;
        _kit.Text(devices.Count == 0 ? "Nothing connected" : $"Connected: {string.Join(", ", devices)}", r.CutTop(22), 14, devices.Count > 0 ? Theme.Go : Theme.Muted, true, -1);
        r.Top += _kit.Paragraph(lately ? "Receiving notes" : wireless is null ? "Plug a keyboard in, then open this again. To link one of its knobs, right-click a knob here." : "USB keyboards connect by themselves. For Bluetooth, switch the keyboard on and tap it below.", r, 13, lately ? Theme.Go : Theme.Muted) + 8;
        if (wireless is null) return;
        var tools = r.CutBottom(46);
        r.Bottom -= 8;
        _kit.Button(tools, "search", wireless.Searching ? "Looking… tap to stop" : "Look for Bluetooth keyboards", () => { if (wireless.Searching) wireless.StopSearching(); else wireless.Search(); }, wireless.Searching ? null : Theme.Play, 15);
        if (wireless.Problem is { } problem) r.Top += _kit.Paragraph(problem, r, 14, Theme.Danger) + 8;
        var found = wireless.Found;
        List(r, found.Count, (i, whole, seen) =>
        {
            var (id, name, connecting, connected) = found[i];
            Row(whole, seen, $"midi:{i}", name, connecting ? "Connecting…" : connected ? "Connected. Tap to disconnect" : "Tap to connect", connected, () => wireless.Toggle(id));
        });
    }

    // ---- Drum pads ------------------------------------------------------------------------------------------

    /// <summary>Sixteen pads, the deepest at the bottom left. Further up on a pad is louder.</summary>
    private void DrumPads(SKRect r)
    {
        int columns = _wide ? 8 : 4, rows = Groove.RowCount / columns;
        for (int i = 0; i < Groove.RowCount; i++)
        {
            int row = Groove.RowOrder[i];
            var cell = r.Cell(i % columns, columns, rows - 1 - i / columns, rows, 6);
            bool held = _kit.IsHeld($"pad:{row}"), sample = row >= Groove.DrumCount;
            var c = sample ? Theme.Lines[0] : Theme.Beat;
            _kit.Box(cell, held ? c : Theme.Mix(Theme.Raised, c, 0.22f), 12);
            _kit.Text(sample ? _app.Patch.Samples[row - Groove.DrumCount] ?? RowNames[row] : RowNames[row], cell.Inset(4, 0), 14, held ? Theme.Ink : Theme.Text, true);
            _kit.Zone(new($"pad:{row}", cell) { Down = f => _app.Strike(row, 1f - 0.6f * Math.Clamp((f.At.Y - cell.Top) / cell.Height, 0, 1)) });
        }
    }
}
