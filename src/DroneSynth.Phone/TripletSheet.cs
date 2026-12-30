using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Placing triplets: where, of which length, and which notes.</summary>
public sealed partial class PhoneApp
{
    private int _tripletTrack, _tripletAt, _tripletShape;

    private void OpenTriplet(int track, int tick)
    {
        tick = Math.Clamp(tick, 0, _app.EditPattern.EndOf(track) - 1);
        (_tripletTrack, _tripletAt) = (track, Triplet.Find(_app.EditPattern, track, tick)?.Start ?? tick);
        Open(Sheet.Triplet);
    }

    /// <summary>A small 3 where a triplet begins.</summary>
    private void TripletMark(int track, int tick, SKRect r, SKColor colour)
    {
        if (r.Width >= 9 && Triplet.Find(_app.EditPattern, track, tick) is var (start, _) && start == tick) _kit.Text("3", new(r.Left + 2, r.Top + 1, r.Left + 11, r.Top + 12), 9, colour, true);
    }

    private void PlaceTriplet(Triplet kind)
    {
        int track = _tripletTrack, line = track - Groove.RowCount, start = _app.PutTriplet(track, _tripletAt, kind, Math.Max(0, line < 0 ? 0 : _tripletShape));
        if (start < 0) return;
        _tripletAt = start;
        if (line >= 0) _note = start; else _beatLast = start;
        if (_chosen.Tick >= 0) _chosen = (start, line >= 0 ? _app.EditPattern.Ticks[line, start].Note : track);
        Hear(Math.Max(-1, line), line >= 0 ? _app.EditPattern.Ticks[line, start].Note : track);
    }

    private void TripletSheet(SKRect r)
    {
        var p = _app.EditPattern;
        int track = _tripletTrack, line = track - Groove.RowCount, grid = Grid, end = p.EndOf(track), steps = SquaresOf(p.MeterOf(track).Bar / Groove.TicksPerStep, grid), wide = steps * grid;
        _tripletAt = Math.Min(_tripletAt, end - 1);
        int views = (end + wide - 1) / wide, view = _tripletAt / wide, first = view * wide;
        bool low = r.Height < 330;
        var c = line < 0 ? Theme.Beat : Theme.Lines[line];
        var here = Triplet.Find(p, track, _tripletAt);

        var bottom = r.CutBottom(low ? 34 : 42);
        r.Bottom -= 8;
        if (views > 1) Places(bottom.Cell(0, 3, gap: 8), "triplet-part", $"{view + 1}/{views}", view, views, null, to => _tripletAt = to * wide);
        int many = views > 1 ? 3 : 2;
        _kit.Button(bottom.Cell(many - 2, many, gap: 8), "triplet-out", "Take out", () => { if (here is not null) _app.TakeTriplet(track, _tripletAt); else _app.Say("There's no triplet here"); }, size: 14);
        _kit.Button(bottom.Cell(many - 1, many, gap: 8), "triplet-undo", "Undo", _app.Undo, size: 14);

        if (!low) r.Top += _kit.Paragraph("Tap where it starts, then the kind of triplet. It takes the place of what is there. Each of its three notes can be changed on its own afterwards.", r, 13, Theme.Muted) + 8;
        var where = r.CutTop(low ? 66 : 96);
        r.Top += 8;
        for (int i = 0; i < steps; i++)
        {
            int tick = first + i * grid;
            if (tick >= end) break;
            var cell = StepCell(where, i, steps);
            int at = -1;
            for (int t = tick; t < Math.Min(end, tick + grid) && at < 0; t++) if (!p.IsEmptyAt(track, t)) at = t;
            bool part = here is var (from, kind) && at >= 0 && Triplet.Find(p, track, at)?.Start == from && at < from + kind.Span, chosen = _tripletAt >= tick && _tripletAt < tick + grid;
            _kit.Box(cell, part ? c : at >= 0 ? Theme.Mix(Theme.Raised, c, 0.45f) : Theme.Raised, 8);
            _kit.Text(at >= 0 && line >= 0 ? NoteNames.Of(_app.InKey(p.Ticks[line, at].Note)) : tick % Groove.TicksPerStep == 0 ? $"{(tick - tick / p.MeterOf(track).Bar * p.MeterOf(track).Bar) / Groove.TicksPerStep + 1}" : "·",
                cell, 12, part ? Theme.Ink : at >= 0 ? Theme.Text : Theme.Muted, at >= 0);
            if (chosen) _kit.Outline(cell, Theme.Text, 8);
            _kit.Zone(new($"triplet-at:{i}", cell) { Tap = _ => _tripletAt = at < 0 ? tick : Triplet.Find(p, track, at)?.Start ?? at });
        }

        if (line >= 0)
        {
            var shapes = r.CutBottom(low ? 34 : 40);
            r.Bottom -= 8;
            for (int i = 0; i < Triplet.Shapes.Length; i++)
            {
                int shape = i;
                _kit.Button(shapes.Cell(i, Triplet.Shapes.Length, gap: 5), $"triplet-shape:{i}", Triplet.Shapes[i].Name, () => { _tripletShape = shape; if (here is var (_, kind)) PlaceTriplet(kind); }, i == _tripletShape ? c : null, 12);
            }
        }
        r.Bottom = Math.Min(r.Bottom, r.Top + 76);
        for (int i = 0; i < Triplet.All.Length; i++)
        {
            var kind = Triplet.All[i];
            var cell = r.Cell(i, Triplet.All.Length, gap: 5);
            bool on = here?.Kind == kind;
            _kit.Box(cell, on ? c : Theme.Raised);
            var words = cell.Inset(3, 5);
            if (cell.Height > 44) _kit.Text(kind.About, words.CutBottom(words.Height * 0.42f), 11, on ? Theme.Ink : Theme.Muted);
            _kit.Text(kind.Name, words, 17, on ? Theme.Ink : Theme.Text, true);
            _kit.Zone(new($"triplet:{i}", cell) { Tap = _ => PlaceTriplet(kind) });
        }
    }
}
