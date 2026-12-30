using System.Runtime.InteropServices;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>How the background of a psychedelic theme moves.</summary>
public enum Trip { None, Oil, Spiral, Rings, Waves, Kaleidoscope }

/// <summary>Paints those backgrounds: a small picture, worked out fifteen times a second and stretched over the screen.</summary>
internal sealed class TripBackground : IDisposable
{
    private const int Wide = 72;
    private readonly uint[] _colours = new uint[256];
    private uint[] _pixels = [];
    private SKImage? _image;
    private Look? _look;
    private long _drawn = long.MinValue;
    private (int, int) _size;

    public void Draw(SKCanvas canvas, float width, float height, Look look, long now, bool moves)
    {
        // The same number of points either way up.
        float scale = Wide / Math.Min(width, height);
        int w = Math.Max(8, (int)(width * scale)), h = Math.Max(8, (int)(height * scale));
        if (_image is null || look != _look || (w, h) != _size || (moves && now - _drawn is >= 66 or < 0))
        {
            if (look != _look) Mix(look);
            (_look, _size, _drawn) = (look, (w, h), now);
            if (_pixels.Length != w * h) _pixels = new uint[w * h];
            Paint(look.Trip, w, h, moves ? now % 86_400_000 / 1000f : 40f);
            _image?.Dispose();
            _image = SKImage.FromPixelCopy(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Opaque), MemoryMarshal.AsBytes(_pixels.AsSpan()));
        }
        canvas.DrawImage(_image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKCubicResampler.Mitchell));
    }

    /// <summary>All the way round the theme's colours, so there is never an edge.</summary>
    private void Mix(Look look)
    {
        var c = look.Swirl;
        for (int i = 0; i < _colours.Length; i++)
        {
            float at = i * c.Length / 256f, t = at - (int)at;
            var x = Theme.Mix(c[(int)at % c.Length], c[((int)at + 1) % c.Length], t * t * (3 - 2 * t));
            _colours[i] = (uint)(x.Red | x.Green << 8 | x.Blue << 16 | 255 << 24);
        }
    }

    private void Paint(Trip trip, int w, int h, float t)
    {
        float size = Math.Min(w, h);
        t *= 0.35f;
        for (int py = 0, i = 0; py < h; py++)
            for (int px = 0; px < w; px++, i++)
            {
                float x = (px - w * 0.5f) / size * 2, y = (py - h * 0.5f) / size * 2, v; // -1..1 across the short side
                switch (trip)
                {
                    case Trip.Spiral:
                        float r = MathF.Sqrt(x * x + y * y) + 0.05f;
                        v = MathF.Atan2(y, x) / (2 * MathF.PI) * 2 + MathF.Log(r) * 0.9f + 0.12f * MathF.Sin(r * 7 - t) - t * 0.25f;
                        break;
                    case Trip.Rings:
                        float ax = x - 0.7f * MathF.Sin(t * 0.31f), ay = y - 1.1f * MathF.Cos(t * 0.23f), bx = x + 0.8f * MathF.Cos(t * 0.27f), by = y + 0.9f * MathF.Sin(t * 0.19f);
                        v = 0.55f * MathF.Sqrt(ax * ax + ay * ay) + 0.45f * MathF.Sin(MathF.Sqrt(bx * bx + by * by) * 3 - t * 0.6f) - t * 0.12f;
                        break;
                    case Trip.Waves:
                        v = y * 0.6f + 0.22f * MathF.Sin(x * 2.6f + t * 0.5f) + 0.13f * MathF.Sin(x * 4.7f - y * 1.9f - t * 0.33f) - t * 0.07f;
                        break;
                    case Trip.Kaleidoscope:
                        const float part = MathF.PI / 4;
                        float angle = MathF.Atan2(y, x) + t * 0.05f, far = MathF.Sqrt(x * x + y * y);
                        angle = MathF.Abs(angle - MathF.Floor(angle / part + 0.5f) * part);
                        v = Oil(far * MathF.Cos(angle) * 1.5f + t * 0.1f, far * MathF.Sin(angle) * 2.5f, t);
                        break;
                    default:
                        v = Oil(x, y, t);
                        break;
                }
                _pixels[i] = _colours[(int)((v - MathF.Floor(v)) * 256) & 255];
            }
    }

    /// <summary>Folds the picture into itself twice, which looks like coloured oil between two sheets of glass.</summary>
    private static float Oil(float x, float y, float t)
    {
        float a = x + 0.6f * MathF.Sin(1.7f * y + t * 0.4f), b = y + 0.6f * MathF.Sin(1.9f * x - t * 0.3f);
        a += 0.35f * MathF.Sin(2.9f * b + t * 0.23f);
        b += 0.35f * MathF.Cos(2.6f * a - t * 0.27f);
        return 0.5f + 0.35f * MathF.Sin(1.3f * a + t * 0.2f) + 0.3f * MathF.Cos(1.5f * b) + 0.05f * t;
    }

    public void Dispose() => _image?.Dispose();
}
