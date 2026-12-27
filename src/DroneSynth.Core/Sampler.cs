namespace DroneSynth.Core;

/// <summary>A recorded sound: interleaved stereo.</summary>
public sealed record Sample(string Name, float[] Data, int Rate)
{
    public int Frames => Data.Length / 2;
}

/// <summary>Reads and writes WAV files.</summary>
public static class WavFile
{
    public const int LongestSeconds = 30;

    public static void Write(string path, Sample s)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = s.Data.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)2); w.Write(s.Rate); w.Write(s.Rate * 4); w.Write((short)4); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (float v in s.Data) w.Write((short)MathF.Round(Math.Clamp(v, -1f, 1f) * 32767f));
    }

    /// <summary>Reads 8, 16, 24 or 32 bit PCM or 32 bit float, keeping the first 30 seconds.</summary>
    public static Sample Read(string path, string name)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        long length = r.BaseStream.Length;
        if (length < 12 || !r.ReadBytes(4).AsSpan().SequenceEqual("RIFF"u8)) throw new InvalidDataException("not a WAV file");
        r.ReadInt32();
        if (!r.ReadBytes(4).AsSpan().SequenceEqual("WAVE"u8)) throw new InvalidDataException("not a WAV file");
        int format = 0, channels = 0, rate = 0, bits = 0;
        while (r.BaseStream.Position + 8 <= length)
        {
            var id = r.ReadBytes(4);
            long size = r.ReadUInt32(), next = r.BaseStream.Position + size + (size & 1);
            if (id.AsSpan().SequenceEqual("fmt "u8) && size >= 16)
            {
                format = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadUInt16(); bits = r.ReadUInt16();
                if (format == 0xFFFE && size >= 26) { r.ReadBytes(8); format = r.ReadUInt16(); } // extensible: the real format follows
            }
            else if (id.AsSpan().SequenceEqual("data"u8))
            {
                bool known = (format == 1 && bits is 8 or 16 or 24 or 32) || (format == 3 && bits == 32);
                if (!known || channels is < 1 or > 32 || rate is < 1000 or > 400000) throw new InvalidDataException("this kind of WAV isn't supported");
                int width = bits / 8;
                long frames = Math.Min(Math.Min(size, length - r.BaseStream.Position) / (width * channels), (long)rate * LongestSeconds);
                var raw = r.ReadBytes((int)(frames * width * channels));
                var data = new float[frames * 2];
                for (int i = 0; i < frames; i++)
                    for (int c = 0; c < 2; c++)
                    {
                        int at = (i * channels + Math.Min(c, channels - 1)) * width;
                        float v = (format, bits) switch
                        {
                            (3, _) => BitConverter.ToSingle(raw, at),
                            (_, 8) => (raw[at] - 128) / 128f,
                            (_, 16) => BitConverter.ToInt16(raw, at) / 32768f,
                            (_, 24) => ((raw[at] << 8 | raw[at + 1] << 16 | raw[at + 2] << 24) >> 8) / 8388608f,
                            _ => BitConverter.ToInt32(raw, at) / 2147483648f,
                        };
                        data[i * 2 + c] = float.IsFinite(v) ? Math.Clamp(v, -4f, 4f) : 0f;
                    }
                return new(name, data, rate);
            }
            r.BaseStream.Position = Math.Min(next, length);
        }
        throw new InvalidDataException("the file has no sound in it");
    }
}

/// <summary>Remembers the last seconds of output, so a bar that has just been heard can be turned into a sample.</summary>
public sealed class LoopGrabber
{
    private const int Rate = SynthEngine.SampleRate, Frames = Rate * 13; // two of the longest bars and a bit
    private readonly float[] _ring = new float[Frames * 2];
    private long _written, _barStart = -1, _barEnd = -1;

    internal long Position => Interlocked.Read(ref _written);

    internal void Write(ReadOnlySpan<float> stereo)
    {
        long at = _written;
        for (int i = 0; i < stereo.Length; i++) _ring[(int)((at * 2 + i) % _ring.Length)] = stereo[i];
        Interlocked.Exchange(ref _written, at + stereo.Length / 2);
    }

    /// <summary>A bar starts here.</summary>
    internal void MarkBar(long frame) { Interlocked.Exchange(ref _barStart, _barEnd); Interlocked.Exchange(ref _barEnd, frame); }
    internal void ClearBars() { Interlocked.Exchange(ref _barStart, -1); Interlocked.Exchange(ref _barEnd, -1); }

    /// <summary>The last whole bar, or the last four seconds when the groove isn't playing. Null if there is nothing to hear.</summary>
    public Sample? Take(string name)
    {
        long now = Position, from = Interlocked.Read(ref _barStart), to = Interlocked.Read(ref _barEnd);
        if (from < 0 || to <= from || to > now || now - from > Frames - Rate / 2) (from, to) = (Math.Max(0, now - Rate * 4), now);
        int n = (int)(to - from);
        if (n < Rate / 10) return null;
        var data = new float[n * 2];
        for (int i = 0; i < data.Length; i++) data[i] = _ring[(int)((from * 2 + i) % _ring.Length)];
        if (data.Max(MathF.Abs) < 0.002f) return null;
        for (int i = 0; i < 96; i++) // no clicks at the ends
            for (int c = 0; c < 2; c++) { data[i * 2 + c] *= i / 96f; data[(n - 1 - i) * 2 + c] *= i / 96f; }
        return new(name, data, Rate);
    }
}

/// <summary>Four sample players.</summary>
internal sealed class SamplePlayer(float sampleRate)
{
    private struct Voice
    {
        public Sample? Playing;
        public double At;
        public float Speed, Env, Fall, Level, Velocity, LastL, LastR, TailL, TailR;
        public int Age;
    }

    private readonly Voice[] _v = new Voice[Groove.SampleCount];
    private readonly Sample?[] _slots = new Sample?[Groove.SampleCount];
    private readonly float _tailFall = MathF.Exp(-1f / (0.002f * sampleRate));

    public void Load(int slot, Sample? s) => Volatile.Write(ref _slots[slot], s);

    public void Set(int slot, float level, float semitones, float decay)
    {
        ref var v = ref _v[slot];
        v.Level = level * level * 1.5f;
        v.Speed = MathF.Pow(2f, semitones / 12f);
        v.Fall = decay >= 0.995f ? 1f : MathF.Exp(-4.6f / (Params.Exp(decay, 0.05f, 12f) * sampleRate));
    }

    public void Trigger(int slot, float velocity)
    {
        ref var v = ref _v[slot];
        (v.TailL, v.TailR) = (v.LastL, v.LastR); // lets the previous hit fade instead of clicking off
        v.Playing = Volatile.Read(ref _slots[slot]);
        (v.At, v.Env, v.Velocity, v.Age) = (0, 1f, velocity, 0);
    }

    /// <summary>Fills in this sample's output of every slot.</summary>
    public void Step(Span<float> left, Span<float> right)
    {
        for (int i = 0; i < _v.Length; i++)
        {
            ref var v = ref _v[i];
            float l = 0f, r = 0f;
            if (v.Playing is { } s)
            {
                int n = (int)v.At;
                if (n + 1 >= s.Frames || v.Env < 1e-4f) v.Playing = null;
                else
                {
                    float f = (float)(v.At - n), g = v.Env * v.Level * v.Velocity * MathF.Min(1f, ++v.Age / 48f);
                    l = (s.Data[n * 2] * (1f - f) + s.Data[n * 2 + 2] * f) * g;
                    r = (s.Data[n * 2 + 1] * (1f - f) + s.Data[n * 2 + 3] * f) * g;
                    v.At += v.Speed * s.Rate / sampleRate;
                    v.Env *= v.Fall;
                }
            }
            v.TailL *= _tailFall; v.TailR *= _tailFall;
            v.LastL = l + v.TailL; v.LastR = r + v.TailR;
            left[i] = v.LastL; right[i] = v.LastR;
        }
    }

    public void Reset() => Array.Clear(_v);
}
