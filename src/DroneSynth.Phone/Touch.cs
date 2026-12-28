using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>A finger on the screen, followed from touch to release.</summary>
public sealed class Finger
{
    internal Zone? Zone;
    internal long DownAt;
    internal bool LongDone;
    /// <summary>True once it has moved far enough to be a drag rather than a tap.</summary>
    public bool Dragging { get; internal set; }
    public SKPoint Start { get; internal set; }
    public SKPoint At { get; internal set; }
    /// <summary>Movement since the last report.</summary>
    public SKPoint Step { get; internal set; }
    /// <summary>Anything the touched control wants to remember.</summary>
    public object? Memory;
}

/// <summary>An area that reacts to touch. Zones are rebuilt on every frame; a finger keeps the one it went down on.</summary>
public sealed class Zone(string id, SKRect area)
{
    public string Id { get; } = id;
    public SKRect Area { get; } = area;
    public float Slop { get; init; } = 8;
    public Action<Finger>? Down { get; init; }
    public Action<Finger>? Move { get; init; }
    public Action<Finger>? Up { get; init; }
    public Action<Finger>? Tap { get; init; }
    public Action? DoubleTap { get; init; }
    /// <summary>A single tap, once it is certain that no second one follows.</summary>
    public Action? SingleTap { get; init; }
    public Action? Long { get; init; }
    /// <summary>The second mouse button. Without one it does what a long press does.</summary>
    public Action<SKPoint>? Second { get; init; }
    /// <summary>What the wheel and the plus and minus keys do here, by knob travel, for controls that are not in the parameter table.</summary>
    public Action<float>? Turn { get; init; }
}

/// <summary>Finds what each finger touches and tells taps, double taps, long presses and drags apart.</summary>
public sealed class TouchInput
{
    private const int LongMs = 500, DoubleMs = 320;
    private readonly List<Zone> _zones = [];
    private readonly Dictionary<int, Finger> _fingers = [];
    private (string Id, long At) _lastTap;
    private (Action Do, long At)? _single;
    /// <summary>Replaceable for tests.</summary>
    public Func<long> Clock { get; set; } = () => Environment.TickCount64;

    public IReadOnlyList<Zone> Zones => _zones;
    internal void Clear() => _zones.Clear();
    internal void Add(Zone z) => _zones.Add(z);
    public bool IsHeld(string id) => _fingers.Values.Any(f => f.Zone?.Id == id);
    public Finger? HeldBy(string id) => _fingers.Values.FirstOrDefault(f => f.Zone?.Id == id);

    /// <summary>What a touch here would reach.</summary>
    public Zone? At(SKPoint at) => _zones.LastOrDefault(z => z.Area.Contains(at));

    /// <summary>Works a zone from the keyboard.</summary>
    internal void Press(Zone z)
    {
        var f = new Finger { Zone = z, Start = new(z.Area.MidX, z.Area.MidY), At = new(z.Area.MidX, z.Area.MidY), DownAt = Clock() };
        z.Down?.Invoke(f);
        z.Up?.Invoke(f);
        z.Tap?.Invoke(f);
        z.SingleTap?.Invoke();
    }

    public void Down(int finger, SKPoint at)
    {
        _single = null;
        Up(finger, at, true);
        var f = new Finger { Start = at, At = at, DownAt = Clock() };
        f.Zone = At(at);
        _fingers[finger] = f;
        f.Zone?.Down?.Invoke(f);
    }

    public void Move(int finger, SKPoint at)
    {
        if (!_fingers.TryGetValue(finger, out var f) || f.Zone is not { } z) return;
        if (!f.Dragging)
        {
            if (SKPoint.Distance(at, f.Start) < z.Slop) return;
            f.Dragging = true;
            f.At = z.Slop > 1 ? at : f.At; // no jump by the distance it took to notice
        }
        f.Step = at - f.At;
        f.At = at;
        if (!f.LongDone) z.Move?.Invoke(f);
    }

    public void Up(int finger, SKPoint at, bool cancelled = false)
    {
        if (!_fingers.Remove(finger, out var f) || f.Zone is not { } z) return;
        z.Up?.Invoke(f);
        if (cancelled || f.Dragging || f.LongDone) return;
        long now = Clock();
        if (z.DoubleTap is not null && _lastTap.Id == z.Id && now - _lastTap.At < DoubleMs) { _lastTap = default; z.DoubleTap(); return; }
        _lastTap = (z.Id, now);
        z.Tap?.Invoke(f);
        if (z.SingleTap is { } single) _single = (single, now);
    }

    public void CancelAll() { _single = null; foreach (int f in _fingers.Keys.ToList()) Up(f, default, true); }

    /// <summary>Called for every frame: whatever happens by waiting. On a phone this is not the thread that touches arrive on.</summary>
    internal void CheckLongPress()
    {
        if (_single is { } single && Clock() - single.At >= DoubleMs) { _single = null; single.Do(); }
        foreach (var f in _fingers.Values.ToList())
            if (f is { Dragging: false, LongDone: false, Zone.Long: { } action } && Clock() - f.DownAt > LongMs) { f.LongDone = true; action(); }
    }
}
