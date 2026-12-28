using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DroneSynth.Core;

/// <summary>Small fast random source for noise and drift.</summary>
internal struct Noise(uint seed)
{
    private uint _s = seed | 1;
    public float Next()
    {
        _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5;
        return (int)_s * (1f / 2147483648f);
    }
}

/// <summary>3340-style oscillator with square/triangle/saw crossfade and a divided-down square sub.</summary>
internal struct Oscillator
{
    private float _phase;
    private int _cycles;
    /// <summary>When the last step wrapped: how much of the step was left (0..1), otherwise -1.</summary>
    public float WrapFraction;

    /// <param name="dt">Frequency / sample rate.</param>
    /// <param name="xwave">0 square, 0.5 triangle, 1 saw.</param>
    /// <param name="width">Pulse width 0.05..0.95.</param>
    /// <param name="syncFraction">Hard sync position within this step, or -1.</param>
    public float Step(float dt, float xwave, float width, float mix, int subOctaves, float syncFraction)
    {
        Advance(dt, syncFraction);
        float p = _phase, main = Own(p, dt, xwave, width);
        return mix <= 0f ? main : WithSub(main, p, dt, mix, subOctaves);
    }

    /// <summary>The same with any shape in place of its own wave, or part way from one to another. <paramref name="xwave"/> then goes from a sine to the whole shape.</summary>
    public float Step(float dt, float xwave, float width, float mix, int subOctaves, float syncFraction, in WaveFade fade, int level)
    {
        Advance(dt, syncFraction);
        float p = _phase, main = Shaped(p, dt, xwave, width, fade.From, level);
        if (!ReferenceEquals(fade.From, fade.To)) main += (Shaped(p, dt, xwave, width, fade.To, level) - main) * fade.Mix;
        return mix <= 0f ? main : WithSub(main, p, dt, mix, subOctaves);
    }

    private static float Shaped(float p, float dt, float xwave, float width, WaveTable? table, int level)
    {
        if (table is null) return Own(p, dt, xwave, width);
        if (width != 0.5f) p = p < width ? p / width * 0.5f : 0.5f + (p - width) / (1f - width) * 0.5f; // leans the shape to one side
        float x = WaveTable.Read(table[level], p);
        return xwave >= 1f ? x : x * xwave + WaveTable.Read(WaveTable.Sine, p) * 0.9f * (1f - xwave);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Advance(float dt, float syncFraction)
    {
        _phase += dt;
        WrapFraction = -1f;
        if (_phase >= 1f)
        {
            _phase -= 1f;
            _cycles = (_cycles + 1) & 3;
            WrapFraction = Math.Clamp(_phase / dt, 0f, 1f);
        }
        if (syncFraction >= 0f)
        {
            _phase = syncFraction * dt;
            _cycles = (_cycles + 1) & 3;
        }

    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Own(float p, float dt, float xwave, float width)
    {
        if (xwave < 0.5f)
        {
            float b = xwave * 2f;
            return Pulse(p, dt, width) * 0.8f * (1f - b) + Tri(p) * b;
        }
        float c = xwave * 2f - 1f;
        return Tri(p) * (1f - c) + Saw(p, dt) * c;
    }

    private readonly float WithSub(float main, float p, float dt, float mix, int subOctaves)
    {
        int div = 1 << subOctaves;
        float sub = Pulse(((_cycles & (div - 1)) + p) / div, dt / div, 0.5f) * 0.8f;
        return main * (1f - mix) + sub * mix;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Tri(float p) => 1f - 4f * Fast.Abs(p - 0.5f);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Saw(float p, float dt) => 2f * p - 1f - Blep(p, dt);
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Pulse(float p, float dt, float w)
    {
        float q = p - w;
        if (q < 0f) q += 1f;
        return (p < w ? 1f : -1f) + Blep(p, dt) - Blep(q, dt);
    }

    /// <summary>Polynomial band-limited step: rounds off the jump at phase 0 to reduce aliasing.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Blep(float t, float dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1f; }
        if (t > 1f - dt) { t = (t - 1f) / dt; return t * t + t + t + 1f; }
        return 0f;
    }
}

/// <summary>3320-style 12 dB/oct state variable filter. Level-dependent damping bounds its self-oscillation.</summary>
internal struct StateFilter
{
    private float _s1, _s2;

    public float Step(float x, float g, float k, bool highPass, bool saturate)
    {
        // Damping rises with band-pass level, so negative damping settles into a steady sine.
        float damp = k + (saturate ? 0.2f : 0.12f) * Fast.Min(_s1 * _s1, 100f);
        float hp = (x - (damp + g) * _s1 - _s2) / (1f + g * (g + damp));
        float v1 = g * hp, bp = v1 + _s1;
        _s1 = bp + v1;
        float v2 = g * bp, lp = v2 + _s2;
        _s2 = lp + v2;
        if (saturate) { _s1 = Soft(_s1); _s2 = Soft(_s2); }
        return highPass ? hp : lp;
    }

    /// <summary>Untouched up to 1.5, then bends to a ceiling of 3. Starting lower would drain the resonance.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Soft(float v)
    {
        float a = Fast.Abs(v);
        return a <= 1.5f ? v : MathF.CopySign(1.5f + 1.5f * Fast.Tanh((a - 1.5f) / 1.5f), v);
    }
    public void Reset() => _s1 = _s2 = 0f;
}

/// <summary>Low-pass FIR that turns 4x oversampled audio back into normal rate.</summary>
internal sealed class Decimator
{
    private const int Taps = 64;
    private static readonly float[] Kernel = MakeKernel();
    private readonly float[] _buf = new float[Taps * 2];
    private int _pos;

    public void Push(float x)
    {
        _buf[_pos] = _buf[_pos + Taps] = x;
        _pos = (_pos + 1) % Taps;
    }

    public float Read()
    {
        ref float a = ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_buf), _pos);
        ref float k = ref MemoryMarshal.GetArrayDataReference(Kernel);
        // The kernel is the same from both ends. Plain sums: on phones these are far quicker than vectors.
        float even = 0f, odd = 0f;
        for (int i = 0, j = Taps - 1; i < Taps / 2; i += 4, j -= 4)
        {
            even += (Unsafe.Add(ref a, i) + Unsafe.Add(ref a, j)) * Unsafe.Add(ref k, i) + (Unsafe.Add(ref a, i + 1) + Unsafe.Add(ref a, j - 1)) * Unsafe.Add(ref k, i + 1);
            odd += (Unsafe.Add(ref a, i + 2) + Unsafe.Add(ref a, j - 2)) * Unsafe.Add(ref k, i + 2) + (Unsafe.Add(ref a, i + 3) + Unsafe.Add(ref a, j - 3)) * Unsafe.Add(ref k, i + 3);
        }
        return even + odd;
    }

    private static float[] MakeKernel()
    {
        const double fc = 20000.0 / 192000.0;
        var k = new float[Taps];
        double total = 0;
        var d = new double[Taps];
        for (int i = 0; i < Taps; i++)
        {
            double n = i - (Taps - 1) / 2.0;
            double sinc = Math.Sin(2 * Math.PI * fc * n) / (Math.PI * n);
            double win = 0.42 - 0.5 * Math.Cos(2 * Math.PI * i / (Taps - 1)) + 0.08 * Math.Cos(4 * Math.PI * i / (Taps - 1));
            total += d[i] = sinc * win;
        }
        for (int i = 0; i < Taps; i++) k[i] = (float)(d[i] / total);
        return k;
    }
}

/// <summary>PT2399-style echo: soft-clipped feedback, darker and noisier at long times in analog mode.</summary>
internal sealed class Delay(float sampleRate)
{
    private readonly float[] _buf = new float[1 << 16];
    private int _w;
    private float _time = 0.2f * sampleRate, _lp1, _lp2, _hp, _env;
    private Noise _noise = new(77123);

    public float Step(float x, float seconds, float repeats, bool analog)
    {
        // Slew the time so knob moves bend the pitch like tape instead of clicking.
        float target = Math.Clamp(seconds, 0.03f, 0.9f) * sampleRate;
        _time += (target - _time) * 0.0008f;

        float pos = _w - _time;
        int i = (int)MathF.Floor(pos);
        float f = pos - i;
        int m = _buf.Length - 1;
        float a = _buf[(i - 1) & m], b = _buf[i & m], c = _buf[(i + 1) & m], d = _buf[(i + 2) & m];
        float c1 = 0.5f * (c - a), c2 = a - 2.5f * b + 2f * c - 0.5f * d, c3 = 0.5f * (d - a) + 1.5f * (b - c);
        float y = ((c3 * f + c2) * f + c1) * f + b;

        float cut = analog ? Math.Clamp(1300f / (_time / sampleRate + 0.12f), 1800f, 6500f) : 13000f;
        float coef = 1f - MathF.Exp(-2f * MathF.PI * cut / sampleRate);
        if (analog)
        {
            // The chip's coarse converter: noise that follows the signal level.
            _env += (Fast.Abs(y) - _env) * 0.002f;
            y += _noise.Next() * (_env * 0.02f + 0.0004f);
        }
        _lp1 += (y - _lp1) * coef;
        _lp2 += (_lp1 - _lp2) * coef;
        y = _lp2;

        float fb = repeats * 1.12f;
        float input = x + y * fb + 1e-12f;
        _hp += (input - _hp) * 0.0015f; // keeps DC out of the loop
        _buf[_w] = 1.6f * Fast.Tanh((input - _hp) / 1.6f);
        _w = (_w + 1) & m;
        return y;
    }

    public void Reset() { Array.Clear(_buf); _lp1 = _lp2 = _hp = _env = 0; }
}

/// <summary>Eight algorithms in the AL3201 style, built on an 8-line feedback delay network.</summary>
public sealed class Reverb
{
    public static readonly string[] Names = ["ROOM 1", "ROOM 2", "ROOM 3", "PLATE 1", "PLATE 2", "HALL 1", "HALL 2", "CH/HALL"];

    /// <summary>Size, decay time (spec: 500-2000 ms), damping cutoff, pre-delay and chorus depth.</summary>
    internal readonly record struct Algo(float Size, float Rt60, float DampHz, float PreMs, float ChorusMs);
    internal static readonly Algo[] Algos =
    [
        new(0.35f, 0.50f, 11000, 2, 0.05f),   // very short and bright
        new(0.45f, 0.65f, 7000, 5, 0.05f),    // short and medium bright
        new(0.55f, 0.80f, 3200, 8, 0.05f),    // short and warm
        new(0.60f, 1.20f, 7500, 0, 0.12f),    // medium long and medium bright
        new(0.75f, 1.60f, 7500, 0, 0.15f),    // long and medium bright
        new(1.30f, 2.00f, 6000, 20, 0.20f),   // longest and medium bright
        new(1.40f, 2.00f, 2600, 25, 0.20f),   // longest and warmest
        new(1.40f, 2.00f, 3500, 15, 1.80f),   // bright chorus, longest warm tail
    ];

    private static readonly float[] BaseMs = [29.7f, 37.1f, 41.1f, 43.7f, 53.3f, 59.9f, 67.1f, 73.9f];
    private const int Size = 8192, Mask = Size - 1;
    private readonly float _sr;
    private readonly float[] _lines = new float[8 * Size]; // eight delays, one after another
    private readonly float[] _far = new float[8], _farStep = new float[8]; // how far back each is read, and how that moves
    private readonly float[] _damp = new float[8], _gain = new float[8], _len = new float[8], _y = new float[8];
    private readonly float[] _pre = new float[Size];
    private readonly float[][] _ap = [new float[1024], new float[1024], new float[1024]];
    private static readonly int[] ApLen = [241, 443, 677];
    private int _w, _algo = -1, _preLen;
    private float _coef, _fade = 1f;

    public Reverb(float sampleRate)
    {
        _sr = sampleRate;
    }

    private void Select(int algo)
    {
        _algo = algo;
        var a = Algos[algo];
        for (int i = 0; i < 8; i++)
        {
            _len[i] = MathF.Min(BaseMs[i] * a.Size * 0.001f * _sr, Size - 200);
            _gain[i] = MathF.Pow(10f, -3f * _len[i] / (_sr * a.Rt60));
        }
        _coef = 1f - MathF.Exp(-2f * MathF.PI * a.DampHz / _sr);
        _preLen = (int)(a.PreMs * 0.001f * _sr);
    }

    public (float L, float R) Step(float x, int algo)
    {
        // Fade the tail out before switching algorithm, so changing it doesn't click.
        if (algo != _algo)
        {
            _fade -= 0.002f;
            if (_algo < 0 || _fade <= 0f) { Clear(); Select(algo); _fade = 0f; }
        }
        else if (_fade < 1f) _fade = MathF.Min(1f, _fade + 0.002f);

        x += 1e-12f;
        _pre[_w & Mask] = x;
        x = _pre[(_w - _preLen) & Mask];
        for (int i = 0; i < 3; i++)
        {
            var b = _ap[i];
            float d = b[(_w - ApLen[i]) & 1023];
            float v = x - 0.6f * d;
            b[_w & 1023] = v;
            x = d + 0.6f * v;
        }

        if ((_w & 15) == 0 || _fade < 1f) Chorus();
        // Phones check every place in an array, so this goes past the checks. The masks and the loop keep it inside.
        ref float lines = ref MemoryMarshal.GetArrayDataReference(_lines), damp = ref MemoryMarshal.GetArrayDataReference(_damp),
            gain = ref MemoryMarshal.GetArrayDataReference(_gain), far = ref MemoryMarshal.GetArrayDataReference(_far),
            step = ref MemoryMarshal.GetArrayDataReference(_farStep), y = ref MemoryMarshal.GetArrayDataReference(_y);
        float sum = 0f;
        for (int i = 0, line = 0; i < 8; i++, line += Size)
        {
            float back = Unsafe.Add(ref far, i) += Unsafe.Add(ref step, i);
            int n = (int)back;
            float f = back - n;
            float s = Unsafe.Add(ref lines, line + ((_w - n) & Mask)) * (1f - f) + Unsafe.Add(ref lines, line + ((_w - n - 1) & Mask)) * f;
            float d = Unsafe.Add(ref damp, i);
            Unsafe.Add(ref damp, i) = d += (s - d) * _coef;
            sum += Unsafe.Add(ref y, i) = d * Unsafe.Add(ref gain, i);
        }
        sum *= 0.25f; // Householder matrix: lossless mixing between the lines
        float half = x * 0.5f;
        for (int i = 0, at = _w & Mask; i < 8; i++, at += Size) { Unsafe.Add(ref lines, at) = half + Unsafe.Add(ref y, i) - sum; half = -half; }
        _w++;
        float y1 = _y[1], y2 = _y[2], y45 = _y[4] - _y[5];
        float l = _y[0] - y1 + y2 - _y[3] + 0.5f * y45;
        float r = y45 + _y[6] - _y[7] + 0.5f * (y1 - y2);
        return (l * _fade * 0.8f, r * _fade * 0.8f);
    }

    /// <summary>Works out where the slowly moving delays are read for the next samples.</summary>
    private void Chorus()
    {
        const int ahead = 16;
        float depth = Algos[_algo].ChorusMs * 0.001f * _sr, now = (float)((uint)_w * (0.6 / _sr) % 1.0);
        float then = now + ahead * 0.6f / _sr;
        for (int i = 0; i < 8; i++)
        {
            float from = Back(i, now, depth), to = Back(i, then, depth);
            (_far[i], _farStep[i]) = (from, (to - from) / ahead);
        }
    }

    private float Back(int i, float lfo, float depth)
    {
        float ph = lfo + i * 0.125f;
        ph -= MathF.Floor(ph);
        return _len[i] + depth * (1f + (1f - 4f * MathF.Abs(ph - 0.5f)));
    }

    public void Clear()
    {
        Array.Clear(_lines);
        foreach (var a in _ap) Array.Clear(a);
        Array.Clear(_pre);
        Array.Clear(_damp);
    }
}

/// <summary>Slow random wandering for hands-off drones.</summary>
public sealed class Evolver
{
    /// <summary>Controls that wander, and how far (in knob travel) at full amount.</summary>
    private static readonly (ParamId Id, float Range)[] Targets =
    [
        (ParamId.XWave1, 0.5f), (ParamId.XWave2, 0.5f), (ParamId.OscMix1, 0.35f), (ParamId.OscMix2, 0.35f),
        (ParamId.Cutoff1, 0.25f), (ParamId.Cutoff2, 0.25f), (ParamId.Reso1, 0.25f), (ParamId.Reso2, 0.25f),
        (ParamId.Pitch1, 0.003f), (ParamId.Pitch2, 0.003f), (ParamId.LfoRate, 0.15f),
        (ParamId.OscDepth1, 0.04f), (ParamId.OscDepth2, 0.04f), (ParamId.CutDepth1, 0.2f), (ParamId.CutDepth2, 0.2f),
        (ParamId.DelayTime, 0.25f), (ParamId.DelayRepeats, 0.25f), (ParamId.DelayMix, 0.25f), (ParamId.ReverbMix, 0.25f),
    ];

    private readonly float[] _from = new float[Targets.Length], _to = new float[Targets.Length], _t = new float[Targets.Length];
    private Noise _rng;

    public Evolver(uint seed)
    {
        _rng = new Noise(seed);
        for (int i = 0; i < Targets.Length; i++) { _to[i] = _rng.Next(); _t[i] = (_rng.Next() + 1f) / 2f; }
    }

    /// <summary>Seconds per movement: 60 down to 1.</summary>
    public static float Period(float speed) => 60f * MathF.Pow(1f / 60f, speed);

    /// <summary>Copies the panel values to <paramref name="effective"/> with the wander added.</summary>
    public void Apply(float[] target, float[] effective, float dt)
    {
        Array.Copy(target, effective, target.Length);
        float amount = target[(int)ParamId.Evolve];
        if (amount <= 0f) return;
        float step = dt / Period(target[(int)ParamId.EvolveSpeed]);
        for (int i = 0; i < Targets.Length; i++)
        {
            _t[i] += step * (0.7f + 0.05f * (i % 13)); // slightly different speeds, so moves never line up
            if (_t[i] >= 1f) { _t[i] -= 1f; _from[i] = _to[i]; _to[i] = _rng.Next(); }
            float s = _t[i] * _t[i] * (3f - 2f * _t[i]);
            int id = (int)Targets[i].Id;
            float v = target[id] + (_from[i] + (_to[i] - _from[i]) * s) * Targets[i].Range * amount;
            effective[id] = Math.Clamp(v, 0f, 1f);
        }
        // LFO II's own speed wanders along with LFO I's.
        int one = (int)ParamId.LfoRate, two = (int)ParamId.LfoRate2;
        effective[two] = Math.Clamp(target[two] + effective[one] - target[one], 0f, 1f);
    }
}
