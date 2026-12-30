namespace DroneSynth.Core;

/// <summary>Several synth parts with one sound, so that notes can overlap: each keeps its own filter, envelope and length.</summary>
internal sealed class PolyLine
{
    public const int Most = 8;
    private readonly SynthLine[] _voices;
    private readonly int[] _key = new int[Most], _note = new int[Most]; // the key holding a voice down, or -1, and its lowest note
    private readonly int[] _ends = new int[Most], _late = new int[Most], _held = new int[Most]; // 64ths until a written note ends, and its full length
    private readonly long[] _age = new long[Most];
    private long _count;
    private float _gain = 1f;

    public PolyLine(float sampleRate)
    {
        _voices = [.. Enumerable.Range(0, Most).Select(_ => new SynthLine(sampleRate))];
        Array.Fill(_key, -1);
    }

    /// <summary>The voice that plays when there is only one.</summary>
    public SynthLine First => _voices[0];
    public ReadOnlySpan<SynthLine> Voices => _voices;

    /// <summary>Plays a written note, with its length in 64ths or 0 to let it fade. A slide moves the newest note instead of adding one.</summary>
    public void Play(ReadOnlySpan<int> notes, float velocity, bool slide, int length, int late)
    {
        int v = slide && Newest() is >= 0 and var newest ? newest : Free(notes[0]);
        Start(v, notes, velocity, slide, length > 0);
        (_ends[v], _late[v], _held[v]) = (length, late, length);
    }

    /// <summary>Plays a key until it is no longer among the held ones.</summary>
    public void Press(int key, ReadOnlySpan<int> notes, float velocity)
    {
        for (int i = 0; i < Most; i++) if (_ends[i] > 0 || _key[i] == key) LetGo(i, 0.25f); // your own playing takes the line over
        int v = Free(notes[0]);
        Start(v, notes, velocity, false, true);
        _key[v] = key;
    }

    /// <summary>Lets go of every key that isn't held any more.</summary>
    public void Keep(List<int> keys)
    {
        for (int i = 0; i < Most; i++) if (_key[i] >= 0 && !keys.Contains(_key[i])) LetGo(i, 0.25f);
    }

    /// <summary>Counts down the written notes on this third of a 64th. Longer ones fade more gently.</summary>
    public void Tick(int late, double ticksPerSecond)
    {
        for (int i = 0; i < Most; i++)
            if (_ends[i] > 0 && _late[i] == late && --_ends[i] == 0) _voices[i].Release(Math.Clamp((float)(_held[i] / ticksPerSecond) * 0.25f, 0.02f, 0.25f), true);
    }

    public void ReleaseAll(float seconds)
    {
        for (int i = 0; i < Most; i++) if (_ends[i] > 0 || _key[i] >= 0) LetGo(i, seconds);
    }

    public float Step()
    {
        float x = 0f, loud = 0f;
        foreach (var v in _voices) { x += v.Step(); loud += v.Amp; }
        // Many notes are about as loud as one; a single note is left as it is.
        _gain += ((loud > 1f ? 1f / MathF.Sqrt(loud) : 1f) - _gain) * 0.003f;
        return x * _gain;
    }

    public void Reset()
    {
        foreach (var v in _voices) v.Reset();
        Array.Fill(_key, -1);
        Array.Clear(_ends);
        _gain = 1f;
    }

    private void Start(int v, ReadOnlySpan<int> notes, float velocity, bool slide, bool held)
    {
        (_key[v], _ends[v], _note[v], _age[v]) = (-1, 0, notes[0], ++_count);
        _voices[v].Play(notes, velocity, slide, held);
    }

    private void LetGo(int v, float seconds)
    {
        (_key[v], _ends[v]) = (-1, 0);
        _voices[v].Release(seconds, true);
    }

    private int Newest()
    {
        int best = -1;
        for (int i = 0; i < Most; i++) if (_voices[i].Sounding && (best < 0 || _age[i] > _age[best])) best = i;
        return best;
    }

    /// <summary>The voice for a new note: the one already on that note, a silent one, the faintest that is fading, or else the oldest.</summary>
    private int Free(int note)
    {
        for (int i = 0; i < Most; i++) if (_voices[i].Sounding && _note[i] == note) return i;
        for (int i = 0; i < Most; i++) if (!_voices[i].Sounding) return i;
        int fading = -1, oldest = 0;
        for (int i = 0; i < Most; i++)
        {
            if (_key[i] < 0 && _ends[i] == 0 && (fading < 0 || _voices[i].Amp < _voices[fading].Amp)) fading = i;
            if (_age[i] < _age[oldest]) oldest = i;
        }
        return fading >= 0 ? fading : oldest;
    }
}
