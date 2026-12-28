using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Tests;

/// <summary>Any number of drones, and the standing wave they may share.</summary>
public sealed class MoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-more-" + Guid.NewGuid().ToString("N"));
    private readonly Controller _app;
    private readonly PhoneApp _ui;
    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(1300, 1300));
    private string? _typed;
    private float _w = 411, _h = 914;

    private sealed class Host(MoreTests t) : IPhoneHost
    {
        public string AudioStatus => "48 kHz";
        public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) { if (t._typed is not null) done(t._typed); }
    }

    public MoreTests()
    {
        _app = new Controller(new SynthEngine(1), new PresetStore(_dir));
        _app.Load(Quiet());
        _ui = new PhoneApp(_app, new Host(this));
    }
    public void Dispose() { _app.Dispose(); _surface.Dispose(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private void Frame() => _ui.Draw(_surface.Canvas, _w, _h, default);
    private void Tap(string id) { Frame(); var a = _ui.Touch.Zones.Last(z => z.Id == id).Area; _ui.Touch.Down(0, new(a.MidX, a.MidY)); _ui.Touch.Up(0, new(a.MidX, a.MidY)); Frame(); }

    /// <summary>Digital, no effects, both first drones silent.</summary>
    private static Patch Quiet()
    {
        var p = new Patch();
        p[ParamId.Analog] = p[ParamId.DelayMix] = p[ParamId.ReverbMix] = p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.OscMix1] = p[ParamId.OscMix2] = 0;
        p[ParamId.OscDepth1] = p[ParamId.OscDepth2] = p[ParamId.CutDepth1] = p[ParamId.CutDepth2] = 0.5f;
        p[ParamId.Pitch1] = Params.ExpInverse(110, Params.PitchMin, Params.PitchMax);
        return p;
    }

    private static MoreDrone Drone(float ratio, float volume = 0.6f)
    {
        var d = new MoreDrone();
        d[DroneControl.Tuning] = 1;
        d[DroneControl.Ratio] = MoreDrone.RatioKnob(ratio);
        d[DroneControl.Volume] = volume;
        d[DroneControl.Wave] = 1; // sine
        d[DroneControl.Shape] = 1;
        d[DroneControl.Cutoff] = 1;
        d[DroneControl.Resonance] = 0;
        return d;
    }

    private static float[] Play(SynthEngine e, float seconds, bool right = false)
    {
        var o = new float[(int)(seconds * SynthEngine.SampleRate) * 2];
        for (int i = 0; i < o.Length; i += 960) e.Process(o.AsSpan(i, Math.Min(960, o.Length - i)));
        return [.. o.Where((_, i) => i % 2 == (right ? 1 : 0))];
    }

    private static double Tone(float[] x, double hz)
    {
        double a = 0, b = 0, w = 0;
        for (int i = 0; i < x.Length; i++) { double h = 0.5 - 0.5 * Math.Cos(Math.Tau * i / x.Length), t = Math.Tau * hz * i / SynthEngine.SampleRate; a += x[i] * h * Math.Cos(t); b += x[i] * h * Math.Sin(t); w += h; }
        return 2 * Math.Sqrt(a * a + b * b) / w;
    }
    private static double Rms(float[] x) => Math.Sqrt(x.Average(v => (double)v * v));

    [Fact]
    public void EachDroneSoundsAtItsRatio()
    {
        var p = Quiet();
        foreach (float r in new[] { 1.5f, 3f, 5.5f }) p.More.Add(Drone(r));
        var e = new SynthEngine(1);
        e.Load(p);
        Play(e, 0.5f);
        var x = Play(e, 1);
        foreach (float hz in new[] { 165f, 330f, 605f }) Assert.True(Tone(x, hz) > 0.02, $"{hz}: {Tone(x, hz)}");
        Assert.True(Tone(x, 440) < 0.001);
        p.More.RemoveAt(1);
        e.Load(p);
        Play(e, 0.5f);
        x = Play(e, 1);
        Assert.True(Tone(x, 330) < 0.001 && Tone(x, 605) > 0.02);
    }

    [Fact]
    public void WithoutMoreDronesNothingChanges()
    {
        var a = new SynthEngine(1);
        a.Load(Quiet());
        Assert.True(Rms(Play(a, 0.5f)) < 1e-3);
        Assert.Equal(0, a.MoreSounding);
    }

    [Fact]
    public void ManyDronesStayAtASteadyLevelAndNeverBreak()
    {
        double Level(int n)
        {
            var p = Quiet();
            for (int i = 0; i < n; i++) p.More.Add(new());
            DroneLayout.Apply(0, p, 0, new Random(1));
            var e = new SynthEngine(1);
            e.Load(p);
            Play(e, 0.5f);
            var x = Play(e, 0.5f);
            Assert.All(x, v => Assert.True(float.IsFinite(v) && MathF.Abs(v) <= 1));
            return Rms(x);
        }
        double few = Level(2), many = Level(MoreDrone.Most);
        Assert.True(many / few is > 0.5 and < 3, $"{few} {many}");
    }

    [Fact]
    public void PanPutsADroneOnOneSide()
    {
        var p = Quiet();
        p.More.Add(Drone(2));
        p.More[0][DroneControl.Pan] = 0;
        var e = new SynthEngine(1);
        e.Load(p);
        Play(e, 0.4f);
        Assert.True(Rms(Play(e, 0.4f)) > 0.02);
        Assert.True(Rms(Play(e, 0.4f, true)) < 0.001);
    }

    [Theory]
    [InlineData(1f, 2.0)] [InlineData(1.5f, 3.0)] [InlineData(0.5f, 1.0)]
    public void ItsLfoRunsAtItsRatio(float ratio, double hz)
    {
        var p = Quiet();
        p[ParamId.LfoRate] = Params.ExpInverse(2f, Params.RateMin, Params.RateMax);
        p.More.Add(Drone(4));
        p.More[0][DroneControl.LfoRatio] = MoreDrone.RatioKnob(ratio);
        p.More[0][DroneControl.VolumeDepth] = 1;
        var e = new SynthEngine(1);
        e.Load(p);
        Play(e, 0.5f);
        // The loudness goes up and down at that speed
        float[] loud = [.. Play(e, 4).Select(MathF.Abs)];
        double at = Tone(loud, hz);
        foreach (double other in new[] { 0.5, 1.5, 2.5, 4 }.Where(o => Math.Abs(o - hz) > 0.4 && Math.Abs(o - 2 * hz) > 0.4)) Assert.True(at > 4 * Tone(loud, other), $"{at} {other}: {Tone(loud, other)}");
    }

    [Fact]
    public void AFreeLfoKeepsItsSpeedWhateverLfoIDoes()
    {
        var p = Quiet();
        p.More.Add(Drone(4));
        p.More[0][DroneControl.LfoTiming] = 1;
        p.More[0][DroneControl.LfoRate] = Params.ExpInverse(3f, Params.RateMin, Params.RateMax);
        p.More[0][DroneControl.VolumeDepth] = 1;
        foreach (float knob in new[] { 0.2f, 0.9f })
        {
            p[ParamId.LfoRate] = knob;
            var e = new SynthEngine(1);
            e.Load(p);
            Play(e, 0.5f);
            float[] loud = [.. Play(e, 4).Select(MathF.Abs)];
            Assert.True(Tone(loud, 3) > 4 * Math.Max(Tone(loud, 2), Tone(loud, 4)));
        }
    }

    [Fact]
    public void ADrawnWaveMovesTheLfo()
    {
        var p = Quiet();
        p.Waves[0] = [.. Enumerable.Range(0, Waves.Points).Select(i => i < Waves.Points / 4 ? 1f : -1f)]; // loud for a quarter of the time
        p.More.Add(Drone(4));
        p.More[0][DroneControl.LfoTiming] = p.More[0][DroneControl.VolumeDepth] = 1;
        p.More[0][DroneControl.LfoRate] = Params.ExpInverse(2f, Params.RateMin, Params.RateMax);
        p.More[0][DroneControl.LfoShape] = Waves.FirstMine;
        var e = new SynthEngine(1);
        e.Load(Patch.FromJson(p.ToJson()));
        Play(e, 0.5f);
        var x = Play(e, 2);
        double[] parts = [.. x.Chunk(480).Select(c => c.Max(MathF.Abs)).Select(v => (double)v)];
        double most = parts.Max();
        Assert.InRange(parts.Count(v => v > most / 2) / (double)parts.Length, 0.2, 0.3);
    }

    [Fact]
    public void LfoSpeedAndWaveAreSetFromTheApp()
    {
        _app.Set(ParamId.LfoRate, Params.ExpInverse(0.4f, Params.RateMin, Params.RateMax));
        _app.SetDroneCount(5);
        _app.SetMore(1, DroneControl.LfoRatio, MoreDrone.RatioKnob(1.5f));
        _app.SetMore(-1, DroneControl.LfoTiming, 1);
        Assert.Equal(0.6f, Params.RateHz(_app.GetMore(1, DroneControl.LfoRate)), 3); // no jump
        _app.TypeMore(1, DroneControl.LfoRate, "7.5 Hz");
        Assert.Equal(7.5f, Params.RateHz(_app.GetMore(1, DroneControl.LfoRate)), 2);
        _app.SetMore(1, DroneControl.LfoTiming, 0);
        _app.SetMore(1, DroneControl.LfoTiming, 1);
        Assert.Equal(7.5f, Params.RateHz(_app.GetMore(1, DroneControl.LfoRate)), 2);
        // Drawn on one, then on all
        Assert.True(_app.EditWave(Waves.FirstMoreLfo + 2, s => Waves.Flip(s)));
        Assert.Equal([0, 0, Waves.FirstMine], _app.Patch.More.Select(d => (int)d[DroneControl.LfoShape]));
        _app.ChooseWave(Waves.AllMoreLfos, Waves.FirstMine);
        Assert.All(_app.Patch.More, d => Assert.Equal(Waves.FirstMine, (int)d[DroneControl.LfoShape]));
        Assert.Equal(0, _app.WaveOf(Waves.FirstMore + 2)); // the sound's own wave is something else
        _app.SetMore(0, DroneControl.LfoWave, _app.GetMore(0, DroneControl.LfoWave));
        Assert.Equal(0, _app.WaveOf(Waves.FirstMoreLfo));
        _app.Undo();
        Assert.Equal(Waves.FirstMine, _app.WaveOf(Waves.FirstMoreLfo));
        Play(_app.Engine, 0.1f);
    }

    [Fact]
    public void ABlankSlateIsOnePureToneAndBuildsUpPlainly()
    {
        _app.Load(PresetStore.Factory.First(p => p.Name == "DEEP SPACE"));
        _app.SetDroneCount(6);
        _app.Set(ParamId.Endless, 1);
        for (int i = 0; i < 20; i++) Play(_app.Engine, 0.1f);
        string before = _app.Patch.ToJson();
        _app.StartBlank(1);
        Assert.Equal((0, 0, 2), ((int)_app.Get(ParamId.Endless), (int)_app.Get(ParamId.Play), _app.DroneCount));
        Play(_app.Engine, 3);
        var x = Play(_app.Engine, 1);
        double main = Tone(x, 220);
        Assert.True(main > 0.02, $"{main}");
        foreach (float other in new[] { 55f, 110, 330, 440, 660, 880 }) Assert.True(Tone(x, other) < main * 0.02, $"{other} Hz: {Tone(x, other) / main}");
        float[] loud = [.. x.Chunk(4800).Select(c => c.Max(MathF.Abs))];
        Assert.InRange(loud.Min() / loud.Max(), 0.98f, 1f); // it holds still
        // Added drones are the same wave, holding still, whatever they are tuned to
        _app.SetDroneCount(4);
        _app.ArrangeDrones(0);
        Assert.All(_app.Patch.More, d => Assert.Equal((1f, 0f), (d[DroneControl.Wave], d[DroneControl.VolumeDepth])));
        Play(_app.Engine, 2);
        x = Play(_app.Engine, 1);
        Assert.True(Tone(x, 440) > main * 0.2 && Tone(x, 660) > main * 0.2 && Tone(x, 550) < main * 0.02);
        Assert.True(Patch.FromJson(_app.Patch.ToJson()).Plain);
        while (_app.Patch.Name == "BLANK SLATE") _app.Undo();
        Assert.Equal(before, _app.Patch.ToJson());
    }

    [Fact]
    public void ABlankSlateIsChosenByItsWave()
    {
        foreach (var (w, h) in new[] { (411, 914), (360, 640), (640, 360), (1088, 680) })
        {
            using var bmp = new SKBitmap(w, h);
            using var c = new SKCanvas(bmp);
            void Draw() => _ui.Draw(c, w, h, default);
            void Press(string id)
            {
                Draw();
                var z = _ui.Touch.Zones.Last(z => z.Id == id);
                Assert.True(z.Area.Width >= 40 && z.Area.Height >= 23.9f, $"{id} is too small at {w}x{h}: {z.Area.Width}x{z.Area.Height}");
                var p = new SKPoint(z.Area.MidX, z.Area.MidY);
                _ui.Touch.Down(0, p); _ui.Touch.Up(0, p);
            }
            Press("more"); Press("blank"); Press("blank:3");
            Assert.Equal(("BLANK SLATE", 3), (_app.Patch.Name, _app.WaveOf(0)));
            Press("more"); Press("blank"); Press("blank-draw"); Press("wave-flip");
            Assert.True(_app.WaveOf(0) >= Waves.FirstMine); // each drawing takes the next free place
            _ui.Back();
        }
    }

    [Fact]
    public void AddingAndRemovingDoesNotClick()
    {
        var p = Quiet();
        p.More.Add(Drone(1));
        var e = new SynthEngine(1);
        e.Load(p);
        Play(e, 0.5f);
        float Jump(float[] x) => Enumerable.Range(1, x.Length - 1).Max(i => MathF.Abs(x[i] - x[i - 1]));
        float still = Jump(Play(e, 0.3f));
        p.More.Add(Drone(1));
        e.Load(p);
        { float jump = Jump(Play(e, 0.3f)); Assert.True(jump < still * 2.5f, $"{jump} {still}"); }
        p.More.RemoveRange(0, 2);
        e.Load(p);
        { float jump = Jump(Play(e, 0.3f)); Assert.True(jump < still * 2.5f, $"{jump} {still}"); }
    }

    [Fact]
    public void PresetsKeepEveryDroneAndOldOnesHaveNone()
    {
        var p = Quiet();
        for (int i = 0; i < 40; i++) p.More.Add(Drone(i + 1));
        p.More[7][DroneControl.Pan] = 0.2f;
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(40, q.More.Count);
        Assert.Equal(p.More.SelectMany(d => MoreDrone.Controls.Select(c => d[c.Id])), q.More.SelectMany(d => MoreDrone.Controls.Select(c => d[c.Id])));
        Assert.Empty(Patch.FromJson("{\"Name\":\"OLD\"}").More);
        var m = Controller.Blend(new Patch(), p, 0.5f);
        Assert.Equal(40, m.More.Count);
        Assert.InRange(m.More[0][DroneControl.Volume], 0.29f, 0.31f);
    }

    [Fact]
    public void CountLayoutsAndUndoWork()
    {
        _app.SetDroneCount(20);
        Assert.Equal(20, _app.DroneCount);
        Assert.Equal(2, MoreDrone.Ratio(_app.GetMore(0, DroneControl.Ratio)), 3);
        Assert.Equal(19, MoreDrone.Ratio(_app.GetMore(17, DroneControl.Ratio)), 2);
        for (int i = 0; i < DroneLayout.All.Length; i++) _app.ArrangeDrones(i);
        _app.SetDroneCount(100000);
        Assert.Equal(MoreDrone.MostDrones, _app.DroneCount);
        _app.Undo();
        Assert.Equal(20, _app.DroneCount);
        float a = _app.GetMore(0, DroneControl.Volume), b = _app.GetMore(5, DroneControl.Volume);
        _app.TurnMore(-1, DroneControl.Volume, 0.05f);
        _app.TurnMore(-1, DroneControl.Volume, 0.05f);
        Assert.Equal(a + 0.1f, _app.GetMore(0, DroneControl.Volume), 3);
        Assert.Equal(b + 0.1f, _app.GetMore(5, DroneControl.Volume), 3);
        _app.Undo();
        Assert.Equal(a, _app.GetMore(0, DroneControl.Volume), 3);
        _app.TypeMore(3, DroneControl.Ratio, "7/4");
        Assert.Equal(1.75f, MoreDrone.Ratio(_app.GetMore(3, DroneControl.Ratio)), 3);
        _app.TypeMore(3, DroneControl.Pitch, "432 Hz");
        Assert.Equal(432f, Params.PitchHz(_app.GetMore(3, DroneControl.Pitch)), 1);
    }

    [Fact]
    public void TheirWavesCanBeDrawn()
    {
        _app.SetDroneCount(4);
        Assert.True(_app.EditWave(Waves.FirstMore + 1, s => Waves.Draw(s, 0.2f, 1, 0.5f, -1)));
        Assert.Equal(Waves.FirstMine, _app.WaveOf(Waves.FirstMore + 1));
        Assert.Equal(0, _app.WaveOf(Waves.FirstMore));
        // The next one gets a place of its own
        Assert.True(_app.EditWave(0, s => Waves.Flip(s)));
        Assert.Equal(Waves.FirstMine + 1, _app.WaveOf(0));
        Play(_app.Engine, 0.1f);
    }

    [Fact]
    public void DronesRestWhenTheDeviceIsTooSlowAndComeBack()
    {
        var bank = new DroneBank(SynthEngine.SampleRate) { Adapt = true };
        bank.Set([.. Enumerable.Range(0, 60).Select(_ => new MoreDrone())]);
        void Work(double load, int ms)
        {
            long until = Environment.TickCount64 + ms;
            while (Environment.TickCount64 < until) { bank.Took((long)(load * System.Diagnostics.Stopwatch.Frequency / 100), SynthEngine.SampleRate / 100); Thread.Sleep(5); }
        }
        Work(1.2, 2500);
        int few = bank.Sounding;
        Assert.InRange(few, 1, 50);
        bank.Set([.. Enumerable.Range(0, 5).Select(_ => new MoreDrone())]);
        Assert.Equal(5, bank.Sounding);
    }

    // ---- Standing waves -------------------------------------------------------------------------------------

    private static StandingWave.Result Find(params float[] hz)
    {
        var x = new float[StandingWave.Window];
        for (int i = 0; i < x.Length; i++) for (int k = 0; k < hz.Length; k++) x[i] += 0.3f * MathF.Sin((float)(Math.Tau * hz[k] * i / StandingWave.Rate % Math.Tau) + k);
        return new StandingWave().Find(x);
    }

    [Theory]
    [InlineData(110f, 110f)] [InlineData(55f, 110f, 165f)] [InlineData(10f, 20f, 30f, 50f)] [InlineData(36.7f, 110.1f, 146.8f)]
    public void FindsTheSharedRepeat(float expected, params float[] hz)
    {
        var r = Find(hz);
        Assert.True(r.Found, $"{r}");
        Assert.Equal(expected, r.Hz, 0.02f * expected);
    }

    [Fact]
    public void SaysSoWhenThereIsNone()
    {
        Assert.False(Find(110f, 110f * 1.41421f, 110f * 1.61803f, 110f * 2.71828f).Found);
        var noise = new float[StandingWave.Window];
        var random = new Random(3);
        for (int i = 0; i < noise.Length; i++) noise[i] = random.NextSingle() - 0.5f;
        Assert.False(new StandingWave().Find(noise).Found);
        Assert.False(new StandingWave().Find(new float[StandingWave.Window]).Heard);
    }

    [Fact]
    public void TuningTheDronesMakesOne()
    {
        var p = Quiet();
        p[ParamId.Volume1] = 0.6f;
        p[ParamId.Cutoff1] = 1;
        foreach (float r in new[] { 1.47f, 2.04f, 2.93f }) p.More.Add(Drone(r));
        _app.Load(p);
        StandingWave.Result Listen()
        {
            Play(_app.Engine, 2.5f);
            var x = new float[StandingWave.Window];
            _app.Engine.ScopeDrones.Latest(x);
            return new StandingWave().Find(x);
        }
        Assert.False(Listen().Found);
        _app.TuneToStandingWave();
        Assert.Equal([1.5f, 2f, 3f], _app.Patch.More.Select(d => MathF.Round(MoreDrone.Ratio(d[DroneControl.Ratio]), 3)));
        var found = Listen();
        Assert.True(found.Found, $"{found}");
        Assert.Equal(55, found.Hz, 0.5f);
        _app.Undo();
        Assert.Equal(1.47f, MoreDrone.Ratio(_app.GetMore(0, DroneControl.Ratio)), 3);
    }

    // ---- The page -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(914, 411)] [InlineData(640, 360)] [InlineData(800, 1280)] [InlineData(1088, 680)]
    public void ThePageFitsAndEveryControlIsThere(float w, float h)
    {
        (_w, _h) = (w, h);
        _app.SetDroneCount(30);
        _ui.Show(0, 2);
        var seen = new HashSet<string>();
        void Look()
        {
            Frame();
            foreach (var z in _ui.Touch.Zones)
            {
                Assert.True(new SKRect(-0.5f, -0.5f, w + 0.5f, h + 0.5f).Contains(z.Area), $"{z.Id} is off the screen: {z.Area}");
                Assert.True(z.Area.Width >= 23.9f && z.Area.Height >= 23.9f, $"{z.Id} is too small: {z.Area.Width:0}x{z.Area.Height:0}");
                if (z.Id.StartsWith("more:")) seen.Add(z.Id.Split(':')[1]);
            }
        }
        Look();
        Tap("more:Tuning:0");
        Look();
        if (_w < _h) { Tap("more-motion"); Look(); Tap("more:LfoTiming:1"); Look(); Tap("more-lfo-draw"); Look(); _ui.Back(); Tap("more-sound"); }
        else { Tap("more:LfoTiming:1"); Look(); Tap("more-lfo-draw"); Look(); _ui.Back(); }
        Tap("more-strip"); // one of them
        Look();
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "more-wave");
        Tap("more-wave");
        Look();
        seen.Add("Wave");
        seen.Add("LfoShape");
        _ui.Show(0, 2);
        Assert.Empty(MoreDrone.Controls.Select(c => c.Id.ToString()).Except(seen));
        Tap("arrange");
        Tap("layout:1");
        Assert.Equal(1.5f, MoreDrone.Ratio(_app.GetMore(0, DroneControl.Ratio)), 3);
        _ui.Back();
        _typed = "64";
        Tap("drone-count");
        Assert.Equal(64, _app.DroneCount);
        Tap("standing");
        for (int i = 0; i < 3; i++) { Play(_app.Engine, 0.3f); Look(); }
        Tap("standing-tune");
        Look();
    }
}
