using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Kept by name in the settings.</summary>
public enum DisplayMode { Wave, Spectrum, Orbit, Classic, Ridges, Stars, Fire, Tunnel, Kaleidoscope, Aurora, Rig, Circles, Standing }

/// <summary>Live pictures of the sound.</summary>
public sealed partial class Display(SynthEngine engine)
{
    private const int Shown = 1920; // 40 ms
    private readonly float[] _a = new float[Shown * 2], _b = new float[Shown * 2];
    private readonly Spectrum _spectrum = new();
    private float _orbit;
    private float[] _bars = [];
    public DisplayMode Mode { get; set; }

    public void Draw(Kit kit, SKRect r, DisplayMode mode, SKColor c)
    {
        // The pictures are made of light, so on a light theme they get a dark screen.
        var look = Theme.Now;
        if (!look.Light) { DrawOn(kit, r, mode, c); return; }
        try { Theme.Now = Phone.Look.Screen with { Round = look.Round }; DrawOn(kit, r, mode, Theme.Mix(c, SKColors.White, 0.5f)); }
        finally { Theme.Now = look; }
    }

    private void DrawOn(Kit kit, SKRect r, DisplayMode mode, SKColor c)
    {
        kit.Box(r, Theme.Card, 14);
        var inside = r.Inset(8);
        kit.Canvas.Save();
        kit.Canvas.ClipRect(inside);
        using var path = new SKPath();
        if (mode is > DisplayMode.Orbit and not DisplayMode.Standing) Listen();
        if (mode == DisplayMode.Spectrum) Bars(kit, inside, c);
        else if (mode == DisplayMode.Classic) Classic(kit, inside);
        else if (mode == DisplayMode.Ridges) Ridges(kit, inside);
        else if (mode == DisplayMode.Stars) Stars(kit, inside);
        else if (mode == DisplayMode.Fire) Fire(kit, inside);
        else if (mode == DisplayMode.Tunnel) Tunnel(kit, inside);
        else if (mode == DisplayMode.Kaleidoscope) Kaleidoscope(kit, inside);
        else if (mode == DisplayMode.Aurora) Aurora(kit, inside);
        else if (mode == DisplayMode.Rig) Rig(kit, inside);
        else if (mode == DisplayMode.Circles) Circles(kit, inside);
        else if (mode == DisplayMode.Standing) DrawStanding(kit, inside, c);
        else
        {
            if (mode == DisplayMode.Wave)
            {
                engine.ScopeLeft.Latest(_a);
                int start = 0;
                float best = 0;
                for (int i = 8; i < Shown; i++) // starts at the steepest rise so the picture holds still
                    if (_a[i - 1] < 0 && _a[i] >= 0 && _a[i + 8] - _a[i - 8] is var rise && rise > best * 1.02f) (best, start) = (rise, i);
                for (int i = 0; i < Shown; i += 4)
                    Add(path, i, inside.Left + inside.Width * i / (Shown - 1), inside.MidY - Math.Clamp(_a[start + i], -1, 1) * inside.Height * 0.48f);
            }
            else
            {
                engine.Scope1.Latest(_a);
                engine.Scope2.Latest(_b);
                float size = Math.Min(inside.Width, inside.Height) * 0.48f, most = 0.05f;
                for (int i = 0; i < Shown; i++) most = Math.Max(most, Math.Max(Math.Abs(_a[i]), Math.Abs(_b[i])));
                size /= _orbit = Math.Max(most, _orbit * 0.98f); // fills the picture however quiet the drones are
                for (int i = 0; i < Shown; i += 2) Add(path, i, inside.MidX + _a[i] * size, inside.MidY - _b[i] * size);
            }
            kit.Canvas.DrawPath(path, kit.Stroke(c.WithAlpha(60), 6));
            kit.Canvas.DrawPath(path, kit.Stroke(c, 2));
        }
        kit.Canvas.Restore();
    }

    private static void Add(SKPath p, int i, float x, float y) { if (i == 0) p.MoveTo(x, y); else p.LineTo(x, y); }

    private void Bars(Kit kit, SKRect r, SKColor c)
    {
        int n = Math.Max(8, (int)(r.Width / 7));
        if (_bars.Length != n) _bars = new float[n];
        _spectrum.Analyze(engine.ScopeLeft);
        float perBin = SynthEngine.SampleRate / (float)Spectrum.Size;
        for (int i = 0; i < n; i++)
        {
            int from = (int)(20 * MathF.Pow(1000, i / (float)n) / perBin), to = Math.Max(from + 1, (int)(20 * MathF.Pow(1000, (i + 1f) / n) / perBin));
            float db = -120;
            for (int b = from; b < Math.Min(to, _spectrum.Db.Length); b++) db = Math.Max(db, _spectrum.Db[b]);
            _bars[i] = Math.Max(Math.Clamp((db + 80) / 80, 0, 1), _bars[i] - 0.03f);
            float x = r.Left + r.Width * i / n, h = Math.Max(2, _bars[i] * r.Height);
            kit.Box(new(x + 1, r.Bottom - h, x + r.Width / n - 1, r.Bottom), Theme.Mix(Theme.Mix(c, Theme.Card, 0.4f), c, _bars[i]), 2);
        }
    }
}
