using System.Buffers.Binary;

namespace DroneSynth.Core;

/// <summary>A recorded sound: interleaved stereo. The name has its pack in front, as in "Dusty Drums/Kick 01".</summary>
public sealed record Sample(string Name, float[] Data, int Rate)
{
    public int Frames => Data.Length / 2;
    public float Seconds => Frames / (float)Rate;
    /// <summary>The MIDI note it was recorded at, if the file tells. Only sure when it was set in this app; many programs just write middle C.</summary>
    public int? Root { get; init; }
    public bool RootSure { get; init; }
    /// <summary>The part, in frames, that goes round while a note is held.</summary>
    public int LoopStart { get; init; }
    public int LoopEnd { get; init; }
    public bool Loops => LoopEnd > LoopStart;
    /// <summary>The file goes on for longer than is used.</summary>
    public bool Cut { get; init; }
    public float Peak { get { float p = 0; foreach (float v in Data) p = MathF.Max(p, MathF.Abs(v)); return p; } }
}

/// <summary>Reads WAV and AIFF files, and writes WAV.</summary>
public static class WavFile
{
    public const int LongestSeconds = 30;
    private const uint Mine = 0x44526E53; // says that the note was set here

    /// <summary>24 bits, with the note and the loop where other samplers look for them too.</summary>
    public static void Write(string path, Sample s)
    {
        using var w = new BinaryWriter(File.Create(path));
        bool notes = s.Root is not null || s.Loops;
        int bytes = s.Data.Length * 3, extra = notes ? 8 + 36 + (s.Loops ? 24 : 0) : 0;
        w.Write("RIFF"u8); w.Write(36 + bytes + extra); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)2); w.Write(s.Rate); w.Write(s.Rate * 6); w.Write((short)6); w.Write((short)24);
        w.Write("data"u8); w.Write(bytes);
        foreach (float v in s.Data)
        {
            int n = (int)MathF.Round(Math.Clamp(v, -1f, 1f) * 8388607f);
            w.Write((byte)n); w.Write((byte)(n >> 8)); w.Write((byte)(n >> 16));
        }
        if (!notes) return;
        w.Write("smpl"u8); w.Write(extra - 8);
        w.Write(s.RootSure ? Mine : 0); w.Write(0); w.Write((int)(1e9 / s.Rate)); w.Write(s.Root ?? 60); w.Write(0); w.Write(0); w.Write(0); w.Write(s.Loops ? 1 : 0); w.Write(0);
        if (s.Loops) { w.Write(0); w.Write(0); w.Write(s.LoopStart); w.Write(s.LoopEnd - 1); w.Write(0); w.Write(0); }
    }

    /// <summary>Reads 8 to 32 bit whole numbers or 32 and 64 bit float, keeping the first 30 seconds.</summary>
    public static Sample Read(string path, string name)
    {
        using var file = File.OpenRead(path);
        return Read(file, name);
    }

    public static Sample Read(Stream from, string name)
    {
        using var r = new BinaryReader(from);
        long length = from.Length;
        var kind = length < 12 ? [] : r.ReadBytes(12);
        if (kind.AsSpan(0, Math.Min(4, kind.Length)).SequenceEqual("FORM"u8)) return ReadAiff(r, name, length, kind.AsSpan(8).SequenceEqual("AIFC"u8));
        if (kind.Length < 12 || !kind.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !kind.AsSpan(8).SequenceEqual("WAVE"u8)) throw new InvalidDataException("not a WAV file");
        int format = 0, channels = 0, rate = 0, bits = 0, root = 0, loopFrom = 0, loopTo = 0;
        long data = -1, bytes = 0;
        bool mine = false;
        while (from.Position + 8 <= length)
        {
            var id = r.ReadBytes(4);
            long size = r.ReadUInt32(), at = from.Position, next = at + size + (size & 1);
            if (id.AsSpan().SequenceEqual("fmt "u8) && size >= 16 && at + 16 <= length)
            {
                format = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadUInt16(); bits = r.ReadUInt16();
                if (format == 0xFFFE && size >= 26 && at + 26 <= length) { r.ReadBytes(8); format = r.ReadUInt16(); } // extensible: the real format follows
            }
            else if (id.AsSpan().SequenceEqual("data"u8) && data < 0) (data, bytes) = (at, Math.Min(size, length - at));
            else if (id.AsSpan().SequenceEqual("smpl"u8) && size >= 36 && at + 36 <= length)
            {
                mine = r.ReadUInt32() == Mine;
                r.ReadBytes(8);
                root = r.ReadInt32();
                r.ReadBytes(12);
                int loops = r.ReadInt32();
                r.ReadInt32();
                if (loops > 0 && size >= 60 && at + 60 <= length) { r.ReadBytes(8); (loopFrom, loopTo) = (r.ReadInt32(), r.ReadInt32()); }
            }
            from.Position = Math.Min(next, length);
        }
        if (data < 0) throw new InvalidDataException("the file has no sound in it");
        if (!((format == 1 && bits is 8 or 16 or 24 or 32) || (format == 3 && bits is 32 or 64))) throw new InvalidDataException("this kind of WAV isn't supported");
        from.Position = data;
        var s = Frames(r, name, bytes, channels, rate, bits, format == 3, false, bits == 8);
        if (loopFrom >= 0 && loopTo > loopFrom && loopTo < s.Frames) s = s with { LoopStart = loopFrom, LoopEnd = loopTo + 1 };
        return root is > 0 and < 128 ? s with { Root = root, RootSure = mine } : s;
    }

    private static Sample ReadAiff(BinaryReader r, string name, long length, bool packed)
    {
        uint Big() => BinaryPrimitives.ReadUInt32BigEndian(r.ReadBytes(4));
        ushort Short() => BinaryPrimitives.ReadUInt16BigEndian(r.ReadBytes(2));
        int channels = 0, rate = 0, bits = 0, root = 0;
        long data = -1, bytes = 0;
        bool real = false, small = false;
        var from = r.BaseStream;
        while (from.Position + 8 <= length)
        {
            var id = r.ReadBytes(4);
            long size = Big(), at = from.Position, next = at + size + (size & 1);
            if (id.AsSpan().SequenceEqual("COMM"u8) && size >= 18 && at + 18 <= length)
            {
                channels = Short(); Big(); bits = Short();
                int power = Short() & 0x7FFF; // an 80 bit number
                double hz = Big() * Math.Pow(2, power - 16383 - 31);
                rate = hz is >= 1 and < 1e6 ? (int)Math.Round(hz) : 0;
                Big();
                if (packed && size >= 22 && at + 22 <= length)
                {
                    var how = r.ReadBytes(4);
                    small = how.AsSpan().SequenceEqual("sowt"u8);
                    real = how.AsSpan().SequenceEqual("fl32"u8) || how.AsSpan().SequenceEqual("FL32"u8);
                    if (!small && !real && !how.AsSpan().SequenceEqual("NONE"u8)) throw new InvalidDataException("this kind of AIFF isn't supported");
                }
            }
            else if (id.AsSpan().SequenceEqual("SSND"u8) && size >= 8 && at + 8 <= length) { long skip = Big(); Big(); (data, bytes) = (at + 8 + skip, Math.Min(size - 8 - skip, length - at - 8 - skip)); }
            else if (id.AsSpan().SequenceEqual("INST"u8) && size >= 20 && at < length) root = r.ReadByte();
            from.Position = Math.Min(next, length);
        }
        if (data < 0 || bytes < 0) throw new InvalidDataException("the file has no sound in it");
        if (bits is not (8 or 16 or 24 or 32)) throw new InvalidDataException("this kind of AIFF isn't supported");
        from.Position = data;
        var s = Frames(r, name, bytes, channels, rate, bits, real, !small, false);
        return root is > 0 and < 128 ? s with { Root = root } : s;
    }

    private static Sample Frames(BinaryReader r, string name, long bytes, int channels, int rate, int bits, bool real, bool big, bool shifted)
    {
        if (channels is < 1 or > 32 || rate is < 1000 or > 400000) throw new InvalidDataException("this kind of sound isn't supported");
        int width = bits / 8;
        long there = bytes / (width * channels), frames = Math.Min(there, (long)rate * LongestSeconds);
        var raw = r.ReadBytes((int)(frames * width * channels));
        frames = raw.Length / (width * channels);
        if (frames == 0) throw new InvalidDataException("the file has no sound in it");
        if (big) for (int i = 0; i + width <= raw.Length; i += width) raw.AsSpan(i, width).Reverse();
        var data = new float[frames * 2];
        for (int i = 0; i < frames; i++)
            for (int c = 0; c < 2; c++)
            {
                int at = (i * channels + Math.Min(c, channels - 1)) * width;
                float v = (real, bits) switch
                {
                    (true, 64) => (float)BitConverter.ToDouble(raw, at),
                    (true, _) => BitConverter.ToSingle(raw, at),
                    (_, 8) => shifted ? (raw[at] - 128) / 128f : (sbyte)raw[at] / 128f,
                    (_, 16) => BitConverter.ToInt16(raw, at) / 32768f,
                    (_, 24) => ((raw[at] << 8 | raw[at + 1] << 16 | raw[at + 2] << 24) >> 8) / 8388608f,
                    _ => BitConverter.ToInt32(raw, at) / 2147483648f,
                };
                data[i * 2 + c] = float.IsFinite(v) ? Math.Clamp(v, -4f, 4f) : 0f;
            }
        return new(name, data, rate) { Cut = there > frames };
    }
}

/// <summary>What the microphone hears, up to 30 seconds. It isn't played, so a phone's speaker can't start to howl.</summary>
public sealed class MicTake
{
    private readonly float[] _data = new float[SynthEngine.SampleRate * WavFile.LongestSeconds];
    private volatile int _count;
    private float _level;
    /// <summary>How loud it is just now.</summary>
    public float Level => _level;
    public float Seconds => _count / (float)SynthEngine.SampleRate;
    public bool Full => _count == _data.Length;

    internal void Write(ReadOnlySpan<float> mono)
    {
        int n = Math.Min(mono.Length, _data.Length - _count);
        mono[..n].CopyTo(_data.AsSpan(_count));
        float loud = _level * 0.9f;
        foreach (float v in mono) loud = MathF.Max(loud, MathF.Abs(v));
        _level = loud;
        _count += n;
    }

    /// <summary>Null when nothing was heard.</summary>
    public Sample? Finish(string name)
    {
        int n = _count;
        if (n < SynthEngine.SampleRate / 20) return null;
        var s = new Sample(name, new float[n * 2], SynthEngine.SampleRate);
        for (int i = 0; i < n; i++) s.Data[i * 2] = s.Data[i * 2 + 1] = _data[i];
        return s.Peak < 1e-4f ? null : s;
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

/// <summary>Plays samples from beginning to end, one at a time in each slot.</summary>
internal sealed class SamplePlayer(float sampleRate, int count)
{
    private struct Voice
    {
        public Sample? Playing;
        public double At;
        public float Speed, Env, Fall, Level, Velocity, LastL, LastR, TailL, TailR;
        public int Age;
    }

    private readonly Voice[] _v = new Voice[count];
    private readonly Sample?[] _slots = new Sample?[count];
    private readonly float _tailFall = MathF.Exp(-1f / (0.002f * sampleRate));

    public void Load(int slot, Sample? s) => Volatile.Write(ref _slots[slot], s);

    public bool Has(int slot) => Volatile.Read(ref _slots[slot]) is not null;

    /// <summary>Fades it away at once.</summary>
    public void Stop(int slot)
    {
        ref var v = ref _v[slot];
        if (v.Playing is null) return;
        (v.TailL, v.TailR, v.Playing) = (v.LastL, v.LastR, null);
    }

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
