using DroneSynth.Core;
using SadRogue.Primitives;

namespace DroneSynth.UI;

public enum VisualMode { ScopeAndSpectrum, DronesAndXY, Waterfall }

/// <summary>Live displays drawn with half-block characters, giving two dots per text row.</summary>
public sealed class Visualizer(SynthEngine engine)
{
    private const int ScopeSamples = 1920; // 40 ms
    private readonly float[] _a = new float[ScopeBuffer.Size / 2], _b = new float[ScopeBuffer.Size / 2];
    private readonly Spectrum _spectrum = new();
    private float[] _bars = [];
    private readonly List<float[]> _history = [];
    private int _frame;

    public VisualMode Mode { get; set; }
    public static string Name(VisualMode m) => m switch
    {
        VisualMode.ScopeAndSpectrum => "SCOPE + SPECTRUM",
        VisualMode.DronesAndXY => "DRONE I / II + XY",
        _ => "WATERFALL",
    };

    public void Draw(Canvas c, Rectangle r)
    {
        _frame++;
        int half = r.Width / 2;
        var left = new Rectangle(r.X, r.Y, half, r.Height);
        var right = new Rectangle(r.X + half, r.Y, r.Width - half, r.Height);
        switch (Mode)
        {
            case VisualMode.ScopeAndSpectrum:
                Scope(c, Frame(c, left, "OSCILLOSCOPE 40ms"), engine.ScopeLeft, Dos.BrightGreen);
                Bars(c, Frame(c, right, "SPECTRUM 20Hz-20kHz"));
                break;
            case VisualMode.DronesAndXY:
                int third = r.Width * 3 / 8;
                Scope(c, Frame(c, new(r.X, r.Y, third, r.Height), "DRONE I"), engine.Scope1, Dos.BrightCyan);
                Scope(c, Frame(c, new(r.X + third, r.Y, third, r.Height), "DRONE II"), engine.Scope2, Dos.Pink);
                XY(c, Frame(c, new(r.X + 2 * third, r.Y, r.Width - 2 * third, r.Height), "XY I/II"));
                break;
            default:
                Waterfall(c, Frame(c, r, "WATERFALL 20Hz-20kHz"));
                break;
        }
    }

    private static Rectangle Frame(Canvas c, Rectangle r, string title)
    {
        c.Fill(r.X, r.Y, r.Width, r.Height, Dos.Black);
        c.Box(r.X, r.Y, r.Width, r.Height, title, Dos.DarkGray, Dos.Black, Dos.Gray);
        return new(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2);
    }

    /// <summary>Lights dots in a double-height grid; two dots in one cell become a full block.</summary>
    private static void Dot(Canvas c, Rectangle r, int x, int y2, Color color)
    {
        if (x < 0 || y2 < 0 || x >= r.Width || y2 >= r.Height * 2) return;
        int cx = r.X + x, cy = r.Y + y2 / 2, g = c.Surface[cx, cy].Glyph;
        char want = (y2 & 1) == 0 ? '▀' : '▄', other = (y2 & 1) == 0 ? '▄' : '▀';
        bool full = g == Canvas.Glyph(other) || g == Canvas.Glyph('█');
        c.Put(cx, cy, full ? '█' : want, color);
    }

    private void Scope(Canvas c, Rectangle r, ScopeBuffer source, Color color)
    {
        for (int x = 0; x < r.Width; x += 2) c.Put(r.X + x, r.Y + r.Height / 2, '·', Dos.DarkGray);
        var data = _a.AsSpan(0, ScopeSamples * 2);
        source.Latest(data);
        // Start at the steepest rising zero crossing so the picture holds still.
        int start = 0;
        float best = 0;
        for (int i = 8; i < ScopeSamples; i++)
        {
            float rise = data[i + 8 < data.Length ? i + 8 : i] - data[i - 8];
            if (data[i - 1] < 0 && data[i] >= 0 && rise > best * 1.02f) { best = rise; start = i; }
        }
        int previous = -1;
        for (int x = 0; x < r.Width; x++)
        {
            float v = data[start + x * (ScopeSamples - 1) / Math.Max(1, r.Width - 1)];
            int y = Math.Clamp((int)((0.5f - v * 0.5f) * r.Height * 2), 0, r.Height * 2 - 1);
            if (previous < 0) previous = y;
            for (int j = Math.Min(y, previous); j <= Math.Max(y, previous); j++) Dot(c, r, x, j, color);
            previous = y;
        }
    }

    /// <summary>Spectrum levels 0..1 on a logarithmic 20 Hz to 20 kHz axis.</summary>
    private float[] Levels(int columns)
    {
        _spectrum.Analyze(engine.ScopeLeft);
        var v = new float[columns];
        for (int x = 0; x < columns; x++)
        {
            float Bin(float t) => 20f * MathF.Pow(1000f, t / columns) * Spectrum.Size / SynthEngine.SampleRate;
            float lo = Bin(x), hi = Bin(x + 1), db = -120;
            if (hi - lo < 1.5f)
            {
                int b = (int)lo; // narrow columns: blend neighbouring bins
                db = _spectrum.Db[b] + (_spectrum.Db[b + 1] - _spectrum.Db[b]) * (lo - b);
            }
            else for (int b = (int)lo; b <= hi && b < _spectrum.Db.Length; b++) db = MathF.Max(db, _spectrum.Db[b]);
            v[x] = Math.Clamp((db + 80f) / 75f, 0f, 1f);
        }
        return v;
    }

    private void Bars(Canvas c, Rectangle r)
    {
        var now = Levels(r.Width);
        if (_bars.Length != r.Width) _bars = new float[r.Width];
        for (int x = 0; x < r.Width; x++)
        {
            _bars[x] = MathF.Max(now[x], _bars[x] - 0.025f);
            int h = (int)(_bars[x] * r.Height * 2);
            for (int j = 0; j < h; j++)
            {
                float t = j / (r.Height * 2f);
                Dot(c, r, x, r.Height * 2 - 1 - j, t > 0.8f ? Dos.BrightRed : t > 0.55f ? Dos.Yellow : Dos.BrightGreen);
            }
        }
    }

    private void XY(Canvas c, Rectangle r)
    {
        var x = _a.AsSpan(0, 2048);
        var y = _b.AsSpan(0, 2048);
        engine.Scope1.Latest(x);
        engine.Scope2.Latest(y);
        for (int i = 0; i < x.Length; i++)
            Dot(c, r, (int)((x[i] * 0.5f + 0.5f) * r.Width), (int)((0.5f - y[i] * 0.5f) * r.Height * 2), i > 1024 ? Dos.Yellow : Dos.Brown);
    }

    private static readonly (char Glyph, Color Color)[] Heat =
        [(' ', Dos.Black), ('░', Dos.Blue), ('▒', Dos.Blue), ('▓', Dos.BrightBlue), ('▒', Dos.Cyan), ('▓', Dos.BrightCyan), ('▓', Dos.Yellow), ('█', Dos.White)];

    private void Waterfall(Canvas c, Rectangle r)
    {
        if (_history.Count > 0 && _history[0].Length != r.Width) _history.Clear();
        if (_frame % 6 == 0) _history.Insert(0, Levels(r.Width));
        if (_history.Count > r.Height) _history.RemoveRange(r.Height, _history.Count - r.Height);
        for (int j = 0; j < _history.Count; j++)
            for (int x = 0; x < r.Width; x++)
            {
                var (glyph, color) = Heat[(int)(_history[j][x] * (Heat.Length - 1))];
                c.Put(r.X + x, r.Y + j, glyph, color);
            }
    }
}
