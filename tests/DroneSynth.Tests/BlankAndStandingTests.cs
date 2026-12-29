using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Tests;

/// <summary>Any number of drones, and the standing wave they may share.</summary>
// The current theme is shared, so classes that open the interface take turns.
[Collection("Interface")]
public sealed class BlankAndStandingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-more-" + Guid.NewGuid().ToString("N"));
    private readonly Controller _app;
    private readonly PhoneApp _ui;
    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(1300, 1300));
    private float _w = 411, _h = 914;

    private sealed class Host : IPhoneHost
    {
        public string AudioStatus => "48 kHz";
        public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) { }
    }

    public BlankAndStandingTests()
    {
        _app = new Controller(new SynthEngine(1), new PresetStore(_dir));
        _app.Load(Quiet());
        _ui = new PhoneApp(_app, new Host());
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
    public void ABlankSlateIsOnePureToneAndBuildsUp()
    {
        _app.Load(PresetStore.Factory.First(p => p.Name == "DEEP SPACE"));
        _app.Set(ParamId.Endless, 1);
        for (int i = 0; i < 20; i++) Play(_app.Engine, 0.1f);
        string before = _app.Patch.ToJson();
        _app.StartBlank(1);
        Assert.Equal((0, 0), ((int)_app.Get(ParamId.Endless), (int)_app.Get(ParamId.Play)));
        Play(_app.Engine, 3);
        var x = Play(_app.Engine, 1);
        double main = Tone(x, 220);
        Assert.True(main > 0.02, $"{main}");
        foreach (float other in new[] { 55f, 110, 330, 440, 660, 880 }) Assert.True(Tone(x, other) < main * 0.02, $"{other} Hz: {Tone(x, other) / main}");
        float[] loud = [.. x.Chunk(4800).Select(c => c.Max(MathF.Abs))];
        Assert.InRange(loud.Min() / loud.Max(), 0.98f, 1f); // it holds still
        // Drone II joins in with the same plain wave
        _app.Type(ParamId.Pitch2, "440");
        _app.Type(ParamId.Volume2, "60");
        Play(_app.Engine, 2);
        x = Play(_app.Engine, 1);
        Assert.True(Tone(x, 440) > main * 0.5 && Tone(x, 220) > main * 0.5 && Tone(x, 660) < main * 0.02);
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
        p[ParamId.Volume2] = 0.6f;
        p[ParamId.Cutoff2] = 1;
        p[ParamId.Pitch2] = Params.ExpInverse(110 * 1.47f, Params.PitchMin, Params.PitchMax);
        _app.Load(p);
        StandingWave.Result Listen()
        {
            Play(_app.Engine, 2.5f);
            var x = new float[StandingWave.Window];
            _app.Engine.ScopeDrones.Latest(x);
            return new StandingWave().Find(x);
        }
        Assert.True(Listen().Hz < 20); // two steady tones nearly always repeat in the end, but slowly
        _app.TuneToStandingWave();
        Assert.Equal(165, Params.PitchHz(_app.Get(ParamId.Pitch2)), 0.1f);
        var found = Listen();
        Assert.True(found.Found, $"{found}");
        Assert.Equal(55, found.Hz, 0.5f);
        _app.Undo();
        Assert.Equal(110 * 1.47f, Params.PitchHz(_app.Get(ParamId.Pitch2)), 0.1f);
    }

    [Fact]
    public void PresetsWithMoreDronesFromEarlierVersionsStillLoad()
    {
        string text = Quiet().ToJson();
        text = text[..text.LastIndexOf('}')].TrimEnd() + ", \"More\": [{ \"Volume\": 0.6, \"Ratio\": 0.5 }], \"Plain\": true }";
        var p = Patch.FromJson(text);
        Assert.Equal(110, Params.PitchHz(p[ParamId.Pitch1]), 0.1f);
        _app.Load(p);
        Play(_app.Engine, 2);
        Assert.True(Play(_app.Engine, 0.5f).Max(MathF.Abs) < 0.001f); // both drones are down, so nothing plays unseen
    }

    [Theory]
    [InlineData(411, 914)] [InlineData(360, 640)] [InlineData(914, 411)] [InlineData(1088, 680)]
    public void TheStandingWaveIsAVisualizer(float w, float h)
    {
        (_w, _h) = (w, h);
        _app.Load(PresetStore.Factory.First(p => p.Name == "DEEP SPACE"));
        Tap("more"); Tap("full");
        for (int i = 0; i < 20 && _app.Settings.Visualizer != nameof(DisplayMode.Standing); i++) Tap("visual-next");
        float before = _app.Get(ParamId.Pitch2);
        for (int i = 0; i < 3; i++) { Play(_app.Engine, 0.3f); Frame(); }
        Tap("standing-tune");
        Assert.NotEqual(before, _app.Get(ParamId.Pitch2));
    }
}
