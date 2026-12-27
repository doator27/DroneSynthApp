using DroneSynth.Core;
using SadRogue.Primitives;

namespace DroneSynth.UI;

/// <summary>A knob squeezed into one line: a name and a bar that is dragged sideways.</summary>
public sealed class Slider(ParamId id, int x, int y, int h, int section, string label) : ParamWidget(id, x, y, 15, h, section)
{
    private const int LabelW = 4, Bars = Slider.Width - LabelW;
    public const int Width = 15;

    /// <summary>The value under a panel pixel.</summary>
    public float ValueAt(int pixelX, int cellWidth) => Math.Clamp((pixelX - (Area.X + LabelW) * cellWidth) / (float)(Bars * cellWidth), 0f, 1f);

    public override void Draw(DrawContext c)
    {
        c.Canvas.Fill(Area.X, Area.Y, LabelW - 1, 1, c.LabelBg);
        c.Canvas.Text(Area.X, Area.Y, label, c.LabelFg, c.LabelBg);
        int lit = (int)MathF.Round(c.App.Get(Id) * Bars);
        for (int i = 0; i < Bars; i++)
            c.Canvas.Put(Area.X + LabelW + i, Area.Y, i < lit ? '■' : '·', i < lit ? c.Accent : Dos.BrightBlue, Dos.Blue);
    }
}

/// <summary>A drum's name: lights up on each hit; use it to silence the drum.</summary>
public sealed class DrumLabel(int drum, int x, int y, int h, int section) : ParamWidget(ParamId.DrumOn1 + drum, x, y, 7, h, section)
{
    public override void Draw(DrawContext c)
    {
        bool off = c.App.Get(Id) >= 0.5f;
        int step = c.App.Engine.Groove.Step;
        bool hit = !off && step >= 0 && c.App.Patch.Groove[c.App.Engine.Groove.PlayingPattern].Drums[drum, step] != Hit.Off;
        var bg = c.Selected ? Dos.Yellow : hit ? c.Accent : off ? Dos.Black : Dos.Gray;
        c.Canvas.Fill(Area.X, Area.Y, Area.Width, 1, bg);
        c.Canvas.Text(Area.X, Area.Y, Groove.DrumNames[drum], off && !c.Selected ? Dos.DarkGray : Dos.Black, bg);
        if (Area.Height > 1) for (int i = 0; i < Area.Width; i++) c.Canvas.Put(Area.X + i, Area.Y + 1, '▀', bg, Dos.Blue);
    }
}

/// <summary>A place in the pattern being edited.</summary>
public abstract class StepWidget(int step, int x, int y, int w, int h, int section) : Widget(x, y, w, h, section)
{
    public int Step { get; } = step;
    protected static Pattern Shown(DrawContext c) => c.App.EditPattern;
    protected bool Playing(DrawContext c) => c.App.Engine.Groove.Step == Step && c.App.Engine.Groove.PlayingPattern == (int)c.App.Get(ParamId.Pattern);
    /// <summary>False for steps past the LENGTH setting.</summary>
    protected bool Used(DrawContext c) => Step <= (int)c.App.Get(ParamId.GrooveLength);
}

/// <summary>One drum step.</summary>
public sealed class DrumCell(int drum, int step, int x, int y, int h, int section) : StepWidget(step, x, y, 3, h, section)
{
    public int Drum { get; } = drum;

    public override void Draw(DrawContext c)
    {
        var hit = Shown(c).Drums[Drum, Step];
        bool used = Used(c);
        var bg = c.Selected ? Dos.Yellow : Playing(c) ? Dos.Gray : Step / 4 % 2 == 0 ? Dos.Black : Dos.DarkGray;
        var (glyph, color) = hit switch
        {
            Hit.On => ('■', c.Accent), Hit.Accent => ('█', Dos.White), Hit.Maybe => ('?', Dos.BrightCyan),
            _ => ('·', bg == Dos.DarkGray ? Dos.Gray : Dos.DarkGray),
        };
        if (!used) color = Dos.Blue;
        else if (c.Selected || (Playing(c) && hit == Hit.Off)) color = Dos.Black;
        c.Canvas.Fill(Area.X, Area.Y, Area.Width, 1, bg);
        bool lit = hit is Hit.On or Hit.Accent;
        for (int i = 0; i < Area.Width; i++)
        {
            if (lit || i == 1) c.Canvas.Put(Area.X + i, Area.Y, Area.Height > 1 && lit ? '█' : glyph, color, bg);
            // Tall touch rows end half way down, which keeps the rows apart.
            if (Area.Height > 1) c.Canvas.Put(Area.X + i, Area.Y + 1, '▀', lit ? color : bg, Dos.Blue);
        }
    }
}

/// <summary>One step of a synth line: the note above, accent and slide below.</summary>
public sealed class NoteCell(int line, int step, int x, int y, int section) : StepWidget(step, x, y, 6, 2, section)
{
    public int Line { get; } = line;

    public override void Draw(DrawContext c)
    {
        var n = Shown(c).Notes[Line, Step];
        bool used = Used(c);
        var bg = c.Selected ? Dos.Yellow : Playing(c) ? n.IsRest ? Dos.Gray : c.Accent : Step / 4 % 2 == 0 ? Dos.Black : Dos.DarkGray;
        bool dark = c.Selected || Playing(c);
        c.Canvas.Fill(Area.X, Area.Y, Area.Width, 2, bg);
        // Show the note that will be heard: scale lock may move it.
        string name = n.IsRest ? "·" : NoteNames.Of(Scales.SnapMidi(n.Note, (int)c.App.Get(ParamId.Scale), (int)c.App.Get(ParamId.ScaleRoot)));
        c.Canvas.Centre(Area.X, Area.Y, Area.Width, name, !used ? Dos.Blue : dark ? Dos.Black : n.IsRest ? Dos.Gray : n.Accent ? Dos.White : c.Accent, bg);
        if (n.IsRest) return;
        c.Canvas.Text(Area.X, Area.Y + 1, n.Accent ? "ACC" : " · ", dark ? Dos.Black : n.Accent ? Dos.White : Dos.Gray, bg);
        c.Canvas.Text(Area.X + 3, Area.Y + 1, n.Slide ? "SLD" : " · ", dark ? Dos.Black : n.Slide ? Dos.BrightCyan : Dos.Gray, bg);
    }
}
