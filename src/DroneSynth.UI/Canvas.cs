using System.Text;
using SadConsole;
using SadRogue.Primitives;

namespace DroneSynth.UI;

/// <summary>The 16 VGA text mode colours.</summary>
public static class Dos
{
    public static readonly Color Black = new(0, 0, 0), Blue = new(0, 0, 170), Green = new(0, 170, 0), Cyan = new(0, 170, 170),
        Red = new(170, 0, 0), Magenta = new(170, 0, 170), Brown = new(170, 85, 0), Gray = new(170, 170, 170),
        DarkGray = new(85, 85, 85), BrightBlue = new(85, 85, 255), BrightGreen = new(85, 255, 85), BrightCyan = new(85, 255, 255),
        BrightRed = new(255, 85, 85), Pink = new(255, 85, 255), Yellow = new(255, 255, 85), White = new(255, 255, 255);
}

/// <summary>Drawing helpers. Text is ordinary Unicode, converted to the font's code page 437 glyphs.</summary>
public sealed class Canvas(ICellSurface surface)
{
    private static readonly Dictionary<char, int> Glyphs = MakeGlyphs();
    public ICellSurface Surface { get; } = surface;

    private static Dictionary<char, int> MakeGlyphs()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var enc = Encoding.GetEncoding(437);
        var map = new Dictionary<char, int>();
        for (int i = 32; i < 256; i++) map[enc.GetString([(byte)i])[0]] = i;
        // Pictures that code page 437 stores in the control character range
        const string low = "☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼";
        for (int i = 0; i < low.Length; i++) map[low[i]] = i + 1;
        return map;
    }

    public static int Glyph(char c) => Glyphs.TryGetValue(c, out int g) ? g : '?';

    public void Put(int x, int y, char c, Color fg, Color? bg = null)
    {
        if (x < 0 || y < 0 || x >= Surface.Width || y >= Surface.Height) return;
        var cell = Surface[x, y];
        cell.Glyph = Glyph(c);
        cell.Foreground = fg;
        if (bg is { } b) cell.Background = b;
        cell.IsDirty = true;
    }

    /// <summary>Draws only where there is nothing to read: blanks, unlit dots and frame lines.</summary>
    public void PutBehind(int x, int y, char c, Color fg)
    {
        if (x < 0 || y < 0 || x >= Surface.Width || y >= Surface.Height) return;
        int g = Surface[x, y].Glyph;
        if (Surface[x, y].Background == Dos.Blue && (g == ' ' || g == Glyph('·') || g == Glyph('─') || g == Glyph('║') || g == Glyph('•')))
            Put(x, y, c, fg);
    }

    public void Text(int x, int y, string s, Color fg, Color? bg = null)
    {
        foreach (char c in s) Put(x++, y, c, fg, bg);
    }

    /// <summary>Text centred in a field, cut to fit.</summary>
    public void Centre(int x, int y, int width, string s, Color fg, Color? bg = null)
    {
        if (s.Length > width) s = s[..width];
        Text(x + (width - s.Length) / 2, y, s, fg, bg);
    }

    public void Fill(int x, int y, int w, int h, Color bg)
    {
        for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Put(i, j, ' ', Dos.Gray, bg);
    }

    public void Box(int x, int y, int w, int h, string title, Color line, Color bg, Color titleColor)
    {
        for (int i = x + 1; i < x + w - 1; i++) { Put(i, y, '═', line, bg); Put(i, y + h - 1, '═', line, bg); }
        for (int j = y + 1; j < y + h - 1; j++) { Put(x, j, '║', line, bg); Put(x + w - 1, j, '║', line, bg); }
        Put(x, y, '╔', line, bg); Put(x + w - 1, y, '╗', line, bg);
        Put(x, y + h - 1, '╚', line, bg); Put(x + w - 1, y + h - 1, '╝', line, bg);
        if (title.Length > 0) Centre(x + 1, y, w - 2, $" {title} ", titleColor, bg);
    }

    /// <summary>Divider across a box with a heading.</summary>
    public void Rule(int x, int y, int w, string title, Color line, Color bg, Color titleColor)
    {
        Put(x, y, '╟', line, bg); Put(x + w - 1, y, '╢', line, bg);
        for (int i = x + 1; i < x + w - 1; i++) Put(i, y, '─', line, bg);
        Centre(x + 1, y, w - 2, $" {title} ", titleColor, bg);
    }
}
