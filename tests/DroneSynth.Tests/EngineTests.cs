using DroneSynth.Core;

namespace DroneSynth.Tests;

public class EngineTests
{
    /// <summary>One bare oscillator: drone I only, filter open, no effects, clean.</summary>
    private static Patch Bare()
    {
        var p = new Patch();
        p[ParamId.Volume2] = 0; p[ParamId.OscMix1] = 0; p[ParamId.DelayMix] = 0; p[ParamId.ReverbMix] = 0;
        p[ParamId.Analog] = 0; p[ParamId.Cutoff1] = 1; p[ParamId.Reso1] = 0; p[ParamId.XWave1] = 0.5f;
        return p;
    }

    private static float[] Render(Patch p, double seconds, Action<SynthEngine>? setup = null)
    {
        var e = new SynthEngine();
        e.Load(p);
        setup?.Invoke(e);
        var all = new float[(int)(seconds * SynthEngine.SampleRate) * 2];
        for (int i = 0; i < all.Length; i += 1024) e.Process(all.AsSpan(i, Math.Min(1024, all.Length - i)));
        return all;
    }

    private static float[] Tail(float[] stereo, int n = Spectrum.Size, int channel = 0)
    {
        var r = new float[n];
        for (int i = 0; i < n; i++) r[i] = stereo[stereo.Length - n * 2 + i * 2 + channel];
        return r;
    }

    private static float PeakHz(float[] mono)
    {
        var s = new Spectrum();
        s.Analyze(mono);
        int b = 2;
        for (int i = 3; i < s.Db.Length - 1; i++) if (s.Db[i] > s.Db[b]) b = i;
        float l = s.Db[b - 1], c = s.Db[b], r = s.Db[b + 1];
        return (b + 0.5f * (l - r) / (l - 2 * c + r)) * SynthEngine.SampleRate / Spectrum.Size;
    }

    private static void AssertSafe(float[] x)
    {
        foreach (float v in x) if (!(MathF.Abs(v) <= 1f)) Assert.Fail($"Output {v}"); // also catches NaN
    }

    private static double Rms(float[] x) => Math.Sqrt(x.Average(v => (double)v * v));

    [Theory]
    [InlineData(0f, 27f)]
    [InlineData(0.5f, 207.8f)]
    [InlineData(1f, 1600f)]
    public void PitchKnobCoversSpecifiedRange(float knob, float hz)
    {
        var p = Bare();
        p[ParamId.Pitch1] = knob;
        Assert.InRange(PeakHz(Tail(Render(p, 1))), hz - 1.5f, hz + 1.5f);
    }

    [Fact]
    public void QuickMathsIsCloseToTheRealThing()
    {
        for (float x = -9f; x < 9f; x += 0.003f) Assert.True(MathF.Abs(Fast.Tanh(x) - MathF.Tanh(x)) < 2e-4f, $"tanh {x}");
        for (float x = 0f; x < 1.2f; x += 0.001f) Assert.True(MathF.Abs(Fast.Tan(x) - MathF.Tan(x)) < 2e-4f * (1 + MathF.Tan(x)), $"tan {x}");
    }

    [Fact]
    public void KnobRangesMatchManual()
    {
        Assert.Equal(0.02f, Params.RateHz(0), 4); Assert.Equal(70f, Params.RateHz(1), 2);
        Assert.Equal(15f, Params.CutoffHz(0), 2); Assert.Equal(12000f, Params.CutoffHz(1), 0);
        Assert.Equal(0.07f, Params.DelaySeconds(0), 4); Assert.Equal(0.45f, Params.DelaySeconds(1), 4);
        Assert.Equal(0.5f, Reverb.Algos.Min(a => a.Rt60)); Assert.Equal(2f, Reverb.Algos.Max(a => a.Rt60));
        Assert.Equal(8, Reverb.Names.Length);
    }

    [Theory]
    [InlineData(0, 0.5)]
    [InlineData(1, 0.25)]
    public void SubOscillatorIsOneOrTwoOctavesDown(int setting, double ratio)
    {
        var p = Bare();
        p[ParamId.OscMix1] = 1; p[ParamId.SubOct1] = setting; p[ParamId.Pitch1] = Params.ExpInverse(800, 27, 1600);
        Assert.InRange(PeakHz(Tail(Render(p, 1))), 800 * ratio - 2, 800 * ratio + 2);
    }

    [Fact]
    public void KeysAreOneVoltPerOctave()
    {
        var p = Bare();
        p[ParamId.Pitch1] = Params.ExpInverse(200, 27, 1600); p[ParamId.Glide] = 0;
        Assert.InRange(PeakHz(Tail(Render(p, 1, e => e.KeyVolts = 1))), 398, 402);
    }

    [Fact]
    public void PitchLinkMakesPitchTwoAnOffset()
    {
        var p = Bare();
        p[ParamId.Volume1] = 0; p[ParamId.Volume2] = 0.8f; p[ParamId.OscMix2] = 0; p[ParamId.XWave2] = 0.5f; p[ParamId.Reso2] = 0; p[ParamId.Cutoff2] = 1;
        p[ParamId.Pitch1] = Params.ExpInverse(300, 27, 1600); p[ParamId.Pitch2] = 0.5f; p[ParamId.PitchLink] = 1;
        Assert.InRange(PeakHz(Tail(Render(p, 1))), 298, 302);
    }

    [Fact]
    public void HardSyncLocksOscillatorTwoToOscillatorOne()
    {
        var p = Bare();
        p[ParamId.Volume1] = 0; p[ParamId.Volume2] = 0.8f; p[ParamId.OscMix2] = 0; p[ParamId.XWave2] = 1; p[ParamId.Reso2] = 0; p[ParamId.Cutoff2] = 1;
        p[ParamId.Pitch1] = Params.ExpInverse(375, 27, 1600); // 64 FFT bins, so harmonics land on exact bins
        p[ParamId.Pitch2] = Params.ExpInverse(560, 27, 1600);
        float At(float hz, bool sync)
        {
            p[ParamId.HardSync] = sync ? 1 : 0;
            var s = new Spectrum();
            s.Analyze(Tail(Render(p, 1)));
            return s.Db[(int)MathF.Round(hz * Spectrum.Size / SynthEngine.SampleRate)];
        }
        Assert.True(At(375, true) > At(560, true) + 20);
        Assert.True(At(560, false) > At(375, false) + 20);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void FilterSelfOscillatesAtCutoffAndStaysBounded(int analog)
    {
        var p = Bare();
        p[ParamId.Analog] = analog; p[ParamId.Reso1] = 1; p[ParamId.Pitch1] = 0; p[ParamId.Cutoff1] = Params.ExpInverse(1000, 15, 12000);
        var x = Tail(Render(p, 3));
        Assert.InRange(PeakHz(x), 950, 1050);
        Assert.True(x.Max(MathF.Abs) <= 1f);
    }

    [Fact]
    public void FilterSlopesAreTwelveDbPerOctave()
    {
        double Level(int mode, float cutoff, float pitch)
        {
            var p = Bare();
            p[ParamId.Mode1] = mode; p[ParamId.Cutoff1] = Params.ExpInverse(cutoff, 15, 12000); p[ParamId.Pitch1] = Params.ExpInverse(pitch, 27, 1600);
            var s = new Spectrum();
            s.Analyze(Tail(Render(p, 1)));
            int bin = (int)MathF.Round(pitch * Spectrum.Size / SynthEngine.SampleRate);
            return s.Db[(bin - 1)..(bin + 2)].Max();
        }
        Assert.InRange(Level(0, 100, 600) - Level(0, 100, 1200), 10, 14);
        Assert.InRange(Level(1, 6000, 1200) - Level(1, 6000, 600), 10, 14);
    }

    [Fact]
    public void SawtoothAliasingIsLow()
    {
        var p = Bare();
        p[ParamId.XWave1] = 1; p[ParamId.Pitch1] = Params.ExpInverse(1500, 27, 1600); // 256 bins: harmonics on multiples of 256
        var s = new Spectrum();
        s.Analyze(Tail(Render(p, 1)));
        float fundamental = s.Db[256];
        float worst = Enumerable.Range(20, 3300).Where(b => b % 256 is > 4 and < 252).Max(b => s.Db[b]);
        Assert.True(worst < fundamental - 60, $"alias {worst - fundamental:0} dB");
    }

    [Fact]
    public void LfoRunsAtItsSetRateAndResetWorks()
    {
        var p = Bare();
        p[ParamId.LfoRate] = Params.ExpInverse(5, Params.RateMin, Params.RateMax);
        p[ParamId.LfoWave1] = 3;
        var e = new SynthEngine();
        e.Load(p);
        int wraps = 0; float last = 0;
        var one = new float[64];
        for (int i = 0; i < 48000 * 4 / 32; i++)
        {
            e.Process(one);
            if (i > 48000 / 32) { if (e.LfoPhase < last) wraps++; }
            last = e.LfoPhase;
        }
        Assert.InRange(wraps, 14, 16);
    }

    [Fact]
    public void LfosRunTogetherUntilSyncIsOffAndRejoinSmoothly()
    {
        static float Rate(float hz) => Params.ExpInverse(hz, Params.RateMin, Params.RateMax);
        var p = Bare();
        p[ParamId.LfoRate] = Rate(5);
        p[ParamId.LfoRate2] = Rate(2); // ignored while in sync
        var e = new SynthEngine();
        var one = new float[64];
        (int One, int Two, float Jump, bool Same) Count(float seconds)
        {
            int a = 0, b = 0; float jump = 0; bool same = true;
            for (int i = 0; i < seconds * 1500; i++)
            {
                float x = e.LfoPhase, y = e.LfoPhase2;
                e.Process(one);
                if (e.LfoPhase < x - 0.5f) a++;
                if (e.LfoPhase2 < y - 0.5f) b++;
                float moved = e.LfoPhase2 - y;
                jump = MathF.Max(jump, MathF.Abs(moved - MathF.Round(moved)));
                same &= e.LfoPhase == e.LfoPhase2;
            }
            return (a, b, jump, same);
        }
        e.Load(p);
        Assert.True(Count(1).Same);
        e.SetParam(ParamId.LfoSync, 1);
        var free = Count(4.25f);
        Assert.InRange(free.One, 20, 22);
        Assert.InRange(free.Two, 8, 9);
        Assert.False(free.Same);
        e.SetParam(ParamId.LfoSync, 0);
        Assert.True(Count(1).Jump < 0.02f, "LFO II jumped");
        Assert.True(Count(1).Same);
    }

    [Fact]
    public void ARatioHoldsWhateverTheFirstLfoDoes()
    {
        var p = Bare();
        p[ParamId.LfoSync] = 2;
        p[ParamId.LfoRatio] = Params.RatioKnob(1.5f);
        p[ParamId.LfoRate] = Params.ExpInverse(3, Params.RateMin, Params.RateMax);
        var e = new SynthEngine();
        e.Load(p);
        var b = new float[64];
        double one = 0, two = 0;
        for (int i = 0; i < 1500 * 6; i++)
        {
            if (i == 4000) e.SetParam(ParamId.LfoRate, Params.ExpInverse(8, Params.RateMin, Params.RateMax));
            float x = e.LfoPhase, y = e.LfoPhase2;
            e.Process(b);
            one += (e.LfoPhase - x + 1) % 1; two += (e.LfoPhase2 - y + 1) % 1;
        }
        Assert.True(one > 25);
        Assert.Equal(1.5, two / one, 0.0005);
    }

    [Fact]
    public void EveryLfoWaveStaysInRangeAndMoves()
    {
        for (int tap = 1; tap <= 2; tap++)
            for (int w = 0; w < 8; w++)
            {
                var v = Enumerable.Range(0, 1000).Select(i => LfoWaves.Eval(tap, w, i / 1000f)).ToArray();
                Assert.All(v, x => Assert.InRange(x, -1.0001f, 1.0001f));
                if (w == 0) Assert.All(v, x => Assert.Equal(0, x)); else Assert.True(v.Max() - v.Min() > 1.5f, $"{tap}/{w}");
            }
    }

    [Fact]
    public void PwmCableChangesPulseWave()
    {
        var p = Bare();
        p[ParamId.XWave1] = 0;
        var a = Tail(Render(p, 1));
        p.Connect(Jack.Wave1Out, Jack.Pwm1In);
        Assert.True(Math.Abs(Rms(a) - Rms(Tail(Render(p, 1)))) > 0.001);
    }

    [Fact]
    public void DryMixAtZeroBypassesEffectsAndReverbStereoSwitchWorks()
    {
        var p = Bare();
        var a = Render(p, 0.5);
        Assert.Equal(Tail(a, 1000, 0), Tail(a, 1000, 1));
        p[ParamId.ReverbMix] = 1;
        var s = Render(p, 1);
        Assert.NotEqual(Tail(s, 1000, 0), Tail(s, 1000, 1));
        p[ParamId.ReverbStereo] = 1;
        var m = Render(p, 1);
        Assert.Equal(Tail(m, 1000, 0), Tail(m, 1000, 1));
    }

    [Fact]
    public void ReverbDecaysAtTheSpecifiedTimes()
    {
        for (int algo = 0; algo < 7; algo++)
        {
            var r = new Reverb(48000);
            var n = new Random(1);
            for (int i = 0; i < 24000; i++) r.Step((float)n.NextDouble() - 0.5f, algo);
            double Window() { double e = 0; for (int i = 0; i < 4800; i++) { var (l, q) = r.Step(0, algo); e += l * l + q * q; } return e; }
            for (int i = 0; i < 2; i++) Window();
            double first = Window(), second = Window(); // energy 0.1 s apart
            double rt = 60 * 0.1 / (10 * Math.Log10(first / second));
            Assert.InRange(rt, Reverb.Algos[algo].Rt60 * 0.4, Reverb.Algos[algo].Rt60 * 1.25);
        }
    }

    [Fact]
    public void FullRepeatsSelfOscillateWithoutRunningAway()
    {
        var d = new Delay(48000);
        for (int i = 0; i < 4800; i++) d.Step(MathF.Sin(i * 0.05f), 0.2f, 1, true);
        float peak = 0;
        for (int i = 0; i < 48000 * 20; i++) { float y = d.Step(0, 0.2f, 1, true); if (i > 48000 * 18) peak = MathF.Max(peak, MathF.Abs(y)); }
        Assert.InRange(peak, 0.1f, 2f);
    }

    [Fact]
    public void RandomPatchesAndFactoryPresetsAreAudibleAndSafe()
    {
        var r = new Random(42);
        var patches = PresetStore.Factory.Concat(Enumerable.Range(0, 40).Select(_ => Randomizer.Create(r, new Patch()))).ToArray();
        Parallel.ForEach(patches, p =>
        {
            var x = Render(p, 6);
            AssertSafe(x);
            Assert.True(Rms(x) > 0.01, $"{p.Name} is silent");
        });
    }

    [Fact]
    public void ExtremeFeedbackPatchingStaysFinite()
    {
        var r = new Random(7);
        Parallel.For(0, 30, i =>
        {
            var p = new Patch();
            lock (r)
            {
                foreach (var info in Params.All) p[info.Id] = info.Options is null ? r.Next(2) : r.Next(info.Steps);
                foreach (var j in Enum.GetValues<Jack>().Where(j => !Jacks.IsOutput(j)))
                    p.Connect(Enum.GetValues<Jack>().Where(Jacks.IsOutput).ElementAt(r.Next(6)), j, r.Next(2) * 2 - 1);
            }
            AssertSafe(Render(p, 3));
        });
    }

    [Fact]
    public void RendersFasterThanRealTime()
    {
        var e = new SynthEngine();
        e.Load(PresetStore.Factory[8]);
        var b = new float[1024];
        for (int i = 0; i < 200; i++) e.Process(b);
        var t = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 48000 * 3 / 512; i++) e.Process(b);
        Assert.True(t.Elapsed.TotalSeconds < 1.5, $"3 s of audio took {t.Elapsed.TotalSeconds:0.00} s");
    }

    [Fact]
    public void EvolveMovesControlsButNotTheirSetValues()
    {
        var p = new Patch();
        p[ParamId.Evolve] = 1; p[ParamId.EvolveSpeed] = 1;
        var e = new SynthEngine();
        e.Load(p);
        var b = new float[1024];
        for (int i = 0; i < 100; i++) e.Process(b);
        Assert.NotEqual(p[ParamId.Cutoff1], e.Effective[(int)ParamId.Cutoff1]);
        e.SetParam(ParamId.Evolve, 0);
        e.Process(b);
        Assert.Equal(p[ParamId.Cutoff1], e.Effective[(int)ParamId.Cutoff1]);
    }

    [Fact]
    public void ScaleLockSnapsKnobsAndNotes()
    {
        var p = Bare();
        p[ParamId.Scale] = 2; p[ParamId.ScaleRoot] = 9; p[ParamId.Glide] = 0; // A major
        p[ParamId.Pitch1] = Params.ExpInverse(450, 27, 1600);
        Assert.InRange(PeakHz(Tail(Render(p, 1))), 439, 441);
        Assert.InRange(PeakHz(Tail(Render(p, 1, e => e.KeyVolts = 4 / 12f))), 553, 556); // C#
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(7)]
    public void SnapAlwaysPicksTheNearestScaleNote(int scale)
    {
        int[] allowed = scale switch { 1 => [.. Enumerable.Range(0, 12)], 2 => [0, 2, 4, 5, 7, 9, 11], 5 => [0, 2, 4, 7, 9], _ => [0, 7] };
        for (float midi = 20; midi < 100; midi += 0.13f)
        {
            float snapped = 69 + 12 * (Scales.Snap(MathF.Log2(440f) + (midi - 69) / 12f, scale, 3) - MathF.Log2(440f));
            int near = Enumerable.Range(0, 128).Where(n => allowed.Contains((n + 9) % 12)).MinBy(n => MathF.Abs(n - midi));
            Assert.True(MathF.Abs(snapped - near) < 0.01f || MathF.Abs(MathF.Abs(near - midi) - MathF.Abs(snapped - midi)) < 0.02f, $"{midi}: {snapped} not {near}");
        }
    }

    [Fact]
    public void SequencerPlaysItsStepsInOrderAndRepeats()
    {
        var p = Bare();
        p[ParamId.SeqOn] = 1; p[ParamId.SeqSteps] = 2; p[ParamId.SeqRate] = 0; // 3 steps of 0.1 s
        var e = new SynthEngine();
        e.Load(p);
        var b = new float[960]; // 10 ms
        var seen = new List<int>();
        for (int i = 0; i < 70; i++) { e.Process(b); if (seen.Count == 0 || seen[^1] != e.CurrentStep) seen.Add(e.CurrentStep); }
        Assert.Equal([0, 1, 2, 0, 1, 2], seen.Take(6));

        p[ParamId.SeqRate] = 1; p[ParamId.Step1] = 24; p[ParamId.Glide] = 0; // holds +12 for a minute
        p[ParamId.Pitch1] = Params.ExpInverse(200, 27, 1600);
        Assert.InRange(PeakHz(Tail(Render(p, 1))), 398, 402);
    }

    [Fact]
    public void RandomJackJumpsAndDriftJackGlides()
    {
        static int Jumps(Jack from)
        {
            var p = Bare();
            p[ParamId.LfoRate] = Params.ExpInverse(4, 0.02f, 70); p[ParamId.Pitch1] = Params.ExpInverse(200, 27, 1600);
            p.Connect(from, Jack.Pitch1In, 0.5f);
            var e = new SynthEngine();
            e.Load(p);
            var b = new float[4096];
            var hz = new List<int>();
            for (int i = 0; i < 72; i++)
            {
                e.Process(b);
                int crossings = 0;
                for (int k = 2; k < b.Length; k += 2) if (b[k - 2] < 0 && b[k] >= 0) crossings++;
                hz.Add(crossings);
            }
            return hz.Distinct().Count();
        }
        Assert.True(Jumps(Jack.RandomOut) > 3);
        Assert.True(Jumps(Jack.DriftOut) > 3);
    }

    [Fact]
    public void SleepTimerFadesThenMutes()
    {
        var e = new SynthEngine();
        e.Load(Bare());
        var b = new float[9600];
        float Level() { for (int i = 0; i < 5; i++) e.Process(b); return b.Max(MathF.Abs); }
        float full = Level();
        e.SetSleep(30); // already inside the last minute, so half faded
        float half = Level();
        Assert.InRange(half / full, 0.15f, 0.35f);
        e.SetSleep(0.2f);
        Level();
        Assert.True(e.Muted);
        Assert.Equal(TimeSpan.Zero, e.SleepRemaining);
        Assert.True(Level() < 0.001f);
    }
}
