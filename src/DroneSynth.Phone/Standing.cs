using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>
/// The standing wave, if the sound has one: its repeating cycle sent both ways along a string, slowed down enough to watch.
/// The bright dots are where the string never moves.
/// </summary>
public sealed partial class Display
{
    private const int Cycle = 256, Along = 160, Moments = 48;
    private readonly StandingWave _finder = new();
    private readonly float[] _slow = new float[StandingWave.Window];
    private readonly float[] _cycle = new float[Cycle], _fresh = new float[Cycle];
    private readonly float[] _reach = new float[Along + 1];
    private Task<StandingWave.Result>? _search;
    private long _searched;
    private bool _haveCycle;
    private float _swing;
    /// <summary>What was found last.</summary>
    public StandingWave.Result Standing { get; private set; }
    /// <summary>For tests: looks at once instead of alongside the drawing.</summary>
    internal bool LookNow { get; set; }

    /// <summary>The drones by themselves while any are heard, or else everything.</summary>
    private void Listen(Span<float> into)
    {
        engine.ScopeDrones.Latest(into);
        float most = 0;
        foreach (float v in into) most = Math.Max(most, Math.Abs(v));
        if (most < 0.002f) engine.ScopeSlow.Latest(into);
    }

    private void Look()
    {
        if (_search is { IsCompleted: true } done)
        {
            var now = done.IsCompletedSuccessfully ? done.Result : default;
            if (!now.Found || !Standing.Found || Math.Abs(now.Period / Standing.Period - 1) > 0.03f) _haveCycle = false;
            Standing = now;
            _search = null;
        }
        if (_search is not null || !LookNow && Environment.TickCount64 - _searched < 300) return;
        _searched = Environment.TickCount64;
        Listen(_slow);
        _search = LookNow ? Task.FromResult(_finder.Find(_slow)) : Task.Run(() => _finder.Find(_slow));
        if (LookNow) { LookNow = false; Look(); LookNow = true; }
    }

    private static float Wrapped(float[] cycle, float p)
    {
        p = (p - MathF.Floor(p)) * Cycle;
        int i = (int)p % Cycle;
        return cycle[i] + (cycle[(i + 1) % Cycle] - cycle[i]) * (p - (int)p);
    }

    /// <summary>Takes in the newest repeat, turned so that it lies over the ones before it.</summary>
    private void Follow(float period)
    {
        Span<float> recent = stackalloc float[(int)period + 4];
        Listen(recent);
        float mean = 0, most = 1e-6f;
        for (int i = 0; i < Cycle; i++)
        {
            float at = 1 + period * i / Cycle;
            int whole = (int)at;
            mean += _fresh[i] = recent[whole] + (recent[whole + 1] - recent[whole]) * (at - whole);
        }
        for (int i = 0; i < Cycle; i++) most = Math.Max(most, Math.Abs(_fresh[i] -= mean / Cycle));
        for (int i = 0; i < Cycle; i++) _fresh[i] /= most;
        if (!_haveCycle) { _fresh.CopyTo(_cycle, 0); _haveCycle = true; return; }
        int turn = 0;
        float best = float.MinValue;
        for (int t = 0; t < Cycle; t++)
        {
            float alike = 0;
            for (int i = 0; i < Cycle; i += 2) alike += _cycle[i] * _fresh[(i + t) % Cycle];
            if (alike > best) (best, turn) = (alike, t);
        }
        for (int i = 0; i < Cycle; i++) _cycle[i] += (_fresh[(i + turn) % Cycle] - _cycle[i]) * 0.12f;
    }

    /// <summary>The string's height: the wave going one way meets itself coming back, and both ends stay put.</summary>
    private float String(float along, float moment) => 0.5f * (Wrapped(_cycle, moment + along / 2) - Wrapped(_cycle, moment - along / 2));

    private void DrawStanding(Kit kit, SKRect r, SKColor c)
    {
        Look();
        bool large = r.Height > 150;
        var s = Standing;
        string title, about;
        if (!s.Heard) (title, about) = ("Nothing to hear yet", "Turn up a drone");
        else if (s.Found) (title, about) = ($"Standing wave: {(s.Hz < 100 ? $"{s.Hz:0.00}" : $"{s.Hz:0.0}")} Hz", $"Everything repeats every {s.Milliseconds:0.0} ms, {s.Match * 100:0.0}% alike");
        else (title, about) = ("No standing wave", s.Period > 0 ? $"Nearest: {s.Hz:0.0} Hz, but only {s.Match * 100:0}% alike" : "Nothing in the sound repeats");
        var head = r.CutTop(large ? 46 : 18);
        kit.Text(title, large ? head.CutTop(26) : head, large ? 18 : 12, s.Found ? Theme.Text : Theme.Muted, true, -1);
        if (large) kit.Text(about, head, 13, Theme.Muted, align: -1);

        using var path = new SKPath();
        if (!s.Found)
        {
            // The sound as it is, running by
            Listen(_a.AsSpan(0, 800));
            float most = 0.01f;
            for (int i = 0; i < 800; i++) most = Math.Max(most, Math.Abs(_a[i]));
            for (int i = 0; i < 800; i += 2) Add(path, i, r.Left + r.Width * i / 798, r.MidY - _a[i] / most * r.Height * 0.4f);
            kit.Canvas.DrawPath(path, kit.Stroke(Theme.Muted, 1.5f));
            return;
        }
        Follow(s.Period);
        if (large)
        {
            // The cycle itself, twice over, held still
            var strip = r.CutTop(Math.Min(110, r.Height * 0.26f));
            r.Top += 14;
            for (int i = 0; i <= Cycle * 2; i += 2) Add(path, i, strip.Left + strip.Width * i / (Cycle * 2), strip.MidY - _cycle[i % Cycle] * strip.Height * 0.44f);
            kit.Canvas.DrawLine(strip.MidX, strip.Top, strip.MidX, strip.Bottom, kit.Stroke(Theme.Line, 1));
            kit.Canvas.DrawPath(path, kit.Stroke(c.WithAlpha(170), 1.8f));
        }
        float widest = 0.05f;
        for (int x = 0; x <= Along; x++)
        {
            float reach = 0;
            for (int t = 0; t < Moments; t++) reach = Math.Max(reach, Math.Abs(String(x / (float)Along, t / (float)Moments)));
            widest = Math.Max(widest, _reach[x] = reach);
        }
        float high = r.Height * 0.46f / widest;
        float X(int x) => r.Left + 6 + (r.Width - 12) * x / Along;
        void Trace(float moment, SKColor colour, float width)
        {
            path.Reset();
            for (int x = 0; x <= Along; x++) Add(path, x, X(x), r.MidY - String(x / (float)Along, moment) * high);
            kit.Canvas.DrawPath(path, kit.Stroke(colour, width));
        }
        // How far it swings, then where it has just been, then where it is
        path.Reset();
        for (int x = 0; x <= Along; x++) Add(path, x, X(x), r.MidY - _reach[x] * high);
        for (int x = Along; x >= 0; x--) path.LineTo(X(x), r.MidY + _reach[x] * high);
        path.Close();
        kit.Canvas.DrawPath(path, kit.Fill(c.WithAlpha(34)));
        long clock = Environment.TickCount64;
        _swing = clock % 8000 / 8000f;
        for (int k = large ? 7 : 3; k > 0; k--) Trace(_swing - k * 0.012f, c.WithAlpha((byte)(70 - k * 8)), 1.4f);
        Trace(_swing, c, large ? 3 : 2);
        for (int x = 0; x <= Along; x++)
            if (x is 0 or Along || _reach[x] < widest * 0.14f && _reach[x] <= _reach[x - 1] && _reach[x] < _reach[x + 1]) kit.Canvas.DrawCircle(X(x), r.MidY, large ? 5 : 3, kit.Fill(Theme.Text));
    }
}
