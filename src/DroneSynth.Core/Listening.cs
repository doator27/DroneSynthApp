using System.Diagnostics;

namespace DroneSynth.Core;

/// <summary>
/// How far what is heard lags behind what the engine makes: the player's buffer, and with Bluetooth headphones a good deal more.
/// Pictures, playheads and recorded notes go by what is heard. Without reports from the player, that is what was made last.
/// </summary>
public sealed class Listening
{
    private const int Most = SynthEngine.SampleRate * 4;
    private sealed record Anchor(double Heard, long Stamp);
    private Anchor? _anchor;
    private long _made;
    private int _trim;

    /// <summary>Ticks of <see cref="Stopwatch"/>. Tests use their own.</summary>
    public Func<long> Clock { get; set; } = Stopwatch.GetTimestamp;
    /// <summary>Whether the player has said how late it is.</summary>
    public bool Known => Volatile.Read(ref _anchor) is not null;
    /// <summary>Frames to add to what the player says, for headphones that are later than they admit.</summary>
    public int Trim { get => Volatile.Read(ref _trim); set => Volatile.Write(ref _trim, value); }
    /// <summary>Frames made so far.</summary>
    internal long Made => Volatile.Read(ref _made);
    internal void Add(int frames) => Volatile.Write(ref _made, _made + frames);

    /// <summary>The player says how many of the frames made haven't been heard yet. Call from the thread that makes them.</summary>
    public void Report(double unheard)
    {
        long now = Clock();
        double heard = _made - unheard;
        // Reports wobble a little; only a real change, such as other headphones, counts at once.
        if (_anchor is { } a && HeardAt(a, now) is var guess && Math.Abs(heard - guess) < SynthEngine.SampleRate * 0.05) heard = guess + (heard - guess) * 0.2;
        Volatile.Write(ref _anchor, new(heard, now));
    }

    /// <summary>Forgets what the player said.</summary>
    public void Reset() => Volatile.Write(ref _anchor, null);

    /// <summary>How many frames ago the sound heard right now was made.</summary>
    public int Behind => Volatile.Read(ref _anchor) is { } a ? (int)Math.Clamp(Made - HeardAt(a, Clock()) + Trim, 0, Most) : 0;

    private static double HeardAt(Anchor a, long now) => a.Heard + (now - a.Stamp) * (double)SynthEngine.SampleRate / Stopwatch.Frequency;
}
