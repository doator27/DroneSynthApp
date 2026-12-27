using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Colours and type. Every section has its own accent so you can tell where you are.</summary>
public static class Theme
{
    public static readonly SKColor Back = new(0x0D, 0x10, 0x16), Card = new(0x17, 0x1B, 0x24), Raised = new(0x25, 0x2B, 0x38),
        Line = new(0x33, 0x3B, 0x4B), Text = new(0xEE, 0xF1, 0xF6), Muted = new(0x9A, 0xA5, 0xB8), Ink = new(0x0B, 0x0E, 0x13),
        Drone1 = new(0x45, 0xD6, 0xC0), Drone2 = new(0xA9, 0x8F, 0xFF), Motion = new(0xF7, 0xC9, 0x48), Beat = new(0xFF, 0x8A, 0x5B),
        Song = new(0x5B, 0xB8, 0xFF), Play = new(0xFF, 0x7A, 0xB6), Danger = new(0xFF, 0x5D, 0x5D), Go = new(0x55, 0xD9, 0x7A);
    public static readonly SKColor[] Lines = [new(0x5B, 0xB8, 0xFF), new(0xFF, 0x7A, 0xB6), new(0xB6, 0xE0, 0x5A)];
    /// <summary>One colour per mixer group.</summary>
    public static readonly SKColor[] Groups = [Drone1, Beat, Motion, Lines[0], Play, Drone2];

    /// <summary>Set before the first draw to use fonts other than the phone's own.</summary>
    public static SKTypeface? Regular { get; set; }
    public static SKTypeface? Bold { get; set; }

    private static readonly Dictionary<(float, bool), SKFont> Fonts = [];
    public static SKFont Font(float size, bool bold)
    {
        if (Fonts.TryGetValue((size, bold), out var f)) return f;
        var face = bold ? Bold ??= SKTypeface.FromFamilyName(null, SKFontStyle.Bold) : Regular ??= SKTypeface.FromFamilyName(null, SKFontStyle.Normal);
        return Fonts[(size, bold)] = new SKFont(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
    }

    public static SKColor Mix(SKColor a, SKColor b, float t) => new(
        (byte)(a.Red + (b.Red - a.Red) * t), (byte)(a.Green + (b.Green - a.Green) * t), (byte)(a.Blue + (b.Blue - a.Blue) * t));
}

/// <summary>Cutting rectangles into pieces.</summary>
public static class Layout
{
    public static SKRect Inset(this SKRect r, float x, float y) => new(r.Left + x, r.Top + y, r.Right - x, r.Bottom - y);
    public static SKRect Inset(this SKRect r, float all) => r.Inset(all, all);
    public static SKRect CutTop(ref this SKRect r, float h) { var a = new SKRect(r.Left, r.Top, r.Right, r.Top + h); r.Top += h; return a; }
    public static SKRect CutBottom(ref this SKRect r, float h) { var a = new SKRect(r.Left, r.Bottom - h, r.Right, r.Bottom); r.Bottom -= h; return a; }
    public static SKRect CutLeft(ref this SKRect r, float w) { var a = new SKRect(r.Left, r.Top, r.Left + w, r.Bottom); r.Left += w; return a; }
    public static SKRect CutRight(ref this SKRect r, float w) { var a = new SKRect(r.Right - w, r.Top, r.Right, r.Bottom); r.Right -= w; return a; }

    /// <summary>Cell of an even grid.</summary>
    public static SKRect Cell(this SKRect r, int column, int columns, int row = 0, int rows = 1, float gap = 6)
    {
        float w = (r.Width - gap * (columns - 1)) / columns, h = (r.Height - gap * (rows - 1)) / rows;
        float x = r.Left + column * (w + gap), y = r.Top + row * (h + gap);
        return new(x, y, x + w, y + h);
    }

    /// <summary>Shares a rectangle out by weight, side by side or stacked.</summary>
    public static SKRect[] Share(this SKRect r, bool across, float gap, params float[] weights)
    {
        float room = (across ? r.Width : r.Height) - gap * (weights.Length - 1), total = weights.Sum(), at = across ? r.Left : r.Top;
        var parts = new SKRect[weights.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            float size = room * weights[i] / total;
            parts[i] = across ? new(at, r.Top, at + size, r.Bottom) : new(r.Left, at, r.Right, at + size);
            at += size + gap;
        }
        return parts;
    }
}
