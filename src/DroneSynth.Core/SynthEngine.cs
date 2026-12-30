namespace DroneSynth.Core;

/// <summary>
/// The synthesizer. The UI thread writes controls with <see cref="Load"/>/<see cref="SetParam"/>/<see cref="SetCables"/>;
/// the audio thread calls <see cref="Process"/>. Neither side locks. Patch signals are in volts, as on the hardware.
/// </summary>
public sealed class SynthEngine
{
    public const int SampleRate = 48000;
    private const int Over = 4, ControlBlock = 32;
    private const float OscVolts = 3.25f, LfoVolts = 3.6f; // 6.5 Vpp drone out, 7.2 Vpp LFO out

    private sealed class Voice(uint seed)
    {
        public Oscillator Osc;
        public StateFilter Filter;
        public readonly Decimator Decimator = new();
        public Noise Noise = new(seed);
        public float Drift, DriftTarget, DcIn, DcOut;
        public int DriftCount;
        /// <summary>Glided note offset (scale lock off) and glided locked pitch (on), in octaves.</summary>
        public float Key, Locked;
        public float LockTarget;
        // Per-sample settings used by the oversampled loop
        public float Dt, X, Width, Mix, G, K, Gain, Drive;
        public int Sub;
        public bool HighPass;
        public WaveFade Shape;
        public int Level;
        /// <summary>A sample in place of the oscillator. The sub oscillator still goes along.</summary>
        public Tuned? Source, Playing;
        public double At, Move;
        public float Now;
        public float On = 1f;
        public float Fade = 1f; // from one to the other
    }

    private readonly float[] _set = Params.Defaults(); // as the user has them
    private readonly float[] _target = Params.Defaults(); // as they sound: endless music lays its own over them
    private readonly float[] _smooth = Params.Defaults();
    /// <summary>Control values including evolve movement, for display.</summary>
    public float[] Effective { get; } = Params.Defaults();
    private volatile Cable[] _cables = [];
    private volatile float _keyVolts;
    private readonly Voice[] _voices = [new(1234567), new(7654321)];
    // The second set is only used while the drones are in different mixer groups, and a while after for its tail.
    private readonly Delay[] _delay = [new(SampleRate), new(SampleRate)];
    private readonly Reverb[] _reverb = [new(SampleRate), new(SampleRate)];
    private float _thin;
    private int _thinned;
    private const int Tail = SampleRate * 10;
    private int _tail;
    /// <summary>The drum machine and synth lines.</summary>
    public GrooveEngine Groove { get; }
    /// <summary>Music that makes itself up.</summary>
    public Endless Endless { get; }
    public SynthEngine(int? seed = null)
    {
        Groove = new(Endless = new(seed), Listening) { Table = Table };
        (ScopeLeft, ScopeRight, Scope1, Scope2) = (new(Listening), new(Listening), new(Listening), new(Listening));
    }
    /// <summary>The last seconds of output, for the sampler's GRAB.</summary>
    public LoopGrabber Grabber { get; } = new();
    private int _bar = -1;
    private readonly Evolver _evolver = new((uint)Environment.TickCount | 1);
    private readonly float[] _volts = new float[Jacks.Count];
    private double _lfoPhase, _lfoPhase2;
    private float _rate2 = -1f; // LFO II's own speed, smoothed
    private static readonly double Rejoin = Math.Exp(-1.0 / (0.05 * SampleRate)); // how quickly LFO II falls back into step
    private float _resetPrev, _startup;
    private Noise _random = new((uint)Environment.TickCount * 7919u | 1);
    private float _held, _heldPrev;
    private double _stepTime;
    private int _step;
    private long _sleepSamples;

    /// <summary>Recent output for the displays.</summary>
    public ScopeBuffer ScopeLeft { get; }
    public ScopeBuffer ScopeRight { get; }
    public ScopeBuffer Scope1 { get; }
    public ScopeBuffer Scope2 { get; }
    /// <summary>Every instrument by itself.</summary>
    public TrackScopes Tracks => Groove.Tracks;
    /// <summary>How late the sound is heard.</summary>
    public Listening Listening { get; } = new();
    /// <summary>Both drones together before delay and reverb, and the whole sound, both thinned for <see cref="StandingWave"/>.</summary>
    public ScopeBuffer ScopeDrones { get; } = new();
    public ScopeBuffer ScopeSlow { get; } = new();
    private float _thinAll;

    /// <summary>LFO outputs, -1..+1, for the rate lights.</summary>
    public float Lfo1 { get; private set; }
    public float Lfo2 { get; private set; }
    public float LfoPhase => (float)_lfoPhase;
    public float LfoPhase2 => (float)_lfoPhase2;
    private float _peakL, _peakR;
    /// <summary>Optional receiver for the main out (before the VOLUME knob); called on the audio thread.</summary>
    public WavRecorder? Recorder { get => _recorder; set => _recorder = value; }
    private volatile WavRecorder? _recorder;
    public volatile bool Muted;

    // The user's drawn waves, and every shape in a form the oscillators can play. Made when a sound asks for them, never while playing.
    private readonly float[]?[] _drawn = new float[]?[Waves.Mine];
    private readonly WaveTable?[] _tables = new WaveTable?[Waves.Names.Length];
    private WaveTable? Table(int option) => option == 0 ? null : _tables[option];

    /// <summary>Takes a drawing; an empty place holds a sine.</summary>
    public void SetWave(int slot, float[]? shape)
    {
        if (_tables[Waves.FirstMine + slot] is not null && ReferenceEquals(_drawn[slot], shape)) return;
        _tables[Waves.FirstMine + slot] = shape is null ? Waves.Table(1) : new(shape);
        _drawn[slot] = shape;
    }

    /// <summary>One cycle of a shape as it is drawn.</summary>
    private float[] Points(int option) => option < Waves.FirstMine ? Waves.Shape(option) : _drawn[option - Waves.FirstMine] ?? Waves.Sine;

    /// <summary>An LFO's height at a phase, whichever wave it has.</summary>
    private float Lfo(int tap, int wave, int shape, float phase) => shape == 0 ? LfoWaves.Eval(tap, wave, phase) : Waves.At(Points(shape), phase);

    public void SetParam(ParamId id, float value)
    {
        value = Params.Get(id).Clamp(value);
        if (id is >= ParamId.WaveShape1 and < ParamId.WaveShape6 && value > 0f && _tables[(int)value] is null)
            _tables[(int)value] = (int)value < Waves.FirstMine ? Waves.Table((int)value) : Waves.Table(1);
        _set[(int)id] = value;
    }
    public void SetCables(IEnumerable<Cable> cables) => _cables = cables.ToArray();
    public void Load(Patch p)
    {
        for (int i = 0; i < Waves.Mine; i++) SetWave(i, p.Waves[i]);
        foreach (var info in Params.All) SetParam(info.Id, p[info.Id]);
        SetCables(p.Cables);
        Groove.SetGroove(p.Groove);
    }

    // Controls of instruments that play samples, which endless music leaves as they are: its sounds are made for the oscillators.
    private volatile int[] _kept = [];
    private readonly bool[] _sampled = new bool[Core.Mix.Tracks];

    /// <summary>A mixer track plays this sample, or with null its own sound.</summary>
    /// <param name="root">The note it was recorded at.</param>
    public void SetSound(int track, Sample? s, int root = 60)
    {
        if (track < Core.Groove.DrumCount) Groove.SetDrum(track, s);
        else if (track < Core.Mix.Lines) Groove.SetSample(track - Core.Groove.DrumCount, s);
        else if (track < Core.Mix.Drones) Groove.SetLine(track - Core.Mix.Lines, s is null ? null : new(s, root, false));
        else Volatile.Write(ref _voices[track - Core.Mix.Drones].Source, s is null ? null : new(s, root, true));
        _sampled[track] = s is not null;
        var kept = new List<int>();
        for (int d = 0; d < Core.Groove.DrumCount; d++) if (_sampled[d]) kept.AddRange([(int)ParamId.DrumTune1 + d, (int)ParamId.DrumDecay1 + d]);
        for (int l = 0; l < Core.Groove.LineCount; l++)
            if (_sampled[Core.Mix.Lines + l])
                foreach (var id in new[] { ParamId.LineCutoff1, ParamId.LineReso1, ParamId.LineEnv1, ParamId.LineAttack1, ParamId.LineDecay1 }) kept.Add((int)id + l * Params.LineStride);
        for (int d = 0; d < 2; d++) if (_sampled[Core.Mix.Drones + d]) kept.Add((int)ParamId.OscMix1 + d * (ParamId.XWave2 - ParamId.XWave1));
        _kept = [.. kept];
    }

    /// <summary>What is being recorded from the microphone; meanwhile it isn't played.</summary>
    public MicTake? Mic { get => _mic; set => _mic = value; }
    private volatile MicTake? _mic;

    /// <summary>Note control in volts (1 V/oct). 0 V, middle C, leaves the PITCH knobs as set.</summary>
    public float KeyVolts { get => _keyVolts; set => _keyVolts = value; }

    /// <summary>Peak main out level since the last call.</summary>
    public (float L, float R) TakePeaks() { var p = (_peakL, _peakR); _peakL = _peakR = 0; return p; }

    /// <summary>The sequencer step heard now, or -1 when it is off.</summary>
    public int CurrentStep => On(ParamId.SeqOn) ? Groove.HeardDroneStep : -1;

    /// <summary>Starts (or with 0 cancels) the sleep timer. The last minute fades out, then <see cref="Muted"/> is set.</summary>
    public void SetSleep(float seconds) => Interlocked.Exchange(ref _sleepSamples, (long)(seconds * SampleRate));
    /// <summary>Time until silence, or zero when the timer is off.</summary>
    public TimeSpan SleepRemaining => TimeSpan.FromSeconds(Interlocked.Read(ref _sleepSamples) / (double)SampleRate);

    /// <summary>Counts the timer down and returns the fade level, 1..0.</summary>
    private float SleepFade(int frames)
    {
        long left = Interlocked.Read(ref _sleepSamples);
        if (left <= 0) return 1f;
        long next = Math.Max(0, left - frames);
        // If the timer was changed in between, leave the new value alone.
        if (Interlocked.CompareExchange(ref _sleepSamples, next, left) == left && next == 0) Muted = true;
        return MathF.Min(1f, next / (60f * SampleRate));
    }

    /// <summary>Fills interleaved stereo output. <paramref name="aux"/> is optional mono external audio.</summary>
    public void Process(Span<float> output, ReadOnlySpan<float> aux = default)
    {
        int frames = output.Length / 2;
        if (_mic is { } mic) { mic.Write(aux); aux = default; }
        for (int start = 0; start < frames; start += ControlBlock)
        {
            int n = Math.Min(ControlBlock, frames - start);
            Array.Copy(_set, _target, _set.Length);
            Endless.Apply(_target, (float)n / SampleRate);
            foreach (int id in _kept) _target[id] = _set[id];
            _evolver.Apply(_target, Effective, (float)n / SampleRate);
            Groove.Prepare(_target);
            Block(output.Slice(start * 2, n * 2), aux.Length >= start + n ? aux.Slice(start, n) : default);
            Listening.Add(n);
            Groove.Mark(_step);
            if (Groove.Bar != _bar)
            {
                _bar = Groove.Bar;
                if (_bar < 0) Grabber.ClearBars(); else Grabber.MarkBar(Grabber.Position + start);
            }
        }
        Grabber.Write(output);
        _recorder?.Write(output);
        ApplyListeningVolume(output);
    }

    private float _listen;
    private void ApplyListeningVolume(Span<float> output)
    {
        float fade = SleepFade(output.Length / 2);
        float v = Muted ? 0f : _target[(int)ParamId.PhonesVolume];
        v = v * v * 1.6f * fade * fade;
        for (int i = 0; i < output.Length; i += 2)
        {
            _listen += (v - _listen) * 0.002f;
            output[i] = Limit(output[i] * _listen);
            output[i + 1] = Limit(output[i + 1] * _listen);
        }
    }

    /// <summary>Transparent up to 0.7, then bends smoothly to a ceiling of 1.</summary>
    private static float Limit(float x)
    {
        float a = Fast.Abs(x);
        return a <= 0.7f ? x : MathF.CopySign(0.7f + 0.3f * Fast.Tanh((a - 0.7f) / 0.3f), x);
    }

    private float P(ParamId id) => _smooth[(int)id];
    private bool On(ParamId id) => _target[(int)id] >= 0.5f;

    private void Block(Span<float> output, ReadOnlySpan<float> aux)
    {
        var cables = _cables;
        bool analog = On(ParamId.Analog), stereo = !On(ParamId.ReverbStereo);
        bool sync = On(ParamId.HardSync), link = On(ParamId.PitchLink);
        int wave1 = (int)_target[(int)ParamId.LfoWave1], wave2 = (int)_target[(int)ParamId.LfoWave2];
        int shape1 = (int)_target[(int)ParamId.WaveShape6], shape2 = (int)_target[(int)ParamId.WaveShape7];
        int tie = (int)_target[(int)ParamId.LfoSync]; // 0 together, 1 apart, 2 at a ratio
        bool together = tie == 0;
        float ratio = Params.Ratio(_target[(int)ParamId.LfoRatio]);
        if (_rate2 < 0f) _rate2 = Effective[(int)ParamId.LfoRate2];
        int algo = (int)_target[(int)ParamId.ReverbAlgo], keys = (int)_target[(int)ParamId.KeyTarget];
        float glide = Params.GlideSeconds(_target[(int)ParamId.Glide]);
        float glideCoef = glide < 0.002f ? 1f : 1f - MathF.Exp(-4f / (glide * SampleRate));
        int scale = Scales.Active(_target), root = (int)_target[(int)ParamId.ScaleRoot];
        float note = _keyVolts + Sequence(output.Length / 2);
        for (int i = 0; i < 2; i++)
        {
            float knob = _target[(int)ParamId.Pitch1 + i * (ParamId.XWave2 - ParamId.XWave1)];
            if (i == 1 && link) knob = _target[(int)ParamId.Pitch1] + knob - 0.5f;
            float key = keys is 0 or > 2 || keys == i + 1 ? note : 0f;
            _voices[i].LockTarget = scale == 0 ? key : Scales.Snap(MathF.Log2(Params.PitchHz(knob)) + key, scale, root);
        }
        bool split = _target[(int)ParamId.TrackGroup1 + Core.Mix.Drones] != _target[(int)ParamId.TrackGroup1 + Core.Mix.Drones + 1];
        if (split) _tail = Tail;
        bool auxPatched = cables.Any(c => c.To == Jack.AuxIn);
        FindMoving();
        Span<float> cv = stackalloc float[Jacks.Count];
        cv.Clear();
        // Cables can carry sound, so with any plugged in everything is worked out for every sample; otherwise pitches and filters move every few.
        bool patched = cables.Length > 0;
        int every = patched ? 1 : Every;
        float glideStep = 1f - MathF.Pow(1f - glideCoef, every);

        for (int s = 0; s < output.Length / 2; s++)
        {
            bool tick = s % every == 0;
            Smooth();

            // Patch bay. Outputs hold last sample's voltage, so feedback patches are fine.
            if (patched) cv.Clear();
            foreach (var c in cables) cv[(int)c.To] += _volts[(int)c.From] * c.Level;

            // LFO
            float reset = cv[(int)Jack.LfoResetIn];
            if (reset >= 0.7f && _resetPrev < 0.7f) { _lfoPhase = _lfoPhase2 = 0; NewRandom(); }
            _resetPrev = reset;
            _rate2 += (Effective[(int)ParamId.LfoRate2] - _rate2) * 0.004f;
            double apart = _lfoPhase2 - _lfoPhase;
            if (tick)
            {
                float faster = MathF.Pow(2f, Math.Clamp(cv[(int)Jack.LfoRateIn], -7.5f, 7.5f)); // the RATE jack moves both
                _lfoStep = Math.Clamp(Params.RateHz(P(ParamId.LfoRate)) * faster, 0.006f, 140f) / (double)SampleRate;
                _lfoStep2 = tie == 2 ? Math.Min(_lfoStep * ratio, 140.0 / SampleRate) : Math.Clamp(Params.RateHz(_rate2) * faster, 0.006f, 140f) / (double)SampleRate;
            }
            _lfoPhase += _lfoStep;
            if (_lfoPhase >= 1) { _lfoPhase -= 1; NewRandom(); }
            if (!together) _lfoPhase2 += _lfoStep2;
            else if (apart != 0)
            {
                // Take the short way round, smoothly, so switching SYNC on doesn't click.
                apart = (apart - Math.Round(apart)) * Rejoin;
                _lfoPhase2 = Math.Abs(apart) < 1e-5 ? _lfoPhase : _lfoPhase + apart + 1;
            }
            else _lfoPhase2 = _lfoPhase;
            while (_lfoPhase2 >= 1) _lfoPhase2 -= 1;
            float l1 = Lfo(1, wave1, shape1, (float)_lfoPhase), l2 = Lfo(2, wave2, shape2, (float)_lfoPhase2);
            Lfo1 = l1; Lfo2 = l2;
            _volts[(int)Jack.Wave1Out] = l1 * LfoVolts;
            _volts[(int)Jack.Wave2Out] = l2 * LfoVolts;

            // RANDOM jumps once per LFO cycle; DRIFT glides between the same values.
            float p = (float)_lfoPhase;
            _volts[(int)Jack.RandomOut] = _held * LfoVolts;
            _volts[(int)Jack.DriftOut] = (_heldPrev + (_held - _heldPrev) * p * p * (3f - 2f * p)) * LfoVolts;

            if (tick)
            {
                Prepare(0, link, scale != 0, glideStep, every, l1, l2, analog, cv);
                Prepare(1, link, scale != 0, glideStep, every, l1, l2, analog, cv);
            }
            Voice a = _voices[0], b = _voices[1];
            if (sync)
                for (int j = 0; j < Over; j++)
                {
                    Render(a, -1f, 1, analog);
                    Render(b, a.Osc.WrapFraction, 1, analog);
                }
            else { Render(a, -1f, Over, analog); Render(b, -1f, Over, analog); }
            float d1 = Finish(a), d2 = Finish(b);
            _volts[(int)Jack.Drone1Out] = d1 * OscVolts;
            _volts[(int)Jack.Drone2Out] = d2 * OscVolts;

            // Mixer and effects
            float auxIn = auxPatched ? cv[(int)Jack.AuxIn] / OscVolts : aux.IsEmpty ? 0f : aux[s];
            float level = P(ParamId.AuxLevel);
            auxIn *= level * level;
            float x1 = (split ? d1 : d1 + d2) * 0.5f + auxIn, x2 = split ? d2 * 0.5f : 0f;

            if (tick)
            {
                float mod = (On(ParamId.DelayWave) ? l2 : l1) * Params.Bipolar(P(ParamId.DelayDepth));
                _delaySeconds = Params.DelaySeconds(P(ParamId.DelayTime)) * MathF.Pow(2f, mod);
                _delayBlend.Set(P(ParamId.DelayMix));
                _reverbBlend.Set(P(ParamId.ReverbMix));
            }
            var one = Space(0, x1, algo, analog, stereo);
            (float L, float R) two = default;
            if (_tail > 0)
            {
                two = Space(1, x2, algo, analog, stereo);
                float fade = MathF.Min(1f, _tail / (float)SampleRate);
                two = (two.L * fade, two.R * fade);
                if (!split && --_tail == 0) { _delay[1].Reset(); _reverb[1].Clear(); }
            }

            Groove.Mixer.Show(0, d1 * 0.5f + auxIn);
            Groove.Mixer.Show(1, d2 * 0.5f);

            // The drones join the groove in the mixer, after their own effects.
            var (left, right) = Groove.Sample(_target, one, two);

            if (!float.IsFinite(left + right)) { Recover(); left = right = 0f; }
            _startup = MathF.Min(1f, _startup + 1f / (0.05f * SampleRate)); // fade in, no click at launch
            float main = P(ParamId.MainOut);
            main = main * main * 1.6f * _startup;
            left = Limit(left * main);
            right = Limit(right * main);
            _volts[(int)Jack.ClockOut] = Groove.Clock ? 5f : 0f;
            _volts[(int)Jack.KickOut] = Groove.Kick * 5f;
            _volts[(int)Jack.BassOut] = Groove.BassVolts;
            // 5 Vpp at the MAIN OUT jack
            _volts[(int)Jack.MainOut] = _volts[(int)Jack.PhonesOut] = (left + right) * 1.25f;

            output[s * 2] = left;
            output[s * 2 + 1] = right;
            _peakL = Fast.Max(_peakL, Fast.Abs(left));
            _peakR = Fast.Max(_peakR, Fast.Abs(right));
            ScopeLeft.Write(left); ScopeRight.Write(right); Scope1.Write(d1); Scope2.Write(d2);
            _thin += (d1 + d2) * 0.5f;
            _thinAll += left + right;
            if (++_thinned == StandingWave.Thinning)
            {
                ScopeDrones.Write(_thin * (1f / StandingWave.Thinning));
                ScopeSlow.Write(_thinAll * (0.5f / StandingWave.Thinning));
                (_thin, _thinAll, _thinned) = (0f, 0f, 0);
            }
        }
    }

    private void NewRandom() { _heldPrev = _held; _held = _random.Next(); }

    /// <summary>Advances the sequencer and returns its pitch offset in octaves.</summary>
    private float Sequence(int frames)
    {
        if (!On(ParamId.SeqOn)) { _step = 0; _stepTime = 0; return 0f; }
        int steps = (int)_target[(int)ParamId.SeqSteps] + 1;
        int sync = (int)_target[(int)ParamId.DroneSync];
        if (sync > 0 && Groove.Sixteenths >= 0)
        {
            int bar = (int)_target[(int)ParamId.GrooveLength] + 1;
            _step = (int)(Groove.Sixteenths / (sync switch { 1 => 4, 2 => bar, _ => bar * 2 }) % steps);
            _stepTime = 0;
            return (_target[(int)ParamId.Step1 + _step] - 12f) / 12f;
        }
        _stepTime += frames / (double)SampleRate;
        if (_stepTime >= Params.StepSeconds(_target[(int)ParamId.SeqRate])) { _stepTime = 0; _step++; }
        if (_step >= steps) _step = 0;
        return (_target[(int)ParamId.Step1 + _step] - 12f) / 12f;
    }

    private const int Every = 8;
    private double _lfoStep, _lfoStep2;
    private float _delaySeconds = 0.2f;
    private Blend _delayBlend, _reverbBlend;

    /// <summary>Equal-power crossfade; exactly dry at 0 and exactly wet at 1.</summary>
    private struct Blend
    {
        private float _m, _dry, _wet;
        public readonly bool Off => _m <= 0.0005f;
        public void Set(float m)
        {
            if (m == _m && _dry + _wet > 0f) return;
            (_m, _dry, _wet) = (m, MathF.Cos(m * (MathF.PI / 2f)), MathF.Sin(m * (MathF.PI / 2f)));
        }
        public readonly float Mix(float dry, float wet) => dry * _dry + wet * _wet;
    }

    /// <summary>The drones' own delay and reverb.</summary>
    private (float L, float R) Space(int set, float x, int algo, bool analog, bool stereo)
    {
        if (analog) x = 1.8f * Fast.Tanh(x / 1.8f);
        float wet = _delay[set].Step(x, _delaySeconds, P(ParamId.DelayRepeats), analog);
        if (!_delayBlend.Off) x = _delayBlend.Mix(x, wet);
        var (rl, rr) = _reverb[set].Step(x, algo);
        if (_reverbBlend.Off) return (x, x);
        if (!stereo) rl = rr = (rl + rr) * 0.5f;
        return (_reverbBlend.Mix(x, rl), _reverbBlend.Mix(x, rr));
    }

    private readonly int[] _moving = new int[Params.DroneCount]; // the controls that haven't arrived yet
    private int _movingCount;

    private void FindMoving()
    {
        _movingCount = 0;
        for (int i = 0; i < Params.DroneCount; i++)
        {
            float apart = Effective[i] - _smooth[i];
            if (apart is < 1e-6f and > -1e-6f) _smooth[i] = Effective[i];
            else _moving[_movingCount++] = i;
        }
    }

    /// <summary>Eases the controls towards where they are set, so turning them doesn't crackle.</summary>
    private void Smooth()
    {
        float[] now = _smooth, goal = Effective;
        for (int k = 0; k < _movingCount; k++)
        {
            int i = _moving[k];
            float v = now[i];
            now[i] = v + (goal[i] - v) * 0.004f;
        }
    }

    private void Prepare(int i, bool link, bool locked, float glide, int samples, float l1, float l2, bool analog, Span<float> cv)
    {
        var v = _voices[i];
        int o = i * (ParamId.XWave2 - ParamId.XWave1);
        float Val(ParamId id) => _smooth[(int)id + o];
        int jack = i * (Jack.Pitch2In - Jack.Pitch1In);

        // Oscillator
        float knob = P(ParamId.Pitch1 + o);
        if (i == 1 && link) knob = P(ParamId.Pitch1) + knob - 0.5f;
        float oscLfo = (On(ParamId.DestOsc1 + i) ? l2 : l1) * Params.Bipolar(Val(ParamId.OscDepth1));
        bool toWave = On(ParamId.OscDest1 + o);
        float octaves = Math.Clamp(cv[(int)Jack.Pitch1In + jack], -4f, 7.5f);
        if (!toWave) octaves += oscLfo * LfoVolts;
        float basePitch;
        if (locked) basePitch = v.Locked += (v.LockTarget - v.Locked) * glide;
        else
        {
            v.Key += (v.LockTarget - v.Key) * glide;
            basePitch = v.Locked = MathF.Log2(Params.PitchHz(knob)) + v.Key; // so turning the lock on glides from here
        }
        octaves += basePitch;
        if (analog)
        {
            if ((v.DriftCount -= samples) <= 0) { v.DriftTarget = v.Noise.Next() * 0.004f; v.DriftCount = 60000; } // ±5 cents
            v.Drift += (v.DriftTarget - v.Drift) * 0.00002f * samples;
            octaves += v.Drift;
        }
        float hz = Math.Clamp(MathF.Pow(2f, octaves), 1f, 22000f);
        v.Dt = hz / (SampleRate * Over);
        v.Shape.Update(Table((int)_target[(int)ParamId.WaveShape1 + i]), samples * (1f / (0.02f * SampleRate)));
        if (!v.Shape.Plain) v.Level = WaveTable.LevelFor(hz / SampleRate);
        var source = Volatile.Read(ref v.Source);
        if (!ReferenceEquals(source, v.Playing))
        {
            // Fades out what is there, changes over, and fades in again.
            v.Fade -= samples / (0.02f * SampleRate);
            if (v.Fade <= 0f) (v.Playing, v.At, v.Now, v.Fade) = (source, 0, 0f, 0f);
        }
        else v.Fade = MathF.Min(1f, v.Fade + samples / (0.02f * SampleRate));
        if (v.Playing is not null) v.Move = v.Playing.Step(hz, SampleRate);
        v.X = Math.Clamp(Val(ParamId.XWave1) + (toWave ? oscLfo : 0f), 0f, 1f);
        v.Width = Math.Clamp(0.5f + cv[(int)Jack.Pwm1In + jack] * 0.125f, 0.05f, 0.95f);
        v.Mix = Val(ParamId.OscMix1);
        v.Sub = On(ParamId.SubOct1 + o) ? 2 : 1;

        // Filter
        float cutLfo = (On(ParamId.DestFilter1 + i) ? l2 : l1) * Params.Bipolar(Val(ParamId.CutDepth1));
        float cutOct = Math.Clamp(cv[(int)Jack.Cutoff1In + jack], -4f, 7f) + cutLfo * 5f;
        float fc = Math.Clamp(Params.CutoffHz(Val(ParamId.Cutoff1)) * MathF.Pow(2f, cutOct), 15f, 22000f);
        v.G = Fast.Tan(MathF.PI * fc / (SampleRate * Over));
        float r = Val(ParamId.Reso1);
        v.K = 1.45f * (1f - r) * (1f - r) - 0.08f * r * r * r * r; // below zero = self-oscillation
        v.HighPass = On(ParamId.Mode1 + o);

        // Amplifier: clean to 3 o'clock (80% of travel), then up to 5x into saturation
        float vol = Val(ParamId.Volume1), clean = MathF.Min(vol / 0.8f, 1f);
        float on = On(ParamId.DroneOn1 + i) ? 0f : 1f, step = samples / (0.03f * SampleRate); // no click
        v.On += Math.Clamp(on - v.On, -step, step);
        v.Gain = clean * clean * v.Fade * v.On;
        v.Drive = vol > 0.8f ? 1f + (vol - 0.8f) * 20f : 1f;
    }

    private static void Render(Voice v, float sync, int steps, bool analog)
    {
        // Working on copies is much quicker than reaching into the voice each time.
        var (osc, filter, noise) = (v.Osc, v.Filter, v.Noise);
        float dt = v.Dt, wave = v.X, width = v.Width, mix = v.Mix, g = v.G, k = v.K, gain = v.Gain, drive = v.Drive, hiss = analog ? 0.0015f : 1e-6f;
        int sub = v.Sub;
        bool high = v.HighPass, plain = v.Shape.Plain;
        float sound = v.Now;
        var sample = v.Playing;
        if (sample is not null) v.Now = sample.Read(ref v.At, v.Move * steps / Over);
        float rise = (v.Now - sound) / steps; // straight between its points, as it has fewer than the oscillators
        for (int i = 0; i < steps; i++)
        {
            float x = sample is not null ? (sound += rise) * (1f - mix) + (mix > 0f ? osc.Step(dt, wave, width, 1f, sub, sync) * mix : 0f) + noise.Next() * hiss
                : (plain ? osc.Step(dt, wave, width, mix, sub, sync) : osc.Step(dt, wave, width, mix, sub, sync, v.Shape, v.Level)) + noise.Next() * hiss;
            if (analog) x = 1.3f * Fast.Tanh(x / 1.3f);
            x = filter.Step(x, g, k, high, analog);
            // Blends in the saturated path over the first part of the drive range.
            if (drive > 1f) x += (Fast.Tanh(x * drive) - x) * Fast.Min(1f, (drive - 1f) * 1.5f);
            v.Decimator.Push(x * gain);
        }
        (v.Osc, v.Filter, v.Noise) = (osc, filter, noise);
    }

    private static float Finish(Voice v)
    {
        float x = v.Decimator.Read();
        // AC coupling at about 5 Hz
        v.DcOut = x - v.DcIn + 0.99935f * v.DcOut;
        v.DcIn = x;
        return v.DcOut;
    }

    /// <summary>Clears all signal state if a value ever goes out of range, so the sound comes back.</summary>
    private void Recover()
    {
        foreach (var v in _voices) { v.Filter.Reset(); v.DcIn = v.DcOut = 0; for (int i = 0; i < 64; i++) v.Decimator.Push(0); }
        (_thin, _thinAll) = (0f, 0f);
        Array.Clear(_volts);
        foreach (var d in _delay) d.Reset();
        foreach (var r in _reverb) r.Clear();
        Groove.Reset();
    }
}
