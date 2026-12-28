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
        public void AskText(string title, string text, Action<string> done) { if (t._typed is not null) done(t._typed); }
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
        if (_w < _h) { Tap("more-motion"); Look(); Tap("more-sound"); }
        Tap("more-strip"); // one of them
        Look();
        Assert.Contains(_ui.Touch.Zones, z => z.Id == "more-wave");
        Tap("more-wave");
        Look();
        seen.Add("Wave");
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
