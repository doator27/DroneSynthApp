using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Tests;

public sealed class TypedTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "drone-typed-" + Guid.NewGuid());
    private readonly Controller _app;
    private readonly PhoneApp _ui;
    private readonly List<(string Title, string Text, TypedText Kind)> _asked = [];
    private string? _answer;
    private long _time = 1000;

    private sealed class Host(TypedTests t) : IPhoneHost
    {
        public string AudioStatus => "";
        public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) { t._asked.Add((title, text, kind)); if (t._answer is { } a) done(a); }
    }

    public TypedTests()
    {
        _app = new(new SynthEngine(1), new PresetStore(_dir));
        _ui = new(_app, new Host(this));
        _ui.Touch.Clock = () => _time;
    }
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private void Frame() { using var bmp = new SKBitmap(411, 914); using var c = new SKCanvas(bmp); _ui.Draw(c, 411, 914, default); }
    private void Tap(string id)
    {
        Frame();
        var z = _ui.Touch.Zones.Last(z => z.Id == id);
        var p = new SKPoint(z.Area.MidX, z.Area.MidY);
        _ui.Touch.Down(0, p); _time += 50; _ui.Touch.Up(0, p);
    }
    private void Wait(int ms) { _time += ms; Frame(); }

    [Fact]
    public void EveryKnobReadsBackWhatItShows()
    {
        foreach (var info in Params.All.Where(p => p.Options is null))
            for (float v = 0; v <= 1; v += 0.0625f) Check(Typed.Of(info.Id), v, info.Id.ToString());
        foreach (var info in MoreDrone.Controls.Where(c => c.Options is null))
            for (float v = 0; v <= 1; v += 0.0625f) Check(Typed.Of(info.Id), v, "More " + info.Id);

        static void Check(Typed t, float v, string name)
        {
            Assert.True(t.TryKnob(t.Text(v), out float back), $"{name}: {t.Text(v)} of {t.Range}");
            Assert.True(MathF.Abs(t.To(back) - t.To(v)) <= MathF.Max(0.006f * MathF.Abs(t.To(v)), 0.006f), $"{name}: {t.Text(v)} came back as {t.To(back)}");
        }
    }

    [Theory]
    [InlineData(ParamId.Pitch1, "440", 440)]
    [InlineData(ParamId.Pitch1, "1.2k", 1200)]
    [InlineData(ParamId.Cutoff1, "2,5 kHz", 2500)]
    [InlineData(ParamId.DelayTime, "0.25 s", 250)]
    [InlineData(ParamId.DelayTime, "250", 250)]
    [InlineData(ParamId.MorphTime, "2 min", 120)]
    [InlineData(ParamId.OscDepth1, "-40", -40)]
    [InlineData(ParamId.Reso1, "35%", 35)]
    [InlineData(ParamId.GroupLevel1, "-6", -6)]
    [InlineData(ParamId.LfoRatio, "3/2", 1.5)]
    public void NumbersAreReadInTheirUnit(ParamId id, string text, double expected)
    {
        _app.Type(id, text);
        Assert.InRange(Typed.Of(id).To(_app.Get(id)), expected - Math.Abs(expected) * 0.001, expected + Math.Abs(expected) * 0.001);
    }

    [Theory]
    [InlineData("")]
    [InlineData("loud")]
    [InlineData("99999")]
    [InlineData("-5")]
    [InlineData("440 ms")]
    [InlineData("NaN")]
    public void OtherTextChangesNothing(string text)
    {
        float before = _app.Get(ParamId.Pitch1);
        _app.Type(ParamId.Pitch1, text);
        Assert.Equal(before, _app.Get(ParamId.Pitch1));
        Assert.Contains("Hz", _app.Message);
    }

    [Fact]
    public void OneTapAsksAndTwoReset()
    {
        _app.Type(ParamId.Cutoff1, "800");
        _answer = "440";
        Tap("Pitch1");
        Frame();
        Assert.Empty(_asked); // a second tap may still follow
        Wait(400);
        Assert.Equal(TypedText.Number, Assert.Single(_asked).Kind);
        Assert.Equal(440, Params.PitchHz(_app.Get(ParamId.Pitch1)), 1);
        Wait(400);
        Assert.Single(_asked);

        Tap("Cutoff1"); Tap("Cutoff1");
        Wait(400);
        Assert.Single(_asked);
        Assert.Equal(Params.Get(ParamId.Cutoff1).Default, _app.Get(ParamId.Cutoff1));

        // Tapping a knob and going on to turn one doesn't ask
        Tap("Pitch1");
        var z = _ui.Touch.Zones.Last(z => z.Id == "Pitch1").Area;
        _ui.Touch.Down(0, new(z.MidX, z.MidY)); _ui.Touch.Move(0, new(z.MidX, z.MidY - 30));
        Wait(400);
        _ui.Touch.Up(0, new(z.MidX, z.MidY - 30));
        Wait(400);
        Assert.Single(_asked);
    }

    [Fact]
    public void TheAddedDronesKnobsAreTypedToo()
    {
        _app.SetDroneCount(5);
        _ui.Show(0, 2);
        _answer = "3/2";
        Tap("more:Ratio"); Wait(400);
        Assert.Equal(TypedText.Ratio, _asked[^1].Kind);
        Assert.All(_app.Patch.More, d => Assert.Equal(1.5f, MoreDrone.Ratio(d[DroneControl.Ratio]), 3));
        _answer = "2k";
        Tap("more:Cutoff"); Wait(400);
        Assert.All(_app.Patch.More, d => Assert.Equal(2000f, Params.CutoffHz(d[DroneControl.Cutoff]), 0));
        _answer = "-50";
        Tap("more:Pan"); Wait(400);
        Assert.All(_app.Patch.More, d => Assert.Equal(0.25f, d[DroneControl.Pan], 3));
    }

    [Fact]
    public void TheFineControlSheetTakesANumber()
    {
        Frame();
        var z = _ui.Touch.Zones.Last(z => z.Id == "Pitch1").Area;
        _ui.Touch.Down(0, new(z.MidX, z.MidY));
        Wait(600);
        _ui.Touch.Up(0, new(z.MidX, z.MidY));
        _answer = "330";
        Tap("type-value");
        Assert.Equal(330, Params.PitchHz(_app.Get(ParamId.Pitch1)), 1);
    }
}
