namespace DroneSynth.Core;

/// <summary>The recent sound of every instrument by itself, thinned to 12 kHz. Written by the audio thread and read by the displays.</summary>
public sealed class TrackScopes(Listening listening)
{
    public const int Thinning = 4, Rate = SynthEngine.SampleRate / Thinning;
    private const int Moments = ScopeBuffer.Size / Thinning;
    private readonly float[] _data = new float[Moments * Mix.Tracks];
    private int _pos;

    /// <summary>Takes one moment of all instruments, as sums over <see cref="Thinning"/> samples, and empties it.</summary>
    internal void Write(float[] sums)
    {
        int at = (_pos & (Moments - 1)) * Mix.Tracks;
        for (int t = 0; t < sums.Length; t++) { _data[at + t] = float.IsFinite(sums[t]) ? sums[t] * (1f / Thinning) : 0f; sums[t] = 0f; }
        Volatile.Write(ref _pos, _pos + 1);
    }

    /// <summary>Where the newest sound is that can be heard now. Use the same place for all instruments of one picture.</summary>
    public int Now => Volatile.Read(ref _pos) - Math.Min(listening.Behind / Thinning, Moments - Rate / 5);

    /// <summary>Copies an instrument's sound up to that place, oldest first.</summary>
    public void Read(int track, int now, Span<float> into)
    {
        int start = now - into.Length;
        for (int i = 0; i < into.Length; i++) into[i] = _data[((start + i) & (Moments - 1)) * Mix.Tracks + track];
    }
}
