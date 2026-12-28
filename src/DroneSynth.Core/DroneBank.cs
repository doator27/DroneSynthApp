using System.Diagnostics;

namespace DroneSynth.Core;

/// <summary>
/// Plays the drones after the second. They are worked out a block at a time and added up before the costly last filter, which
/// they share, so each costs much less than the first two. When the device can't keep up, first the sound gets a little coarser
/// and then the last drones stop until there is room again.
/// </summary>
internal sealed class DroneBank(int sampleRate)
{
    private const int Over = 4, Every = 8, Longest = 32;

    private sealed class Voice(uint seed)
    {
        public Oscillator Osc;
        public StateFilter Filter;
        public Noise Noise = new(seed);
        public readonly float[] Now = new float[MoreDrone.Controls.Length]; // eased towards where they are set
        public WaveFade Shape;
        public double Lfo;
        public float Key, Locked, Drift, DriftTarget, Fade, Mid, Side; // the last two are the levels it had at the end of the last stretch
        public int DriftCount;
        public bool Started;
    }

    private readonly Voice?[] _voices = new Voice?[MoreDrone.Most];
    private volatile float[][] _set = [];
    private int _made;
    private readonly float[] _mid4 = new float[Longest * Over], _side4 = new float[Longest * Over];
    private readonly Decimator _midOut = new(), _sideOut = new();
    private float _midIn, _midDc, _sideIn, _sideDc;
    public readonly float[] Mid = new float[Longest], Side = new float[Longest];
    /// <summary>The sum of every drone's loudness, squared, for keeping the whole at a steady level.</summary>
    public float Power { get; private set; }
    public bool Active { get; private set; }
    private int _tail;
    private volatile bool _restart;

    // Easing out when the device is too slow
    public volatile bool Adapt;
    private volatile int _limit = MoreDrone.Most;
    private bool _coarse;
    private float _load;
    private long _calm, _patience = 5000;
    public float Load => _load;
    public int Sounding => Math.Min(_limit, _set.Length);

    /// <summary>Called by the interface. The voices are made here, never while playing.</summary>
    public void Set(IReadOnlyList<MoreDrone> drones)
    {
        int count = Math.Min(drones.Count, MoreDrone.Most);
        for (; _made < count; _made++) _voices[_made] = new((uint)(_made * 2654435 + 91357));
        var set = new float[count][];
        for (int i = 0; i < count; i++) set[i] = (float[])drones[i].Values.Clone();
        if (count < _set.Length || count < _limit) _limit = MoreDrone.Most; // fewer: try them all again
        _set = set;
    }

    public void RestartLfos() => _restart = true;

    /// <summary>Learns how long the last sound took to make compared to how long it lasts.</summary>
    public void Took(long ticks, int frames)
    {
        if (frames == 0) return;
        float load = (float)(ticks / (double)Stopwatch.Frequency * sampleRate / frames);
        _load += (load - _load) * Math.Min(1f, frames / (0.3f * sampleRate));
        if (!Adapt || _set.Length == 0) { _coarse = false; return; }
        long now = Environment.TickCount64;
        if (_load > 0.75f)
        {
            if (now - _calm < 400) return; // give the last step time to show
            if (!_coarse) _coarse = true;
            else if (Sounding > 1) { _limit = Math.Max(1, (int)(Sounding * Math.Min(5f / 6f, 0.7f / _load))); _patience = Math.Min(_patience * 2, 120_000); }
            _calm = now;
        }
        else if (_load > 0.5f) _calm = Math.Max(_calm, now - _patience + 1000);
        else if (now - _calm > _patience)
        {
            if (_limit < _set.Length) _limit += Math.Max(1, _limit / 12);
            else if (_load < 0.25f) _coarse = false;
            _calm = now;
        }
    }

    public readonly record struct Shared(float Pitch1, float Drift1, float Note, int Scale, int Root, float Glide, double LfoStep, double LfoPhase, bool Analog);

    /// <summary>Fills <see cref="Mid"/> and <see cref="Side"/> with the next samples.</summary>
    public void Render(int frames, in Shared s, Func<int, WaveTable?> table, Func<int, float[]> points)
    {
        var set = _set;
        int sounding = Math.Min(_limit, set.Length);
        bool any = false, restart = _restart;
        _restart = false;
        float power = 0f;
        Array.Clear(_mid4);
        Array.Clear(_side4);
        for (int i = 0; i < _made; i++)
        {
            var v = _voices[i]!;
            bool on = i < sounding;
            if (!on && v.Fade <= 0f) { v.Started = false; continue; }
            any = true;
            if (restart) v.Lfo = 0;
            for (int start = 0; start < frames; start += Every) Stretch(v, i < set.Length ? set[i] : null, on, start, Math.Min(Every, frames - start), s, table, points);
            power += (v.Mid * v.Mid + v.Side * v.Side);
        }
        Power = power;
        if (any) _tail = sampleRate; // until the last filters have run dry
        Active = any || _tail > 0;
        if (!Active) return;
        _tail -= frames;
        for (int f = 0; f < frames; f++)
        {
            for (int j = f * Over; j < f * Over + Over; j++) { _midOut.Push(_mid4[j]); _sideOut.Push(_side4[j]); }
            float m = _midOut.Read(), d = _sideOut.Read();
            // Without the constant part, as the first two
            _midDc = m - _midIn + 0.99935f * _midDc;
            _midIn = m;
            _sideDc = d - _sideIn + 0.99935f * _sideDc;
            _sideIn = d;
            (Mid[f], Side[f]) = (_midDc, _sideDc);
        }
    }

    private void Stretch(Voice v, float[]? set, bool on, int start, int samples, in Shared s, Func<int, WaveTable?> table, Func<int, float[]> points)
    {
        float[] now = v.Now;
        if (!v.Started)
        {
            set!.CopyTo(now, 0);
            v.Started = true;
            v.Mid = v.Side = 0f;
            v.Lfo = s.LfoPhase * MoreDrone.Ratio(now[(int)DroneControl.LfoRatio]) % 1;
            v.Key = 0f;
            v.Locked = float.NaN;
            v.Filter.Reset();
            v.Shape.From = v.Shape.To = table((int)now[(int)DroneControl.Wave]);
        }
        else if (set is not null)
        {
            float ease = 0.004f * samples;
            for (int c = 0; c < now.Length; c++)
            {
                float apart = set[c] - now[c];
                now[c] = apart is < 1e-6f and > -1e-6f || MoreDrone.Controls[c].Options is not null ? set[c] : now[c] + apart * ease;
            }
        }
        float V(DroneControl c) => now[(int)c];
        v.Fade = Math.Clamp(v.Fade + (on ? 1f : -1f) * samples / (0.06f * sampleRate), 0f, 1f);

        // Its own LFO, at a ratio of LFO I or a speed of its own
        v.Lfo += (V(DroneControl.LfoTiming) >= 0.5f ? Params.RateHz(V(DroneControl.LfoRate)) / sampleRate : s.LfoStep * MoreDrone.Ratio(V(DroneControl.LfoRatio))) * samples;
        v.Lfo -= Math.Floor(v.Lfo);
        int drawn = (int)V(DroneControl.LfoShape);
        float lfo = drawn > 0 ? Waves.At(points(drawn), (float)v.Lfo) : LfoWaves.Eval(1, (int)V(DroneControl.LfoWave), (float)v.Lfo);

        // Pitch. At a ratio it takes on everything drone I's own pitch does, drift too, so that the two stay in step.
        bool follow = V(DroneControl.Tuning) >= 0.5f;
        float octaves;
        if (follow) octaves = s.Pitch1 + MathF.Log2(MoreDrone.Ratio(V(DroneControl.Ratio))) + s.Drift1;
        else
        {
            float own = MathF.Log2(Params.PitchHz(V(DroneControl.Pitch)));
            float glide = 1f - MathF.Pow(1f - s.Glide, samples);
            if (s.Scale == 0)
            {
                v.Key += (s.Note - v.Key) * glide;
                v.Locked = own + v.Key;
            }
            else
            {
                float goal = Scales.Snap(MathF.Log2(Params.PitchHz(set is null ? V(DroneControl.Pitch) : set[(int)DroneControl.Pitch])) + s.Note, s.Scale, s.Root);
                v.Locked = float.IsNaN(v.Locked) ? goal : v.Locked + (goal - v.Locked) * glide;
            }
            octaves = v.Locked;
            if (s.Analog)
            {
                if ((v.DriftCount -= samples) <= 0) { v.DriftTarget = v.Noise.Next() * 0.004f; v.DriftCount = 60000; }
                v.Drift += (v.DriftTarget - v.Drift) * 0.00002f * samples;
                octaves += v.Drift;
            }
        }
        float tone = lfo * Params.Bipolar(V(DroneControl.ToneDepth));
        bool toShape = V(DroneControl.ToneTarget) >= 0.5f;
        if (!toShape) octaves += tone * 3.6f;
        float hz = Math.Clamp(MathF.Pow(2f, octaves), 0.5f, 20000f);

        bool coarse = _coarse;
        int over = coarse ? 1 : 2, steps = samples * over, hold = Over / over; // half as fine as the first two drones, which can't be heard at these pitches
        float dt = hz / (sampleRate * over), x = Math.Clamp(V(DroneControl.Shape) + (toShape ? tone : 0f), 0f, 1f), sub = V(DroneControl.SubMix);
        int below = V(DroneControl.SubOctave) >= 0.5f ? 2 : 1;
        v.Shape.Update(table((int)V(DroneControl.Wave)), samples / (0.02f * sampleRate));
        bool plain = v.Shape.Plain;
        int level = plain ? 0 : WaveTable.LevelFor(hz / sampleRate);

        float cut = Math.Clamp(Params.CutoffHz(V(DroneControl.Cutoff)) * MathF.Pow(2f, lfo * Params.Bipolar(V(DroneControl.CutoffDepth)) * 5f), 15f, coarse ? 16000f : 20000f);
        float g = Fast.Tan(MathF.PI * cut / (sampleRate * over)), r = V(DroneControl.Resonance), k = 1.45f * (1f - r) * (1f - r) - 0.08f * r * r * r * r;
        bool high = V(DroneControl.Filter) >= 0.5f, analog = s.Analog;

        float volume = V(DroneControl.Volume), clean = MathF.Min(volume / 0.8f, 1f), drive = volume > 0.8f ? 1f + (volume - 0.8f) * 20f : 1f;
        float gain = clean * clean * v.Fade * (1f - V(DroneControl.VolumeDepth) * (0.5f - 0.5f * lfo)), pan = V(DroneControl.Pan) * 2f - 1f;
        // Levels move in a straight line from the last stretch to this one, so nothing clicks.
        float mid = v.Mid, side = v.Side, midStep = (gain - mid) / steps, sideStep = (gain * pan - side) / steps;
        (v.Mid, v.Side) = (gain, gain * pan);

        var (osc, filter, noise) = (v.Osc, v.Filter, v.Noise);
        float hiss = analog ? 0.0015f : 1e-6f;
        int at = start * Over;
        for (int i = 0; i < steps; i++)
        {
            float y = (plain ? osc.Step(dt, x, 0.5f, sub, below, -1f) : osc.Step(dt, x, 0.5f, sub, below, -1f, v.Shape, level)) + noise.Next() * hiss;
            if (analog) y = 1.3f * Fast.Tanh(y / 1.3f);
            y = filter.Step(y, g, k, high, analog);
            if (drive > 1f) y += (Fast.Tanh(y * drive) - y) * Fast.Min(1f, (drive - 1f) * 1.5f);
            mid += midStep;
            side += sideStep;
            float m = y * mid, d = y * side;
            for (int h = 0; h < hold; h++) { _mid4[at] += m; _side4[at++] += d; }
        }
        (v.Osc, v.Filter, v.Noise) = (osc, filter, noise);
    }

    public void Recover()
    {
        foreach (var v in _voices) v?.Filter.Reset();
        for (int i = 0; i < 64; i++) { _midOut.Push(0); _sideOut.Push(0); }
        _midIn = _midDc = _sideIn = _sideDc = 0f;
    }
}
