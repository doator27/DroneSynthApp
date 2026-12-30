using System.Text.RegularExpressions;

namespace DroneSynth.Core;

/// <summary>A sample made ready for a drone or synth line, which play it at any pitch and hold it for as long as a note lasts.</summary>
public sealed class Tuned
{
    private readonly float[] _data;
    private readonly int _from, _to; // the part that goes round; no loop when both are 0
    private readonly float _speed;

    /// <param name="always">Go round even if the sample itself has no loop, for a drone.</param>
    public Tuned(Sample s, int root, bool always)
    {
        int n = s.Frames;
        _data = new float[n];
        for (int i = 0; i < n; i++) _data[i] = (s.Data[i * 2] + s.Data[i * 2 + 1]) * 0.5f;
        _speed = s.Rate / Scales.MidiHz(root);
        if (s.Loops) (_from, _to) = (s.LoopStart, s.LoopEnd);
        else if (always) (_from, _to) = (0, n);
        int length = _to - _from;
        if (length < 8) { _from = _to = 0; return; }
        // The end melts into what comes before the start, so going round isn't heard. A single cycle of a wave has to stay exactly as long as it is.
        int fade = length < 3000 ? 0 : Math.Min(length / 4, (int)(s.Rate * (s.Loops ? 0.01f : 0.4f)));
        _from = Math.Max(_from, fade);
        for (int i = 0; i < fade; i++)
        {
            float t = (i + 1f) / fade;
            // Equal power for the long fade between unrelated parts, straight for the short one between matching parts.
            var (old, next) = s.Loops ? (1f - t, t) : (MathF.Cos(t * MathF.PI / 2), MathF.Sin(t * MathF.PI / 2));
            _data[_to - fade + i] = _data[_to - fade + i] * old + _data[_from - fade + i] * next;
        }
    }

    /// <summary>How far to move for each sample made, for a pitch.</summary>
    public double Step(float hz, float sampleRate) => hz * _speed / sampleRate;

    /// <summary>The sound at a place, which then moves on. Silent past the end of one that doesn't go round.</summary>
    public float Read(ref double at, double step)
    {
        int i = (int)at;
        float f = (float)(at - i);
        float a = At(i - 1), b = At(i), c = At(i + 1), d = At(i + 2);
        at += step;
        if (_to > 0) { if (at >= _to) at = _from + (at - _to) % (_to - _from); }
        else if (at > _data.Length + 4) at = _data.Length + 4;
        // A curve through four points: clean also when played much slower than it was recorded.
        float c1 = 0.5f * (c - a), c2 = a - 2.5f * b + 2f * c - 0.5f * d, c3 = 0.5f * (d - a) + 1.5f * (b - c);
        return ((c3 * f + c2) * f + c1) * f + b;
    }

    private float At(int i)
    {
        if (_to > 0 && i >= _to) i = _from + (i - _to) % (_to - _from);
        return (uint)i < (uint)_data.Length ? _data[i] : 0f;
    }
}

/// <summary>Finds out which note a sample is, so that it plays in tune.</summary>
public static partial class RootNote
{
    /// <summary>What the file says if somebody set it, else its name, else what it sounds like. Middle C when nothing tells.</summary>
    public static int Of(Sample s)
    {
        if (s is { Root: { } sure, RootSure: true }) return sure;
        int heard = Listen(s), named = FromName(s.Name);
        // Makers don't agree whether middle C is C3 or C4, so the name gives the note and the sound the octave.
        if (named >= 0) return heard >= 0 && (heard - named) % 12 == 0 ? heard : named;
        if (s.Root is { } said and not 60) return said;
        return heard >= 0 ? heard : s.Root ?? 60;
    }

    [GeneratedRegex(@"(?<![A-Za-z0-9])([A-Ga-g])([#b]?)(-1|[0-8])(?![A-Za-z0-9])")]
    private static partial Regex Note();

    /// <summary>The note in a name such as "Rhodes F#3", or -1.</summary>
    public static int FromName(string name)
    {
        var found = Note().Matches(name[(name.LastIndexOf('/') + 1)..]);
        if (found.Count == 0) return -1;
        var g = found[^1].Groups;
        int note = "C D EF G A B".IndexOf(char.ToUpperInvariant(g[1].Value[0])) + (g[2].Value switch { "#" => 1, "b" => -1, _ => 0 }) + (int.Parse(g[3].Value) + 1) * 12;
        return note is >= 0 and <= 127 ? note : -1;
    }

    /// <summary>The note a sound has, or -1 when it has none, like most drums.</summary>
    public static int Listen(Sample s)
    {
        const int least = 24;
        int window = s.Rate / 10, longest = s.Rate / 30, shortest = Math.Max(2, s.Rate / 2000), n = s.Frames;
        if (n < window / 2 + longest) return -1;
        window = Math.Min(window, n - longest);
        float Mono(int i) => s.Data[i * 2] + s.Data[i * 2 + 1];
        // A moment after the loudest place, where the attack has settled.
        int loudest = 0;
        for (int i = 1; i < n; i++) if (MathF.Abs(Mono(i)) > MathF.Abs(Mono(loudest))) loudest = i;
        int from = Math.Clamp(loudest + s.Rate / 20, 0, n - window - longest);
        var x = new float[window + longest];
        for (int i = 0; i < x.Length; i++) x[i] = Mono(from + i);
        float mean = x.Average();
        for (int i = 0; i < x.Length; i++) x[i] -= mean;
        // How alike the sound is to itself a little later: most at whole cycles.
        var alike = new float[longest];
        float best = 0;
        double first = 0;
        for (int i = 0; i < window; i++) first += x[i] * x[i];
        double later = first;
        for (int lag = 1; lag < longest; lag++)
        {
            later += x[lag + window - 1] * x[lag + window - 1] - x[lag - 1] * x[lag - 1];
            if (lag < shortest - 1) continue;
            float sum = 0;
            for (int i = 0; i < window; i++) sum += x[i] * x[i + lag];
            alike[lag] = (float)(2 * sum / (first + later + 1e-9));
        }
        bool below = false; // it has to have come down from the peak at no delay at all
        for (int lag = shortest; lag < longest - 1; lag++)
        {
            below |= alike[lag] < 0.3f;
            if (below && alike[lag] > alike[lag - 1] && alike[lag] >= alike[lag + 1]) best = MathF.Max(best, alike[lag]);
        }
        if (best < 0.8f) return -1;
        below = false;
        for (int lag = shortest; lag < longest - 1; lag++)
        {
            below |= alike[lag] < 0.3f;
            if (!below || alike[lag] < best * 0.93f || alike[lag] < alike[lag - 1] || alike[lag] < alike[lag + 1]) continue;
            float a = alike[lag - 1], b = alike[lag], c = alike[lag + 1], bend = a - 2 * b + c;
            float hz = s.Rate / (lag + (bend == 0 ? 0 : 0.5f * (a - c) / bend));
            int note = (int)MathF.Round(69 + 12 * MathF.Log2(hz / 440f));
            return note is >= least and <= 108 ? note : -1;
        }
        return -1;
    }
}
