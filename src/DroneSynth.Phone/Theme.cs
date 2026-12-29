using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>
/// A set of colours. Text and Muted are read on Card and Raised, Ink on the accents. The background runs from Back at the top to Floor at the
/// bottom, and Round makes every corner sharper or softer.
/// </summary>
public sealed record Look(string Name, string About, SKColor Back, SKColor Floor, SKColor Card, SKColor Raised, SKColor Line, SKColor Text, SKColor Muted, SKColor Ink,
    SKColor Drone1, SKColor Drone2, SKColor Motion, SKColor Beat, SKColor Blue, SKColor Pink, SKColor Lime, SKColor Danger, SKColor Go, float Round = 1, bool Light = false)
{
    public SKColor[] Lines { get; } = [Blue, Pink, Lime];
    public SKColor[] Groups { get; } = [Drone1, Beat, Motion, Blue, Pink, Drone2];

    private static Look Of(string name, string about, string colours, float round = 1, bool light = false)
    {
        var c = colours.Split(' ').Select(SKColor.Parse).ToArray();
        return new(name, about, c[0], c[1], c[2], c[3], c[4], c[5], c[6], c[7], c[8], c[9], c[10], c[11], c[12], c[13], c[14], c[15], c[16], round, light);
    }

    /// <summary>The first is the one the app starts with.</summary>
    public static readonly Look[] All =
    [
        //                                 back   floor  card   raised line   text   muted  ink    drone1 drone2 motion beat   blue   pink   lime   danger go
        Of("Midnight", "The original",    "0D1016 0D1016 171B24 252B38 333B4B EEF1F6 9AA5B8 0B0E13 45D6C0 A98FFF F7C948 FF8A5B 5BB8FF FF7AB6 B6E05A FF5D5D 55D97A"),
        Of("Black", "Saves power on OLED", "000000 000000 0C0C0F 1D1D22 303037 F5F5F7 A3A3AD 000000 2DE2C5 B49CFF FFD23F FF8552 4FC3FF FF6FB5 C0F04A FF6060 4BE37A"),
        Of("Synthwave", "Neon at dusk",   "160824 4A1048 220E3A 371A5A 553080 FBEFFF C2A8DC 14061F 00EAFF C99BFF FFE45E FF9148 6CBCFF FF6AC8 A4FF72 FF6B7C 3DF5A0"),
        Of("Terminal", "Green on glass",  "010702 031206 07150B 102918 1D4629 C8FFD4 74C48A 011406 4CFF7A 9CFFC0 D6FF4C FFC247 5CFFD0 B4FF5C 86E8A2 FF7362 4CFF7A", 0.2f),
        Of("Ember", "Warm coals",         "120605 3A1008 21100C 381F18 58352B FFEFE6 D2A898 1A0805 FF9F55 FF8F98 FFD060 FF7D50 FFBC6E FFA0AE E8C98A FF6B62 A5D672"),
        Of("Ocean", "Deep water",         "03131E 064058 09222F 113850 1F526F E6F7FF 92BDD2 03131C 3FE0D0 9DB2FF FFD97A FFA382 5CC8FF FFA2CC A9EA8E FF7C7C 62E4A4", 1.3f),
        Of("Forest", "Moss and bark",     "08110A 1B3420 142119 22362A 355241 EEF5EA A0BBA6 0A120C 82DB92 C6B0EC EBCB60 ECA268 82CAE0 EE9FB8 C2E070 F47E70 82DB92"),
        Of("Arctic", "Cool grey",         "232831 2E3644 2E3440 3B4252 536078 F0F3F8 B6C0D2 191D25 8CD0D8 C4ADE4 EFD08E EAA688 98C6F0 EAAED0 B2D098 F0929A A8D48E", 0.7f),
        Of("Contrast", "Easiest to read", "000000 000000 000000 222222 8C8C8C FFFFFF DADADA 000000 00FFE0 CDB8FF FFE600 FFAA5A 6ED0FF FF92D4 C6FF3D FF8080 4DFF88", 0.6f),
        Of("Daylight", "For bright rooms", "E9EDF3 DDE4EE FFFFFF E4E9F1 BFC9D8 141922 525D70 FFFFFF 00706A 6440CC 7F5800 B53A0A 0F5BB0 B4145A 436800 BE2222 17733A", 1, true),
        Of("Paper", "Ink on cream",       "EADFC8 DFD0B2 FBF6EA EADFC8 C8B894 2A2012 64543A FFFCF4 1A685C 65449A 7E5200 9E3C14 24578F 9E2F58 4C5E12 A8211A 27652E", 0.4f, true),
        Of("Candy", "Soft and sweet",     "FFDCEC DCD8FF FFF8FC F9DFED E2B2CD 3A1230 784466 FFFFFF 006A72 7438C8 825000 B4380C 1B59BA BE1467 476600 B81F36 15703C", 1.6f, true),
    ];
    /// <summary>What the visualizer is drawn with on a light theme, where it is a dark screen.</summary>
    internal static readonly Look Screen = All[0];
}

/// <summary>Colours and type. Every section has its own accent so you can tell where you are.</summary>
public static class Theme
{
    public static Look Now { get; internal set; } = Look.All[0];
    /// <summary>Changes the colours of the whole app. A name that isn't known gives the first theme.</summary>
    public static void Use(string? name) => Now = Array.Find(Look.All, l => l.Name == name) ?? Look.All[0];

    public static SKColor Back => Now.Back;
    public static SKColor Card => Now.Card;
    public static SKColor Raised => Now.Raised;
    public static SKColor Line => Now.Line;
    public static SKColor Text => Now.Text;
    public static SKColor Muted => Now.Muted;
    public static SKColor Ink => Now.Ink;
    public static SKColor Drone1 => Now.Drone1;
    public static SKColor Drone2 => Now.Drone2;
    public static SKColor Motion => Now.Motion;
    public static SKColor Beat => Now.Beat;
    public static SKColor Song => Now.Blue;
    public static SKColor Play => Now.Pink;
    public static SKColor Danger => Now.Danger;
    public static SKColor Go => Now.Go;
    public static SKColor[] Lines => Now.Lines;
    /// <summary>One colour per mixer group.</summary>
    public static SKColor[] Groups => Now.Groups;

    /// <summary>Piano keys look nearly the same in every theme; the white ones are whiter on a light background.</summary>
    public static SKColor WhiteKey => Now.Light ? SKColors.White : new(0xE0, 0xE4, 0xEB);
    public static readonly SKColor BlackKey = new(0x1B, 0x20, 0x2A), OnWhiteKey = new(0x0B, 0x0E, 0x13), OnBlackKey = new(0xEE, 0xF1, 0xF6);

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
