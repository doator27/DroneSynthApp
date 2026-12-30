using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>
/// A concert lighting rig after the one Chris Kuroda (CK5) runs for Phish: thirty short trusses on motors carrying 72 LED bars,
/// 44 moving spotlights in the air and 16 on the stage floor. The trusses glide from one shape to another while the beams follow the music.
/// </summary>
public sealed partial class Display
{
    private const int Rows = 5, Across = 6, Trusses = Rows * Across, BarCount = 72, AirSpots = 44, FloorSpots = 16, Lamps = 6; // lamps drawn per LED bar
    private const int BeamCorners = 12, LampCorners = 6, Spiral = 9, Looks = 7;
    /// <summary>How often each shape comes up, in the order of <see cref="Hang"/>.</summary>
    private static readonly int[] ShapeOdds = [2, 12, 12, 10, 8, 6, 4, 3, 4, 1];
    private static readonly (SKColor A, SKColor B, SKColor Bars)[] Gels =
    [
        (new(0x20, 0x50, 0xFF), new(0xFF, 0x9A, 0x20), new(0x30, 0x70, 0xFF)), (new(0xFF, 0x20, 0xA0), new(0x20, 0xE0, 0xFF), new(0xC0, 0x30, 0xFF)),
        (new(0xFF, 0x28, 0x18), new(0xFF, 0xE8, 0xC8), new(0xFF, 0x50, 0x10)), (new(0x20, 0xE0, 0x60), new(0x90, 0x30, 0xFF), new(0x20, 0xFF, 0xA0)),
        (new(0xFF, 0xC0, 0x20), new(0xFF, 0x50, 0x20), new(0xFF, 0xD8, 0x60)), (new(0xD8, 0xE8, 0xFF), new(0x30, 0x60, 0xFF), new(0xF0, 0xF4, 0xFF)),
        (new(0x10, 0xC8, 0xC8), new(0xFF, 0x60, 0x70), new(0x20, 0xF0, 0xD0)), (new(0x80, 0x28, 0xFF), new(0xFF, 0xB0, 0x30), new(0xA0, 0x50, 0xFF)),
    ];

    private readonly (float X, float Y, float Z)[] _ends = new (float, float, float)[Trusses * 2];
    private readonly SKPoint[] _lightAt = new SKPoint[(AirSpots + FloorSpots) * BeamCorners + BarCount * Lamps * LampCorners];
    private readonly SKColor[] _lightColour = new SKColor[(AirSpots + FloorSpots) * BeamCorners + BarCount * Lamps * LampCorners];
    private readonly float[] _pan = new float[AirSpots + FloorSpots], _tilt = new float[AirSpots + FloorSpots];
    private readonly SKPaint _light = new() { Color = SKColors.White, BlendMode = SKBlendMode.Screen }; // brightens without burning out to white;
    private int _shapeFrom, _shapeTo = 1, _look, _gelFrom, _gelTo;
    private float _shapeAge, _lookAge, _gelAge = 9f;

    /// <summary>Where one end of a truss hangs: x and height about -1..1 and 0..1, z from the front (0) to the back (1).</summary>
    private (float X, float Y, float Z) Hang(int shape, int row, int column, int end)
    {
        float u = -1f + 2f * (column + (end == 0 ? 0.06f : 0.94f)) / Across, z = row / (Rows - 1f), t = _time;
        switch (shape)
        {
            case 1: return (u, 0.82f + 0.16f * MathF.Sin(u * 3.4f - t * 0.9f + row * 0.35f), z); // a wave running across
            case 2: return (u, 0.8f + 0.18f * MathF.Sin(t * 0.8f - row * 1.25f), z); // level lines going up and down one after another
            case 3: return (u, 0.82f + 0.12f * MathF.Sin(u * 2.6f - t * 0.7f) + 0.09f * MathF.Sin(t * 0.55f - row * 1.4f), z); // a swell, both ways at once
            case 4: return (u, 0.81f + 0.15f * MathF.Sin(t * 0.75f + column * 1.05f + row * 0.6f), z); // each truss level, in moving steps
            case 5: return (u, 0.82f + 0.17f * u * MathF.Sin(t * 0.65f + row * 0.8f), z); // long lines rocking like a seesaw
            case 6: return (u, 0.68f + 0.26f * Math.Abs(u) + 0.05f * MathF.Sin(t * 0.8f - row * 1.2f), z); // V
            case 7: return (u, 0.95f - 0.26f * u * u + 0.04f * MathF.Sin(t * 0.8f - row * 1.2f), z); // an arch
            case 8: return (u, 0.84f + ((column + end + row) % 2 == 0 ? 0.1f : -0.1f) * MathF.Sin(t * 0.6f), z); // zigzag, folding and unfolding
            case Spiral: // winding into the distance
                float q = (row * Across + column + (end == 0 ? 0.06f : 0.94f)) / Trusses, turn = q * 13f + t * 0.25f, wide = 1f - 0.7f * q;
                return (MathF.Cos(turn) * wide, 0.68f + 0.3f * MathF.Sin(turn) * wide, q);
            default: return (u, 0.92f - 0.05f * row, z); // level
        }
    }

    /// <summary>The next shape: mostly waves and lines going up and down, a spiral once in a long while.</summary>
    private int NextShape()
    {
        int total = ShapeOdds.Sum() - ShapeOdds[_shapeTo], pick = _random.Next(total);
        for (int i = 0; ; i++)
        {
            if (i == _shapeTo) continue;
            if ((pick -= ShapeOdds[i]) < 0) return i;
        }
    }

    private void Rig(Kit kit, SKRect r)
    {
        float seconds = _step / 30f;
        (_shapeAge, _lookAge, _gelAge) = (_shapeAge + seconds, _lookAge + seconds, _gelAge + seconds);
        if (_shapeAge > (_shapeTo == Spiral ? 8f : 16f - 4f * _loud)) (_shapeFrom, _shapeTo, _shapeAge) = (_shapeTo, NextShape(), 0f);
        if (_lookAge > 9f || _lookAge > 4f && _kick > 0.6f)
        {
            (_look, _lookAge) = (Another(_look, Looks), 0f);
            if (_random.Next(2) == 0) (_gelFrom, _gelTo, _gelAge) = (_gelTo, Another(_gelTo, Gels.Length), 0f);
        }

        // Motors take their time.
        float moved = Math.Clamp(_shapeAge / 5f, 0f, 1f);
        moved = moved * moved * (3f - 2f * moved);
        float steep = Math.Clamp(r.Width / r.Height * 1.3f, 0.65f, 1f); // on a tall screen the same slopes would look too steep
        for (int i = 0; i < _ends.Length; i++)
        {
            int truss = i / 2;
            var (from, to) = (Hang(_shapeFrom, truss / Across, truss % Across, i % 2), Hang(_shapeTo, truss / Across, truss % Across, i % 2));
            _ends[i] = (Between(from.X, to.X, moved), 0.88f + (Between(from.Y, to.Y, moved) - 0.88f) * steep, Between(from.Z, to.Z, moved));
        }

        // Seen from the floor: what hangs further back looks smaller and lower.
        float eye = r.Bottom - r.Height * 0.1f, wideness = r.Width * 0.47f, tall = r.Height * 0.86f;
        SKPoint See(float x, float y, float z) { float s = 1f / (1f + Math.Max(-0.6f, z) * 0.65f); return new(r.MidX + x * wideness * s, eye - y * tall * s); }

        using (var haze = SKShader.CreateRadialGradient(new(r.MidX, eye - tall * 0.45f), Math.Max(r.Width, r.Height) * 0.6f, [Gel(1).WithAlpha((byte)(26 + 40 * _loud)), Gel(1).WithAlpha(0)], SKShaderTileMode.Clamp))
        using (var fog = new SKPaint { Shader = haze })
        {
            kit.Canvas.DrawRect(r, kit.Fill(new(0x05, 0x06, 0x0A)));
            kit.Canvas.DrawRect(r, fog);
        }

        // The trusses, two rails each
        using var rails = new SKPath();
        float drop = Math.Max(1.5f, Math.Min(r.Width, r.Height) * 0.012f);
        for (int i = 0; i < _ends.Length; i += 2)
        {
            SKPoint a = See(_ends[i].X, _ends[i].Y, _ends[i].Z), b = See(_ends[i + 1].X, _ends[i + 1].Y, _ends[i + 1].Z);
            rails.MoveTo(a.X, a.Y - drop); rails.LineTo(b.X, b.Y - drop); rails.LineTo(b); rails.LineTo(a); rails.Close();
        }
        kit.Canvas.DrawPath(rails, kit.Stroke(new(0x4A, 0x50, 0x5E), 1));

        int at = 0;
        void Corner(SKPoint p, SKColor c) { _lightAt[at] = p; _lightColour[at++] = c; }

        // LED bars: three on the first twelve trusses, two on the rest. They show the sound, low notes in the middle.
        for (int truss = 0; truss < Trusses; truss++)
        {
            int bars = truss < 12 ? 3 : 2, lamps = bars * Lamps;
            var (a, b) = (_ends[truss * 2], _ends[truss * 2 + 1]);
            for (int k = 0; k < lamps; k++)
            {
                float from = (k + k / Lamps * 0.25f + 0.1f) / (lamps + 0.75f), to = from + 0.75f / (lamps + 0.75f), x = Between(a.X, b.X, from);
                float heard = _level[Math.Clamp((int)(Math.Abs(x) * Bands * 0.8f) + truss / Across * 2, 0, Bands - 1)], chase = 0.5f + 0.5f * MathF.Sin(x * 7f - _time * 4f + truss / Across * 1.1f);
                float power = Math.Min(1f, 0.3f + heard * (0.3f + 0.6f * chase) + _kick * 0.35f);
                SKPoint p = See(x, Between(a.Y, b.Y, from), Between(a.Z, b.Z, from)), q = See(Between(a.X, b.X, to), Between(a.Y, b.Y, to), Between(a.Z, b.Z, to));
                float thick = drop * 1.7f;
                var c = Gel(2).WithAlpha((byte)(255 * power));
                Corner(p, c); Corner(q, c); Corner(new(q.X, q.Y + thick), c);
                Corner(p, c); Corner(new(q.X, q.Y + thick), c); Corner(new(p.X, p.Y + thick), c);
            }
        }

        // Spotlights: two on every truss but the last sixteen, which have one, and a row along the floor
        float follow = 1f - MathF.Pow(0.9f, _step);
        for (int i = 0; i < AirSpots + FloorSpots; i++)
        {
            bool floor = i >= AirSpots;
            float x, y, z;
            if (floor) (x, y, z) = (-0.95f + 1.9f * (i - AirSpots) / (FloorSpots - 1f), 0.02f, 0.5f);
            else
            {
                int truss = i < 28 ? i / 2 : i - 14;
                float along = i < 28 ? 0.25f + 0.5f * (i % 2) : 0.5f;
                var (a, b) = (_ends[truss * 2], _ends[truss * 2 + 1]);
                (x, y, z) = (Between(a.X, b.X, along), Between(a.Y, b.Y, along), Between(a.Z, b.Z, along));
            }
            var (pan, tilt) = _look switch
            {
                0 => (0f, 0.1f), // straight down
                1 => (x * 0.95f, -0.2f), // fanned out
                2 => (-x * 1.5f, 0.1f), // crossing in the middle
                3 => (0.8f * MathF.Sin(_time * 0.9f + z * 1.5f), -0.2f), // sweeping together
                4 => (x * 0.5f + 0.25f * MathF.Sin(_time * 0.7f), -0.75f), // out over the crowd
                5 => (0.35f * MathF.Sin(x * 3.4f - _time * 0.9f), 0f), // rippling along with the wave
                _ => ((i % 2 == 0 ? 0.6f : -0.6f) * (1f + 0.25f * MathF.Sin(_time * 0.8f)), 0f), // crossed in pairs
            };
            _pan[i] += (pan - _pan[i]) * follow;
            _tilt[i] += (tilt - _tilt[i]) * follow;
            float heard = _level[i * 11 % Bands], power = Math.Min(1f, 0.2f + 0.55f * heard + 0.3f * _loud + 0.35f * _kick) * (floor ? 0.55f : _look == 2 ? 0.5f : 0.75f);
            float reach = (floor ? 0.75f : 0.95f) * (0.75f + 0.3f * _loud), up = floor ? 1f : -1f, near = 1f / (1f + z * 0.65f);
            SKPoint start = See(x, y, z), end = See(x + MathF.Sin(_pan[i]) * reach, y + up * MathF.Cos(_pan[i]) * reach, z + _tilt[i] * reach);
            float dx = end.X - start.X, dy = end.Y - start.Y, length = Math.Max(1f, MathF.Sqrt(dx * dx + dy * dy)), nx = -dy / length, ny = dx / length;
            float narrow = drop * 0.9f * near, broad = narrow + length * 0.085f;
            var colour = Gel(floor ? 1 : (z * (Rows - 1) + 0.5f) % 2 < 1 ? 0 : 1);
            SKColor lit = colour.WithAlpha((byte)(255 * power)), gone = colour.WithAlpha(0);
            SKPoint sl = new(start.X + nx * narrow, start.Y + ny * narrow), sr = new(start.X - nx * narrow, start.Y - ny * narrow);
            SKPoint el = new(end.X + nx * broad, end.Y + ny * broad), er = new(end.X - nx * broad, end.Y - ny * broad);
            Corner(sl, gone); Corner(start, lit); Corner(el, gone);
            Corner(start, lit); Corner(end, gone); Corner(el, gone);
            Corner(start, lit); Corner(sr, gone); Corner(er, gone);
            Corner(start, lit); Corner(er, gone); Corner(end, gone);
        }

        // The stage, with the backline as shadows
        SKPoint left = See(-1.05f, 0f, 0.6f), right = See(1.05f, 0f, 0.6f);
        var shadow = kit.Fill(new(0x02, 0x02, 0x04));
        kit.Canvas.DrawRect(new(r.Left, left.Y, r.Right, r.Bottom), shadow);
        foreach (var (x, wide, high) in Backline)
        {
            SKPoint a = See(x - wide, high, 0.6f), b = See(x + wide, 0f, 0.6f);
            kit.Canvas.DrawRect(new(a.X, a.Y, b.X, b.Y), shadow);
        }
        kit.Canvas.DrawLine(left, right, kit.Stroke(Gel(1).WithAlpha((byte)(70 + 120 * _loud)), 1));

        using var all = SKVertices.CreateCopy(SKVertexMode.Triangles, _lightAt, null, _lightColour);
        kit.Canvas.DrawVertices(all, SKBlendMode.Modulate, _light);

        // One of the three colours in use, on its way from the last set to the next
        SKColor Gel(int which)
        {
            static SKColor Of((SKColor A, SKColor B, SKColor Bars) g, int w) => w switch { 0 => g.A, 1 => g.B, _ => g.Bars };
            return Theme.Mix(Of(Gels[_gelFrom], which), Of(Gels[_gelTo], which), Math.Min(1f, _gelAge / 1.5f));
        }
        static float Between(float a, float b, float t) => a + (b - a) * t;
        int Another(int now, int of) => (now + 1 + _random.Next(of - 1)) % of;
    }

    private static readonly (float X, float Wide, float High)[] Backline = [(-0.78f, 0.13f, 0.06f), (-0.42f, 0.1f, 0.075f), (0.02f, 0.17f, 0.045f), (0.02f, 0.07f, 0.075f), (0.42f, 0.09f, 0.08f), (0.76f, 0.14f, 0.055f)];
}
