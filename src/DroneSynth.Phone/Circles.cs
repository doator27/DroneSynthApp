using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>A circle for each instrument that is playing, all round the same centre, each bent into that instrument's own wave.</summary>
public sealed partial class Display
{
    private const int Heard = 1024, Match = 64, Join = 24, FirstStart = 260, Shortest = 300, Longest = Heard - FirstStart - Match;
    /// <summary>From the centre outwards: the drums, the sampler, the lines and the drones.</summary>
    private static readonly int[] CircleOrder = [.. Groove.RowOrder, .. Enumerable.Range(Core.Mix.Lines, Core.Mix.Tracks - Core.Mix.Lines)];
    private readonly float[] _heard = new float[Heard], _round = new float[Longest];
    private readonly float[] _there = new float[Core.Mix.Tracks], _most = new float[Core.Mix.Tracks], _glow = new float[Core.Mix.Tracks];
    private readonly long[] _seen = new long[Core.Mix.Tracks];
    /// <summary>The instruments that have a circle now.</summary>
    internal IEnumerable<int> InCircles => CircleOrder.Where(t => _there[t] > 0.5f);

    private static SKColor CircleColour(int track) => track >= Core.Mix.Lines ? PhoneApp.TargetColour(track) : Hue(Array.IndexOf(CircleOrder, track) * 360f / Core.Mix.Lines + 20, 100, 62);

    private void Circles(Kit kit, SKRect r)
    {
        long time = Environment.TickCount64;
        int now = engine.Tracks.Now;
        float total = 0;
        for (int t = 0; t < Core.Mix.Tracks; t++)
        {
            engine.Tracks.Read(t, now, _heard);
            float peak = 0;
            foreach (float v in _heard) peak = Math.Max(peak, Math.Abs(v));
            if (peak > 0.002f) _seen[t] = time;
            // A circle stays for a few seconds after its last sound, so a beat doesn't make them all jump about.
            bool stays = _seen[t] != 0 && time - _seen[t] < 5000;
            _there[t] += ((stays ? 1 : 0) - _there[t]) * Math.Min(1, 0.12f * _step);
            if (!stays && _there[t] < 0.01f) _there[t] = 0;
            _most[t] = Math.Max(peak, _most[t] * MathF.Pow(0.995f, _step));
            _glow[t] = Math.Max(Math.Min(1, peak / Math.Max(0.02f, _most[t])), _glow[t] - 0.06f * _step);
            total += _there[t];
        }
        float size = Math.Min(r.Width, r.Height) / 2;
        if (total < 0.05f)
        {
            kit.Canvas.DrawCircle(r.MidX, r.MidY, size * 0.6f, kit.Stroke(Theme.Line, 1.5f));
            if (r.Height > 60) kit.Text("Play something", new(r.Left, r.MidY - 12, r.Right, r.MidY + 12), 14, Theme.Muted);
            return;
        }
        bool named = size > 140;
        float gap = Math.Min(size * 0.86f / Math.Max(1, total), size * 0.3f), at = size * 0.1f + (size * 0.86f - gap * total) / 2;
        int points = Math.Clamp((int)(size * 2.4f), 120, 420);
        using var path = new SKPath();
        foreach (int t in CircleOrder)
        {
            if (_there[t] == 0) continue;
            float radius = at + gap * _there[t] / 2;
            at += gap * _there[t];
            int length = WholeCycles(t, now);
            // Every instrument fills its room, the loud ones a little more, and dies away as it does.
            float reach = gap * (0.55f + 0.4f * Math.Min(1, _most[t] / 0.3f)) / Math.Max(0.02f, _most[t]);
            path.Reset();
            for (int i = 0; i < points; i++)
            {
                float p = i * (float)length / points;
                int k = (int)p;
                float v = _round[k] + (_round[(k + 1) % length] - _round[k]) * (p - k), far = Math.Max(1, radius + v * reach);
                var (sin, cos) = MathF.SinCos(2 * MathF.PI * i / points);
                Add(path, i, r.MidX + sin * far, r.MidY - cos * far);
            }
            path.Close();
            var c = CircleColour(t);
            float bright = _there[t] * (0.35f + 0.65f * _glow[t]);
            kit.Canvas.DrawPath(path, kit.Stroke(c.WithAlpha((byte)(70 * bright * _glow[t])), named ? 7 : 4));
            kit.Canvas.DrawPath(path, kit.Stroke(c.WithAlpha((byte)(255 * bright)), named ? 2 : 1.4f));
        }
        if (named) Names(kit, r, size, gap, total);
    }

    /// <summary>Which circle is which, set round the picture so that neighbours don't cover each other.</summary>
    private void Names(Kit kit, SKRect r, float size, float gap, float total)
    {
        float at = size * 0.1f + (size * 0.86f - gap * total) / 2;
        int n = 0;
        foreach (int t in CircleOrder)
        {
            if (_there[t] == 0) continue;
            float radius = at + gap * _there[t] / 2;
            at += gap * _there[t];
            var (sin, cos) = MathF.SinCos(n++ * 2.39996f);
            float x = Math.Clamp(r.MidX + sin * radius, r.Left + 28, r.Right - 28), y = r.MidY - cos * radius;
            var box = new SKRect(x - 27, y - 7.5f, x + 27, y + 7.5f);
            kit.Box(box, Theme.Card.WithAlpha((byte)(190 * _there[t])), 7);
            kit.Text(PhoneApp.TargetName(t), box, 10, CircleColour(t).WithAlpha((byte)(255 * _there[t])), true);
        }
    }

    /// <summary>Puts a stretch of the instrument's sound into <see cref="_round"/> whose end runs on into its start, and gives its length.</summary>
    private int WholeCycles(int track, int now)
    {
        var x = _heard;
        engine.Tracks.Read(track, now, x);
        int start = Join, length = Shortest;
        float best = 0;
        for (int i = Join; i < FirstStart; i++) // the steepest rise, so that the picture holds still
            if (x[i - 1] < 0 && x[i] >= 0 && x[i + 2] - x[i - 2] is var rise && rise > best * 1.02f) (best, start) = (rise, i);
        float least = float.MaxValue;
        for (int l = Shortest; l < Longest; l++)
        {
            float off = 0;
            for (int i = 0; i < Match && off < least; i++) { float d = x[start + i] - x[start + l + i]; off += d * d; }
            if (off < least) (least, length) = (off, l);
        }
        for (int i = 0; i < length; i++)
        {
            float v = x[start + i], late = (i - (length - Join)) / (float)Join;
            _round[i] = late <= 0 ? v : v + (x[start + i - length < 0 ? 0 : start + i - length] - v) * late;
        }
        return length;
    }
}
