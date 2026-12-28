using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>The controls the pages are made of. Each call draws one and makes it touchable. Sizes are in dp.</summary>
public sealed class Kit(Controller app, TouchInput touch)
{
    public SKCanvas Canvas { get; internal set; } = null!;
    private readonly SKPaint _fill = new() { IsAntialias = true }, _stroke = new() { IsAntialias = true, IsStroke = true, StrokeCap = SKStrokeCap.Round };
    /// <summary>Drawn last, above everything else.</summary>
    internal Action? Overlay;
    /// <summary>Opens the details of a control after a long press.</summary>
    internal Action<ParamId, string>? Details;
    /// <summary>Opens typing for a control.</summary>
    internal Action<ParamId, string>? Typing;

    // ---- Drawing --------------------------------------------------------------------------------------------

    public SKPaint Fill(SKColor c) { _fill.Color = c; return _fill; }
    public SKPaint Stroke(SKColor c, float width) { _stroke.Color = c; _stroke.StrokeWidth = width; return _stroke; }
    public void Box(SKRect r, SKColor c, float corner = 10) => Canvas.DrawRoundRect(r, corner, corner, Fill(c));
    public void Outline(SKRect r, SKColor c, float corner = 10, float width = 2) => Canvas.DrawRoundRect(r.Inset(width / 2), corner, corner, Stroke(c, width));

    /// <summary>One line of text, shrunk and then cut to fit. Align: -1 left, 0 centre, 1 right.</summary>
    public void Text(string s, SKRect r, float size, SKColor c, bool bold = false, int align = 0)
    {
        var font = Theme.Font(size, bold);
        float w = font.MeasureText(s);
        while (w > r.Width && size > 10) { font = Theme.Font(size -= 1, bold); w = font.MeasureText(s); }
        if (w > r.Width)
        {
            while (s.Length > 1 && font.MeasureText(s + "…") > r.Width) s = s[..^1];
            s += "…";
            w = font.MeasureText(s);
        }
        var m = font.Metrics;
        float x = align < 0 ? r.Left : align > 0 ? r.Right - w : r.MidX - w / 2;
        Canvas.DrawText(s, x, r.MidY - (m.Ascent + m.Descent) / 2, SKTextAlign.Left, font, Fill(c));
    }

    /// <summary>Wrapped text. Returns the height used.</summary>
    public float Paragraph(string s, SKRect r, float size, SKColor c, bool draw = true)
    {
        var font = Theme.Font(size, false);
        float y = r.Top, h = size * 1.4f;
        string line = "";
        void Flush() { if (draw) Text(line, new(r.Left, y, r.Right, y + h), size, c, align: -1); y += h; }
        foreach (string word in s.Split(' '))
        {
            string next = line.Length == 0 ? word : line + " " + word;
            if (line.Length > 0 && font.MeasureText(next) > r.Width) { Flush(); line = word; }
            else line = next;
        }
        Flush();
        return y - r.Top;
    }

    public void Zone(Zone z) => touch.Add(z);
    public bool IsHeld(string id) => touch.IsHeld(id);

    /// <summary>A panel with an optional heading. Returns the space inside.</summary>
    public SKRect Card(SKRect r, string? title = null, SKColor? accent = null)
    {
        Box(r, Theme.Card, 14);
        var inside = r.Inset(10, 8);
        if (title is null) return inside;
        var head = inside.CutTop(18);
        Text(title, head.Inset(2, 0), 13, accent ?? Theme.Muted, true, -1);
        inside.Top += 4;
        return inside;
    }

    // ---- Words ----------------------------------------------------------------------------------------------

    /// <summary>Turns a panel legend such as BASS into Bass, leaving short codes and units alone.</summary>
    public static string Nice(string s) => s switch
    {
        "CHRD" => "Chords", "SQR" => "Square", "TRI" => "Triangle", "SAW" => "Saw", "U/D" => "Up/Down", "RND" => "Random", "UP" => "Up", "1/8T" => "1/8T", "ONE" => "Single",
        "TRI90" => "Tri 90°", "SQR90" => "Square 90°", "LOGTR" => "Log tri", "EXP" => "Expo", "ROUND" => "Round", "2BAR" => "2 bars",
        "CH/HALL" => "Chorus hall", "5TH" => "Fifth", "OCT" => "Octave", "MIN" => "Minor", "MAJ" => "Major", "MIN7" => "Minor 7", "MAJ7" => "Major 7", "SUS4" => "Sus 4",
        "CHROM" => "Chromatic", "DORIA" => "Dorian", "PENT+" => "Pent. major", "PENT-" => "Pent. minor", "5THS" => "Fifths",
        "OPENHAT" => "Open hat", "2xTRI" => "2× tri", "2xEXP" => "2× expo", "4xEXP" => "4× expo", "4xPAT" => "4× steps", "2xPAT" => "2× steps", "2xSAW" => "2× saw",
        _ when s.Length > 2 && s.Any(char.IsLetter) && !s.Any(char.IsLower) && !s.Contains('-') => s[0] + s[1..].ToLowerInvariant(),
        _ => s,
    };

    /// <summary>A control's value with its unit.</summary>
    public static string Value(ParamId id, float v)
    {
        string s = Params.Get(id).Format(v);
        if (id is ParamId.Pitch1 or ParamId.Pitch2 or ParamId.Cutoff1 or ParamId.Cutoff2 or ParamId.LfoRate or ParamId.LfoRate2 or ParamId.LineCutoff1 or ParamId.LineCutoff2 or ParamId.LineCutoff3)
            return s.EndsWith('k') ? s[..^1] + " kHz" : s + " Hz";
        return id is ParamId.Volume1 or ParamId.Volume2 && s[0] == 'D' ? $"Drive {s[1..]}" : Nice(s);
    }

    /// <summary>A control's value now. The shape knobs of a drone or line with another wave say how much of it there is.</summary>
    private string Reading(ParamId id)
    {
        int part = id switch { ParamId.XWave1 => 0, ParamId.XWave2 => 1, ParamId.LineWave1 => 2, ParamId.LineWave2 => 3, ParamId.LineWave3 => 4, _ => -1 };
        return part >= 0 && app.WaveOf(part) > 0 ? $"{app.Get(id) * 100:0}%" : Value(id, app.Get(id));
    }

    // ---- Controls -------------------------------------------------------------------------------------------

    /// <summary>How far a finger's last step turns a knob: up or right raises it, and slow movement is finer.</summary>
    private static float Travel(Finger f) { float d = f.Step.X * 0.6f - f.Step.Y; return d / 240f * (MathF.Abs(d) < 1.2f ? 0.35f : 1f); }

    /// <summary>Changes a control as a finger drags.</summary>
    private void Drag(ParamId id, Finger f)
    {
        var info = Params.Get(id);
        if (info.Options is null) { app.Set(id, app.Get(id) + Travel(f)); return; }
        float left = (f.Memory as float? ?? 0f) + f.Step.X * 0.6f - f.Step.Y;
        float each = info.Steps > 40 ? 4 : 14;
        int whole = (int)(left / each);
        f.Memory = left - whole * each;
        if (whole != 0) app.Set(id, app.Get(id) + whole);
    }

    /// <summary>A big reading above the finger, which would otherwise hide it.</summary>
    private void Bubble(string id, string s, SKRect r, SKColor c)
    {
        if (touch.HeldBy(id) is not { Dragging: true }) return;
        Overlay += () =>
        {
            float w = Theme.Font(24, true).MeasureText(s) + 32, x = Math.Clamp(r.MidX - w / 2, 8, Math.Max(8, Canvas.LocalClipBounds.Right - w - 8));
            var b = new SKRect(x, r.Top - 56, x + w, r.Top - 10);
            if (b.Top < 4) b.Offset(0, 4 - b.Top);
            Box(b, c, 14);
            Text(s, b, 24, Theme.Ink, true);
        };
    }

    /// <summary>The largest a knob gets, however much room there is.</summary>
    internal float Largest = 44;

    public void Knob(SKRect r, ParamId id, string label, SKColor c)
    {
        var info = Params.Get(id);
        // Where EVOLVE has moved it to
        float? moved = app.Get(ParamId.Evolve) > 0 && info.Options is null ? app.Engine.Effective[(int)id] : null;
        Dial(r, id.ToString(), label, c, app.Get(id) / info.Max, info.Kind == ParamKind.Bipolar ? 0.5f : 0f, Reading(id), moved, null, () => app.Reset(id), () => Details?.Invoke(id, label), () => Typing?.Invoke(id, label), f => Drag(id, f));
    }

    /// <summary>A knob for anything. <paramref name="v"/> and <paramref name="zero"/>, where its arc starts, go from 0 to 1.</summary>
    internal void Dial(SKRect r, string id, string label, SKColor c, float v, float zero, string reading, float? moved, Action<float>? turn, Action reset, Action details, Action type, Action<Finger>? drag = null)
    {
        var all = r;
        // The knob and its words stay together in the middle of whatever room there is.
        float radius = Math.Clamp(Math.Min(r.Width, r.Height - 36) / 2 - 5, 10, Largest), spare = r.Height - 36 - 2 * radius - 12;
        if (spare > 0) r = r.Inset(0, spare / 2);
        Text(label, r.CutBottom(16), 12, Theme.Muted);
        Text(reading, r.CutBottom(18), 13, Theme.Text, true);
        var centre = new SKPoint(r.MidX, r.MidY + radius * 0.1f);
        var ring = new SKRect(centre.X - radius, centre.Y - radius, centre.X + radius, centre.Y + radius);
        bool held = touch.IsHeld(id);
        Canvas.DrawCircle(centre, radius - 7, Fill(held ? Theme.Line : Theme.Raised));
        void Arc(float from, float to, SKColor colour) { using var p = new SKPath(); p.AddArc(ring, 135 + 270 * from, 270 * (to - from)); Canvas.DrawPath(p, Stroke(colour, 5)); }
        Arc(0, 1, Theme.Line);
        if (MathF.Abs(v - zero) > 0.004f) Arc(Math.Min(v, zero), Math.Max(v, zero), c);
        SKPoint On(float at, float distance)
        {
            float a = (135 + 270 * at) * MathF.PI / 180;
            return new(centre.X + distance * MathF.Cos(a), centre.Y + distance * MathF.Sin(a));
        }
        Canvas.DrawLine(On(v, radius * 0.35f), On(v, radius - 9), Stroke(Theme.Text, 3));
        if (moved is { } now && MathF.Abs(now - v) > 0.005f) Canvas.DrawCircle(On(now, radius), 4, Fill(Theme.Text));
        touch.Add(new(id, all) { Slop = 5, Move = drag ?? (f => turn!(Travel(f))), DoubleTap = reset, SingleTap = type, Long = details, Turn = turn });
        Bubble(id, reading, ring, c);
    }

    /// <summary>An upright fader with a level meter in its track. The line marks where the control starts out.</summary>
    public void Fader(SKRect r, ParamId id, string label, SKColor c, float meter)
    {
        var info = Params.Get(id);
        const float half = 13;
        float room = r.Height - 2 * half;
        float Y(float v) => r.Bottom - half - room * v;
        var track = new SKRect(r.MidX - 5, r.Top + half, r.MidX + 5, r.Bottom - half);
        Box(track, Theme.Line, 5);
        float top = Math.Clamp(MathF.Sqrt(meter) * 0.9f, 0, 1); // quiet sounds should show too
        if (top > 0.02f) Box(new(track.Left, Y(top), track.Right, track.Bottom), meter > 0.9f ? Theme.Danger : c.WithAlpha(170), 5);
        float zero = Y(info.Default), y = Y(app.Get(id));
        Canvas.DrawLine(r.MidX - 15, zero, r.MidX + 15, zero, Stroke(Theme.Muted, 1.5f));
        float w = Math.Min(r.Width - 8, 44) / 2;
        Box(new(r.MidX - w, y - half + 2, r.MidX + w, y + half - 2), touch.IsHeld(id.ToString()) ? Theme.Text : c, 7);
        Box(new(r.MidX - w + 6, y - 1, r.MidX + w - 6, y + 1), Theme.Ink, 1);
        // Follows the finger from where the fader is, so touching it never makes the level jump.
        touch.Add(new(id.ToString(), r) { Slop = 5, Move = f => app.Set(id, app.Get(id) - f.Step.Y / Math.Max(room, 60)), DoubleTap = () => app.Reset(id), SingleTap = () => Typing?.Invoke(id, label), Long = () => Details?.Invoke(id, label) });
    }

    /// <summary>A row or grid of knobs.</summary>
    public void Knobs(SKRect r, int columns, SKColor c, params (ParamId Id, string Label)[] items)
    {
        int rows = (items.Length + columns - 1) / columns;
        for (int i = 0; i < items.Length; i++) Knob(r.Cell(i % columns, columns, i / columns, rows, 4), items[i].Id, items[i].Label, c);
    }

    /// <summary>All options side by side, with an optional label above.</summary>
    public void Choice(SKRect r, ParamId id, string? label, SKColor c, string[]? names = null, int rows = 1)
    {
        if (label is not null) Text(label, r.CutTop(17).Inset(2, 0), 12, Theme.Muted, align: -1);
        var options = names ?? Params.Get(id).Options!.Select(Nice).ToArray();
        int chosen = (int)app.Get(id), columns = (options.Length + rows - 1) / rows;
        Box(r, Theme.Raised);
        for (int i = 0; i < options.Length; i++)
        {
            var cell = r.Cell(i % columns, columns, i / columns, rows, 0);
            int pick = i;
            if (i == chosen) Box(cell.Inset(2), c, 8);
            Text(options[i], cell.Inset(3, 0), 13, i == chosen ? Theme.Ink : Theme.Text, i == chosen);
            touch.Add(new($"{id}:{i}", cell) { Tap = _ => app.Set(id, pick), Long = () => Details?.Invoke(id, label ?? Nice(Params.Get(id).Name)) });
        }
    }

    /// <summary>An on/off switch. The table's first option is off, except for lines and drums.</summary>
    public void Switch(SKRect r, ParamId id, string label, SKColor c) => Button(r, id.ToString(), label, () => app.Cycle(id), app.Get(id) > 0 ? c : null);

    /// <summary>A value with minus and plus; dragging it moves faster.</summary>
    public void Stepper(SKRect r, ParamId id, string label, SKColor c, string unit = "")
    {
        Text(label, r.CutTop(17).Inset(2, 0), 12, Theme.Muted, align: -1);
        Box(r, Theme.Raised);
        Text(Value(id, app.Get(id)) + unit, r.Inset(36, 0), 16, Theme.Text, true);
        touch.Add(new(id.ToString(), r) { Slop = 5, Move = f => Drag(id, f), DoubleTap = () => app.Reset(id), SingleTap = () => Typing?.Invoke(id, label), Long = () => Details?.Invoke(id, label) });
        var (minus, plus) = (r.CutLeft(40), r.CutRight(40));
        Text("−", minus, 22, c, true);
        Text("+", plus, 22, c, true);
        touch.Add(new(id + "-", minus) { Tap = _ => app.Set(id, app.Get(id) - 1) });
        touch.Add(new(id + "+", plus) { Tap = _ => app.Set(id, app.Get(id) + 1) });
        Bubble(id.ToString(), Reading(id), r, c);
    }

    public void Button(SKRect r, string id, string text, Action tap, SKColor? on = null, float size = 13)
    {
        bool held = touch.IsHeld(id);
        Box(r, held ? Theme.Line : on ?? Theme.Raised);
        Text(text, r.Inset(5, 0), size, on is null || held ? Theme.Text : Theme.Ink, true);
        touch.Add(new(id, r) { Tap = _ => tap() });
    }

    /// <summary>A button with a drawn sign instead of a word.</summary>
    public void IconButton(SKRect r, string id, Icon icon, Action tap, SKColor? on = null)
    {
        bool held = touch.IsHeld(id);
        Box(r, held ? Theme.Line : on ?? Theme.Raised, 12);
        Draw(icon, new(r.MidX, r.MidY), 9, on is null || held ? Theme.Text : Theme.Ink);
        touch.Add(new(id, r) { Tap = _ => tap() });
    }

    /// <summary>Tabs across the top of a page.</summary>
    public void Tabs(SKRect r, string[] names, int chosen, SKColor c, Action<int> choose)
    {
        for (int i = 0; i < names.Length; i++)
        {
            var cell = r.Cell(i, names.Length, gap: 4);
            int pick = i;
            Text(names[i], cell.Inset(2, 0), 14, i == chosen ? c : Theme.Muted, true);
            if (i == chosen) Box(new(cell.MidX - 16, cell.Bottom - 5, cell.MidX + 16, cell.Bottom - 2), c, 1.5f);
            touch.Add(new($"tab:{names[i]}", cell) { Tap = _ => choose(pick) });
        }
    }

    // ---- Icons ----------------------------------------------------------------------------------------------

    public void Draw(Icon icon, SKPoint p, float s, SKColor c)
    {
        void Bar(float x1, float y1, float x2, float y2) => Canvas.DrawRoundRect(new(p.X + x1 * s, p.Y + y1 * s, p.X + x2 * s, p.Y + y2 * s), 1.5f, 1.5f, Fill(c));
        void Path(bool fill, params float[] xy)
        {
            using var path = new SKPath();
            path.MoveTo(p.X + xy[0] * s, p.Y + xy[1] * s);
            for (int i = 2; i < xy.Length; i += 2) path.LineTo(p.X + xy[i] * s, p.Y + xy[i + 1] * s);
            if (fill) path.Close();
            Canvas.DrawPath(path, fill ? Fill(c) : Stroke(c, 2.2f));
        }
        switch (icon)
        {
            case Icon.Roll: Bar(-1, -0.95f, -0.1f, -0.5f); Bar(0.1f, -0.25f, 1, 0.2f); Bar(-0.6f, 0.45f, 0.5f, 0.9f); break;
            case Icon.Play: Path(true, -0.7f, -1, 1, 0, -0.7f, 1); break;
            case Icon.Stop: Bar(-0.8f, -0.8f, 0.8f, 0.8f); break;
            case Icon.More: for (int i = -1; i <= 1; i++) Canvas.DrawCircle(p.X, p.Y + i * s * 0.75f, 2, Fill(c)); break;
            case Icon.Close: Path(false, -0.7f, -0.7f, 0.7f, 0.7f); Path(false, 0.7f, -0.7f, -0.7f, 0.7f); break;
            case Icon.Down: Path(false, -0.6f, -0.3f, 0, 0.3f, 0.6f, -0.3f); break;
            case Icon.Undo:
                using (var arc = new SKPath())
                {
                    arc.AddArc(new(p.X - s * 0.7f, p.Y - s * 0.55f, p.X + s * 0.9f, p.Y + s * 0.85f), -120, 230);
                    Canvas.DrawPath(arc, Stroke(c, 2.2f));
                }
                Path(true, -1, -0.45f, -0.2f, -1, -0.15f, 0);
                break;
            case Icon.Sound or Icon.Mute:
                Path(true, -1, -0.35f, -0.55f, -0.35f, 0, -0.85f, 0, 0.85f, -0.55f, 0.35f, -1, 0.35f);
                if (icon == Icon.Mute) { Path(false, 0.35f, -0.35f, 1, 0.35f); Path(false, 1, -0.35f, 0.35f, 0.35f); }
                else using (var wave = new SKPath()) { wave.AddArc(new(p.X - s * 0.4f, p.Y - s * 0.7f, p.X + s * 0.8f, p.Y + s * 0.7f), -50, 100); Canvas.DrawPath(wave, Stroke(c, 2.2f)); }
                break;
            case Icon.Drones:
                using (var w = new SKPath())
                {
                    w.MoveTo(p.X - s, p.Y);
                    w.CubicTo(p.X - s * 0.5f, p.Y - s * 1.7f, p.X - s * 0.4f, p.Y - s * 1.2f, p.X, p.Y);
                    w.CubicTo(p.X + s * 0.4f, p.Y + s * 1.2f, p.X + s * 0.5f, p.Y + s * 1.7f, p.X + s, p.Y);
                    Canvas.DrawPath(w, Stroke(c, 2.4f));
                }
                break;
            case Icon.Motion: Path(false, -1, 0.6f, -0.5f, -0.7f, 0, 0.6f, 0.5f, -0.7f, 1, 0.6f); break;
            case Icon.Beat: Bar(-0.95f, -0.95f, -0.12f, -0.12f); Bar(0.12f, -0.95f, 0.95f, -0.12f); Bar(-0.95f, 0.12f, -0.12f, 0.95f); Bar(0.12f, 0.12f, 0.95f, 0.95f); break;
            case Icon.Lines: Bar(-1, 0.35f, -0.35f, 0.75f); Bar(-0.3f, -0.2f, 0.3f, 0.2f); Bar(0.35f, -0.75f, 1, -0.35f); break;
            case Icon.Song: Bar(-1, -0.85f, 0.3f, -0.4f); Bar(-0.4f, -0.2f, 1, 0.25f); Bar(-1, 0.45f, 0, 0.9f); break;
            case Icon.Mix:
                for (int i = -1; i <= 1; i++)
                {
                    float x = i * 0.75f, y = i == 0 ? 0.4f : i * 0.4f - 0.05f;
                    Bar(x - 0.08f, -1, x + 0.08f, 1);
                    Bar(x - 0.32f, y - 0.2f, x + 0.32f, y + 0.2f);
                }
                break;
            case Icon.Keys: Bar(-1, -0.8f, -0.4f, 0.8f); Bar(-0.3f, -0.8f, 0.3f, 0.8f); Bar(0.4f, -0.8f, 1, 0.8f); break;
        }
    }
}

public enum Icon { Play, Stop, More, Close, Down, Undo, Sound, Mute, Drones, Motion, Beat, Lines, Song, Keys, Mix, Roll }
