using System.Runtime.InteropServices;
using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Visualizers in the spirit of the old music players: they move with the loudness, the bass and the notes.</summary>
public sealed partial class Display
{
    private const int Bands = 48;
    private readonly float[] _level = new float[Bands], _peak = new float[Bands], _fall = new float[Bands];
    private readonly Random _random = new(7);
    private long _last;
    private float _loud, _bass, _bassMean, _kick, _hue, _time, _step = 1f; // _step is this picture's time in thirtieths of a second

    /// <summary>Listens once per picture: how loud each band is, and whether the bass just jumped.</summary>
    private void Listen()
    {
        long now = Environment.TickCount64;
        _step = _last == 0 ? 1f : Math.Clamp((now - _last) * 0.03f, 0.2f, 4f);
        _last = now;
        _time += _step / 30f;
        _spectrum.Analyze(engine.ScopeLeft);
        float perBin = SynthEngine.SampleRate / (float)Spectrum.Size, sum = 0f, low = 0f;
        for (int i = 0; i < Bands; i++)
        {
            int from = (int)(30 * MathF.Pow(500, i / (float)Bands) / perBin), to = Math.Max(from + 1, (int)(30 * MathF.Pow(500, (i + 1f) / Bands) / perBin));
            float db = -120;
            for (int b = from; b < to; b++) db = Math.Max(db, _spectrum.Db[b]);
            // Highs are always quieter, so they are lifted a little to join in.
            float v = Math.Clamp((db + 62 + i * 0.35f) / 58, 0, 1);
            _level[i] = v > _level[i] ? _level[i] + (v - _level[i]) * 0.7f : Math.Max(v, _level[i] - 0.035f * _step);
            if (_level[i] >= _peak[i]) (_peak[i], _fall[i]) = (_level[i], 0);
            else { _fall[i] += 0.0014f * _step; _peak[i] = Math.Max(0, _peak[i] - _fall[i] * _step); }
            sum += _level[i];
            if (i < 12) low += _level[i];
        }
        (_loud, _bass) = (sum / Bands, low / 12);
        _bassMean += (_bass - _bassMean) * 0.05f * _step;
        _kick = Math.Max(_kick * MathF.Pow(0.85f, _step), Math.Clamp((_bass - _bassMean) * 5, 0, 1));
        _hue = (_hue + (0.25f + _loud) * _step) % 360;
    }

    private static SKColor Hue(float h, float value = 100, float saturation = 80, byte alpha = 255) => SKColor.FromHsv(((h % 360) + 360) % 360, saturation, value).WithAlpha(alpha);

    // ---- Classic: the green, yellow and red lamps with falling peaks ----------------------------------------

    private void Classic(Kit kit, SKRect r)
    {
        int columns = Math.Clamp((int)(r.Width / 15), 12, Bands), rows = Math.Clamp((int)(r.Height / 8), 8, 60);
        float w = r.Width / columns, h = r.Height / rows;
        using var colours = SKShader.CreateLinearGradient(new(0, r.Bottom), new(0, r.Top), [new(0x18, 0xC8, 0x30), new(0x9A, 0xE0, 0x20), new(0xFF, 0xD0, 0x20), new(0xFF, 0x40, 0x20)], [0, 0.45f, 0.7f, 1], SKShaderTileMode.Clamp);
        using var lit = new SKPaint { Shader = colours };
        var dark = kit.Fill(Theme.Raised.WithAlpha(110));
        kit.Canvas.DrawRect(r, dark);
        for (int i = 0; i < columns; i++)
        {
            int band = i * Bands / columns, next = Math.Max(band + 1, (i + 1) * Bands / columns);
            float v = 0, p = 0;
            for (int b = band; b < next; b++) (v, p) = (Math.Max(v, _level[b]), Math.Max(p, _peak[b]));
            int lamps = (int)MathF.Round(v * rows), cap = Math.Clamp((int)MathF.Round(p * rows), 0, rows - 1);
            float x = r.Left + i * w;
            if (lamps > 0) kit.Canvas.DrawRect(new(x, r.Bottom - lamps * h, x + w, r.Bottom), lit);
            kit.Canvas.DrawRect(new(x, r.Bottom - (cap + 1) * h, x + w, r.Bottom - cap * h), kit.Fill(new(0xD8, 0xDE, 0xE8)));
        }
        var gap = kit.Fill(Theme.Card);
        for (int i = 0; i <= columns; i++) kit.Canvas.DrawRect(new(r.Left + i * w - 1, r.Top, r.Left + i * w + 1, r.Bottom), gap);
        for (int i = 0; i <= rows; i++) kit.Canvas.DrawRect(new(r.Left, r.Top + i * h - 0.75f, r.Right, r.Top + i * h + 0.75f), gap);
    }

    // ---- Ridges: the last seconds as a mountain range -------------------------------------------------------

    private const int Lines = 36;
    private readonly float[][] _ridges = [.. Enumerable.Range(0, Lines).Select(_ => new float[Bands])];
    private int _ridge;
    private float _ridgeAt;

    private void Ridges(Kit kit, SKRect r)
    {
        _ridgeAt += _step / 2.5f;
        while (_ridgeAt >= 1) { _ridgeAt--; _ridge = (_ridge + 1) % Lines; Array.Copy(_level, _ridges[_ridge], Bands); }
        using var path = new SKPath();
        for (int k = Lines - 1; k >= 0; k--)
        {
            var line = _ridges[(_ridge - k + Lines) % Lines];
            float back = (k + _ridgeAt) / Lines, near = 1 - back, y = r.Bottom - r.Height * (0.04f + 0.66f * MathF.Pow(back, 0.8f)), half = r.Width * (0.5f - 0.22f * back);
            path.Reset();
            path.MoveTo(r.MidX - half, r.Bottom + 4);
            for (int i = 0; i < Bands; i++)
            {
                float edge = MathF.Sin(MathF.PI * (i + 0.5f) / Bands); // the ends stay flat
                path.LineTo(r.MidX - half + 2 * half * i / (Bands - 1), y - line[i] * line[i] * edge * r.Height * 0.38f * (0.4f + 0.6f * near));
            }
            path.LineTo(r.MidX + half, r.Bottom + 4);
            kit.Canvas.DrawPath(path, kit.Fill(Theme.Card));
            path.Reset();
            for (int i = 0; i < Bands; i++)
                Add(path, i, r.MidX - half + 2 * half * i / (Bands - 1), y - line[i] * line[i] * MathF.Sin(MathF.PI * (i + 0.5f) / Bands) * r.Height * 0.38f * (0.4f + 0.6f * near));
            kit.Canvas.DrawPath(path, kit.Stroke(Hue(_hue + back * 140, 100, 65, (byte)(40 + 200 * near)), 1 + near));
        }
    }

    // ---- Stars ----------------------------------------------------------------------------------------------

    private readonly (float X, float Y, float Z)[] _stars = new (float, float, float)[220];

    private void Stars(Kit kit, SKRect r)
    {
        float speed = (0.004f + _loud * 0.03f + _kick * 0.05f) * _step, size = Math.Max(r.Width, r.Height) * 0.5f;
        for (int i = 0; i < _stars.Length; i++)
        {
            var (x, y, z) = _stars[i];
            float before = z;
            z -= speed;
            if (z <= 0.03f)
            {
                float a = _random.NextSingle() * MathF.Tau, far = 0.08f + _random.NextSingle();
                _stars[i] = (MathF.Cos(a) * far, MathF.Sin(a) * far, before == 0 ? 0.05f + _random.NextSingle() * 0.95f : 1);
                continue;
            }
            _stars[i] = (x, y, z);
            float near = 1 - z, tail = Math.Min(1, z + speed * 1.5f + 0.004f), turn = _time * 0.05f, c = MathF.Cos(turn), s = MathF.Sin(turn);
            SKPoint At(float depth) => new(r.MidX + (x * c - y * s) / depth * size * 0.35f, r.MidY + (x * s + y * c) / depth * size * 0.35f);
            kit.Canvas.DrawLine(At(tail), At(z), kit.Stroke(Hue(_hue + i % 5 * 18, 100, 15 + 60 * _loud, (byte)(40 + 215 * near)), 0.8f + near * near * 3.2f));
        }
        if (_kick > 0.05f) kit.Canvas.DrawCircle(r.MidX, r.MidY, size * 0.25f * _kick, kit.Fill(Hue(_hue, 100, 60, (byte)(50 * _kick))));
    }

    // ---- Fire -----------------------------------------------------------------------------------------------

    private const int FireWide = 96, FireHigh = 64;
    private readonly float[] _heat = new float[FireWide * (FireHigh + 2)];
    private readonly uint[] _firePixels = new uint[FireWide * FireHigh];
    private static readonly uint[] FireColours = [.. Enumerable.Range(0, 256).Select(i =>
    {
        float t = i / 255f;
        uint red = (uint)(255 * Math.Clamp(t * 2.6f, 0, 1)), green = (uint)(255 * Math.Clamp(t * 2.6f - 0.85f, 0, 1)), blue = (uint)(255 * Math.Clamp(t * 3f - 2f, 0, 1)), alpha = (uint)(255 * Math.Clamp(t * 5f, 0, 1));
        return alpha << 24 | blue * alpha / 255 << 16 | green * alpha / 255 << 8 | red * alpha / 255; // RGBA in memory, premultiplied
    })];
    private float _fireAt;

    private void Fire(Kit kit, SKRect r)
    {
        _fireAt = Math.Min(4, _fireAt + _step * 1.3f);
        for (; _fireAt >= 1; _fireAt--)
        {
            // Fed from below by the sound, low notes in the middle; it rises, spreads and cools.
            for (int x = 0; x < FireWide; x++)
            {
                float v = _level[Math.Min(Bands - 1, Math.Abs(x * 2 - FireWide) * Bands / FireWide)];
                float fuel = Math.Clamp(v * 1.25f + _kick * 0.3f, 0, 1.15f) * (0.55f + 0.6f * _random.NextSingle());
                _heat[FireHigh * FireWide + x] = _heat[(FireHigh + 1) * FireWide + x] = fuel;
            }
            for (int y = 0; y < FireHigh; y++)
                for (int x = 0, at = y * FireWide; x < FireWide; x++, at++)
                {
                    int left = x > 0 ? -1 : 0, right = x < FireWide - 1 ? 1 : 0, below = at + FireWide;
                    _heat[at] = Math.Max(0, (_heat[below + left] + _heat[below] * 1.4f + _heat[below + right] + _heat[below + FireWide]) / 4.4f - 0.009f);
                }
        }
        for (int i = 0; i < _firePixels.Length; i++) _firePixels[i] = FireColours[(int)(Math.Min(1, _heat[i]) * 255)];
        using var image = SKImage.FromPixelCopy(new SKImageInfo(FireWide, FireHigh, SKColorType.Rgba8888, SKAlphaType.Premul), MemoryMarshal.AsBytes(_firePixels.AsSpan()));
        kit.Canvas.DrawImage(image, r, new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    // ---- Pictures fed back into themselves ------------------------------------------------------------------

    private SKSurface? _front, _back;
    private readonly SKPaint _ink = new() { IsAntialias = true, IsStroke = true, StrokeCap = SKStrokeCap.Round };
    private static readonly SKSamplingOptions Smoothly = new(SKFilterMode.Linear);

    /// <summary>Draws the last picture again, a little larger, turned and dimmer, then lets <paramref name="add"/> draw over it.</summary>
    private void Feedback(Kit kit, SKRect r, float zoom, float turn, float keep, Action<SKCanvas, float, float> add)
    {
        // Kept small and in ordinary memory: soft edges suit it, and Android may empty the graphics chip at any time.
        float scale = 300 / Math.Max(r.Width, r.Height);
        int w = Math.Max(16, (int)(r.Width * scale)), h = Math.Max(16, (int)(r.Height * scale));
        if (_front is null || _back is null || _front.Canvas.DeviceClipBounds.Size != new SKSizeI(w, h))
        {
            _front?.Dispose();
            _back?.Dispose();
            var info = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
            (_front, _back) = (SKSurface.Create(info), SKSurface.Create(info));
            _front.Canvas.Clear();
        }
        var c = _back.Canvas;
        c.Clear();
        c.Save();
        c.Translate(w / 2f, h / 2f);
        c.RotateDegrees(turn * _step);
        c.Scale(MathF.Pow(zoom, _step));
        c.Translate(-w / 2f, -h / 2f);
        using (var before = _front.Snapshot())
        using (var dim = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * MathF.Pow(keep, _step))) })
            c.DrawImage(before, 0, 0, Smoothly, dim);
        c.Restore();
        add(c, w, h);
        (_front, _back) = (_back, _front);
        using var now = _front.Snapshot();
        kit.Canvas.DrawImage(now, r, Smoothly);
    }

    private SKPaint Glow(SKColor c, float width) { _ink.Color = c.WithAlpha((byte)(c.Alpha * Math.Min(1, _step))); _ink.StrokeWidth = width; return _ink; }

    /// <summary>The wave bent into a ring, flying outwards.</summary>
    private void Tunnel(Kit kit, SKRect r) => Feedback(kit, r, 1.035f + _kick * 0.05f, MathF.Sin(_time * 0.21f) * 2.4f, 0.955f, (c, w, h) =>
    {
        engine.ScopeLeft.Latest(_a);
        using var path = new SKPath();
        float size = Math.Min(w, h) * (0.16f + 0.1f * _bass);
        const int points = 120;
        float mx = w / 2 + MathF.Sin(_time * 0.37f) * w * 0.1f, my = h / 2 + MathF.Cos(_time * 0.29f) * h * 0.1f;
        for (int i = 0; i < points; i++)
        {
            float t = i / (float)points, v = _a[i * 14] * (1 - t) + _a[(i + points) * 14] * t; // the two ends meet
            float a = t * MathF.Tau, d = size * (1 + Math.Clamp(v, -1, 1) * 1.1f);
            Add(path, i, mx + MathF.Cos(a) * d, my + MathF.Sin(a) * d);
        }
        path.Close();
        c.DrawPath(path, Glow(Hue(_hue, 85, 90, 90), 5));
        c.DrawPath(path, Glow(Hue(_hue + 50, 100, 65, 230), 1.4f));
    });

    /// <summary>Two notes drawing against each other, mirrored six times and folding inwards.</summary>
    private void Kaleidoscope(Kit kit, SKRect r) => Feedback(kit, r, 0.975f - _kick * 0.03f, 1.6f, 0.94f, (c, w, h) =>
    {
        engine.ScopeLeft.Latest(_a);
        using var path = new SKPath();
        float size = Math.Max(w, h) * 0.52f;
        for (int i = 0; i < 60; i++)
        {
            float t = i / 59f, v = Math.Clamp(_a[i * 16], -1, 1);
            Add(path, i, size * (0.12f + 0.88f * t), v * size * 0.35f * MathF.Sin(t * MathF.PI));
        }
        c.Save();
        c.Translate(w / 2, h / 2);
        c.RotateDegrees(_time * 9);
        for (int k = 0; k < 6; k++)
        {
            for (int side = 0; side < 2; side++)
            {
                c.DrawPath(path, Glow(Hue(_hue + side * 70, 100, 85, 170), 1.3f));
                float v = _level[(k * 7 + 5) % Bands];
                c.DrawCircle(size * (0.3f + 0.4f * v), 0, 2 + 10 * v * (0.4f + _kick), Glow(Hue(_hue + 180, 100, 70, (byte)(40 + 150 * v)), 1.5f));
                c.Scale(1, -1);
            }
            c.RotateDegrees(60);
        }
        c.Restore();
    });

    /// <summary>Slow ribbons of colour, one for each part of the sound.</summary>
    private void Aurora(Kit kit, SKRect r) => Feedback(kit, r, 1.006f, 0, 0.93f, (c, w, h) =>
    {
        using var path = new SKPath();
        for (int k = 0; k < 6; k++)
        {
            float v = 0;
            for (int b = k * 8; b < k * 8 + 8; b++) v = Math.Max(v, _level[b]);
            path.Reset();
            for (int i = 0; i <= 24; i++)
            {
                float x = i / 24f, y = 0.5f + 0.2f * MathF.Sin(_time * (0.23f + k * 0.07f) + x * (2.2f + k * 0.5f) + k * 1.7f) + 0.16f * v * MathF.Sin(x * 9 + _time * (0.9f + k * 0.13f) + k);
                Add(path, i, x * w, y * h);
            }
            c.DrawPath(path, Glow(Hue(_hue + k * 34, 80, 90, (byte)(6 + 34 * v)), 4 + 22 * v));
            c.DrawPath(path, Glow(Hue(_hue + k * 34 + 20, 100, 60, (byte)(20 + 130 * v)), 1.2f));
        }
    });
}
