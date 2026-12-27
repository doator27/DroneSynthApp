using DroneSynth.Core;
using SadRogue.Primitives;

namespace DroneSynth.UI;

/// <summary>What a widget needs to draw itself this frame.</summary>
public readonly record struct DrawContext(Canvas Canvas, Controller App, bool Selected, Color Accent)
{
    public Color LabelFg => Selected ? Dos.Black : Dos.Gray;
    public Color LabelBg => Selected ? Dos.Yellow : Dos.Blue;
}

/// <summary>Something on the panel that can be selected and used.</summary>
public abstract class Widget(int x, int y, int w, int h, int section)
{
    public Rectangle Area { get; } = new(x, y, w, h);
    /// <summary>Which screen page shows this widget on phones; always 0 on the full layout.</summary>
    public int Page { get; set; }
    /// <summary>Panel section, for Tab and the number keys.</summary>
    public int Section { get; } = section;
    public abstract void Draw(DrawContext c);
}

public abstract class ParamWidget(ParamId id, int x, int y, int w, int h, int section) : Widget(x, y, w, h, section)
{
    public ParamId Id { get; } = id;
    public ParamInfo Info { get; } = Params.Get(id);
    /// <summary>Selector option at a position, or -1.</summary>
    public virtual int OptionAt(Point p) => -1;
}

/// <summary>A knob drawn as a ring of lights around its value.</summary>
public sealed class Knob(ParamId id, int x, int y, int section, string label, bool large = false)
    : ParamWidget(id, x, y, large ? 13 : 7, large ? 6 : 4, section)
{
    private static readonly Point[] SmallRing =
        [new(1, 2), new(0, 1), new(1, 0), new(2, 0), new(3, 0), new(4, 0), new(5, 0), new(6, 1), new(5, 2)];
    private static readonly Point[] LargeRing =
        [new(1, 4), new(0, 3), new(0, 2), new(0, 1), .. Enumerable.Range(1, 11).Select(i => new Point(i, 0)), new(12, 1), new(12, 2), new(12, 3), new(11, 4)];

    public override void Draw(DrawContext c)
    {
        float v = c.App.Engine.Effective[(int)Id];
        var ring = large ? LargeRing : SmallRing;
        int last = ring.Length - 1, middle = last / 2;
        int at = (int)MathF.Round(v / Info.Max * last);
        for (int i = 0; i <= last; i++)
        {
            bool lit = Info.Kind switch
            {
                ParamKind.Bipolar => i >= Math.Min(at, middle) && i <= Math.Max(at, middle),
                ParamKind.Selector => i == at,
                _ => i <= at,
            };
            var color = i == at ? Dos.White : lit ? c.Accent : Dos.Cyan;
            c.Canvas.Put(Area.X + ring[i].X, Area.Y + ring[i].Y, lit ? '■' : '·', color, Dos.Blue);
        }
        // With PITCH LINK on, show what oscillator II really plays: PITCH I plus this knob's offset.
        bool linked = Id == ParamId.Pitch2 && c.App.Get(ParamId.PitchLink) >= 0.5f;
        string text = Info.Format(linked ? c.App.Engine.Effective[(int)ParamId.Pitch1] + v - 0.5f : v);
        if (large)
        {
            c.Canvas.Centre(Area.X + 1, Area.Y + 2, 11, text + " Hz", Dos.White, Dos.Blue);
            if (Id is ParamId.Pitch1 or ParamId.Pitch2) c.Canvas.Centre(Area.X + 1, Area.Y + 3, 11, linked ? LinkedOffset(v) : NoteNames.WithCents(Params.PitchHz(v)), Dos.Cyan, Dos.Blue);
        }
        else c.Canvas.Centre(Area.X + 1, Area.Y + 1, 5, text, Dos.White, Dos.Blue);
        bool playing = Id >= ParamId.Step1 && Id <= ParamId.Step8 && c.App.Engine.CurrentStep == Id - ParamId.Step1;
        var bg = playing && !c.Selected ? c.Accent : c.LabelBg;
        c.Canvas.Fill(Area.X, Area.MaxExtentY, Area.Width, 1, bg);
        c.Canvas.Centre(Area.X, Area.MaxExtentY, Area.Width, label, playing ? Dos.Black : c.LabelFg, bg);
    }

    /// <summary>The PITCH II knob as an offset, for when PITCH LINK is on.</summary>
    public static string LinkedOffset(float v)
    {
        float semis = (v - 0.5f) * 12f * MathF.Log2(Params.PitchMax / Params.PitchMin);
        return $"{(semis >= 0 ? "+" : "")}{semis:0.0} semi";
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

/// <summary>A slide switch: label and its options on one line.</summary>
public sealed class Switch(ParamId id, int x, int y, int section, string label, int labelWidth, int optionWidth)
    : ParamWidget(id, x, y, labelWidth + optionWidth * Params.Get(id).Steps, 1, section)
{
    public override int OptionAt(Point p) => p.X < Area.X + labelWidth ? -1 : (p.X - Area.X - labelWidth) / optionWidth;

    public override void Draw(DrawContext c)
    {
        c.Canvas.Fill(Area.X, Area.Y, labelWidth, 1, c.LabelBg);
        c.Canvas.Text(Area.X, Area.Y, label, c.LabelFg, c.LabelBg);
        int current = (int)c.App.Get(Id);
        for (int i = 0; i < Info.Steps; i++)
        {
            bool on = i == current;
            var bg = on ? c.Accent : Dos.Black;
            int ox = Area.X + labelWidth + i * optionWidth;
            c.Canvas.Fill(ox, Area.Y, optionWidth, 1, bg);
            c.Canvas.Centre(ox, Area.Y, optionWidth, Info.Options![i], on ? Dos.Black : Dos.Gray, bg);
        }
    }
}

/// <summary>All options of a selector shown as a list in columns.</summary>
public sealed class RadioList(ParamId id, int x, int y, int section, int rows, int columnWidth)
    : ParamWidget(id, x, y, columnWidth * ((Params.Get(id).Steps + rows - 1) / rows), rows, section)
{
    public override int OptionAt(Point p) => (p.X - Area.X) / columnWidth * Area.Height + p.Y - Area.Y;

    public override void Draw(DrawContext c)
    {
        int current = (int)c.App.Get(Id);
        for (int i = 0; i < Info.Steps; i++)
        {
            int ox = Area.X + i / Area.Height * columnWidth, oy = Area.Y + i % Area.Height;
            bool on = i == current;
            c.Canvas.Fill(ox, oy, columnWidth, 1, Dos.Blue);
            c.Canvas.Put(ox, oy, on ? '■' : '·', on ? c.Accent : Dos.BrightBlue, Dos.Blue);
            var bg = on && c.Selected ? Dos.Yellow : Dos.Blue;
            c.Canvas.Text(ox + 2, oy, Info.Options![i], on ? c.Selected ? Dos.Black : Dos.White : Dos.Gray, bg);
        }
    }
}

/// <summary>A patch point.</summary>
public sealed class JackWidget(Jack jack, int x, int y, int section, string label) : Widget(x, y, 6, 2, section)
{
    public Jack Jack { get; } = jack;
    public bool Pending { get; set; }
    public Point Hole => new(Area.X + 2, Area.Y);

    public override void Draw(DrawContext c)
    {
        int cable = c.App.Patch.Cables.FindIndex(k => k.From == Jack || k.To == Jack);
        var rim = Jacks.IsOutput(Jack) ? Dos.White : Dos.Gray;
        c.Canvas.Text(Area.X + 1, Area.Y, "( )", rim, Dos.Blue);
        var hole = Pending ? Dos.Yellow : cable >= 0 ? CableColor(c.App.Patch.Cables[cable]) : Dos.Black;
        c.Canvas.Put(Hole.X, Hole.Y, cable >= 0 || Pending ? '■' : '○', hole, Dos.Blue);
        c.Canvas.Fill(Area.X, Area.Y + 1, 6, 1, c.LabelBg);
        c.Canvas.Centre(Area.X, Area.Y + 1, 5, label, c.Selected ? Dos.Black : Jacks.IsOutput(Jack) ? Dos.White : Dos.Gray, c.LabelBg);
    }

    private static readonly Color[] Colors = [Dos.BrightRed, Dos.BrightGreen, Dos.Yellow, Dos.Pink, Dos.BrightCyan, Dos.White, Dos.Brown];
    /// <summary>Colour follows the input jack, so it stays the same as other cables come and go.</summary>
    public static Color CableColor(Cable c) => Colors[(int)c.To % Colors.Length];
}

public sealed class Button(int x, int y, int w, int h, int section, string key, string label, Action action, Func<bool>? active = null)
    : Widget(x, y, w, h, section)
{
    public string Key { get; } = key;
    public void Press() => action();
    public override void Draw(DrawContext c)
    {
        bool on = active?.Invoke() ?? false;
        var bg = c.Selected ? Dos.Yellow : on ? Dos.Red : Dos.Gray;
        var fg = on && !c.Selected ? Dos.White : Dos.Black;
        c.Canvas.Fill(Area.X, Area.Y, Area.Width, Area.Height, bg);
        if (Area.Height > 1) // touch button: centred, with a shaded bottom edge
        {
            c.Canvas.Centre(Area.X, Area.Y, Area.Width, label, fg, bg);
            for (int i = 0; i < Area.Width; i++) c.Canvas.Put(Area.X + i, Area.MaxExtentY, '▄', Dos.DarkGray, bg);
            return;
        }
        c.Canvas.Text(Area.X, Area.Y, Key.PadRight(4), on && !c.Selected ? Dos.Yellow : Dos.Red, bg);
        c.Canvas.Text(Area.X + 4, Area.Y, label, fg, bg);
    }
}

/// <summary>Two playable octaves, one or more columns per semitone.</summary>
public sealed class Piano(int x, int y, int section, Func<int> baseNote, int keyWidth = 1) : Widget(x, y, 24 * keyWidth, 3, section)
{
    public static bool IsBlack(int note) => (note % 12) is 1 or 3 or 6 or 8 or 10;
    public int NoteAt(Point p) => Math.Min(127, baseNote() + Math.Clamp((p.X - Area.X) / keyWidth, 0, 23));

    public override void Draw(DrawContext c)
    {
        int playing = c.App.Note;
        for (int i = 0; i < Area.Width; i++)
        {
            int note = baseNote() + i / keyWidth;
            bool black = IsBlack(note), edge = i % keyWidth == 0 && (keyWidth > 1 ? !black && !IsBlack(note + 11) : note % 12 is 0 or 5);
            for (int j = 0; j < 3; j++)
            {
                var bg = note == playing ? c.Accent : black && j < 2 ? Dos.Black : c.Selected ? Dos.Yellow : Dos.White;
                c.Canvas.Put(Area.X + i, Area.Y + j, edge ? '│' : ' ', black ? Dos.DarkGray : Dos.Gray, bg);
            }
        }
        if (keyWidth < 3) return;
        for (int i = 0; i < 24; i++)
            if ((baseNote() + i) % 12 == 0)
                c.Canvas.Text(Area.X + i * keyWidth + 1, Area.Y + 2, NoteNames.Of(baseNote() + i), Dos.Black, baseNote() + i == playing ? c.Accent : c.Selected ? Dos.Yellow : Dos.White);
    }
}
