using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Tests;

[Collection("Interface")]
public class CirclesTests
{
    private readonly SynthEngine _engine = new();
    private static float Loud(SynthEngine e, int track)
    {
        var x = new float[4096];
        e.Tracks.Read(track, e.Tracks.Now, x);
        return x.Max(MathF.Abs);
    }
    private void Play(float seconds) { var b = new float[960]; for (int i = 0; i < seconds * 100; i++) _engine.Process(b); }

    [Fact]
    public void EveryInstrumentIsHeardByItself()
    {
        _engine.SetParam(ParamId.Volume1, 0.7f);
        _engine.SetParam(ParamId.Volume2, 0);
        _engine.SetParam(ParamId.DelayMix, 0.5f);
        Play(1);
        Assert.True(Loud(_engine, Mix.Drones) > 0.01f);
        Assert.True(Loud(_engine, Mix.Drones + 1) < 0.001f);
        _engine.SetParam(ParamId.Volume1, 0);
        _engine.SetParam(ParamId.Volume2, 0.7f);
        Play(1);
        Assert.True(Loud(_engine, Mix.Drones) < 0.001f); // not the other one's, nor their echo
        Assert.True(Loud(_engine, Mix.Drones + 1) > 0.01f);
        _engine.SetParam(ParamId.Volume1, 0.7f);
        _engine.Groove.Audition(Groove.Kick);
        _engine.Groove.Key(1, 69, true);
        Play(0.3f);
        Assert.True(Loud(_engine, Groove.Kick) > 0.01f);
        Assert.True(Loud(_engine, Mix.Lines + 1) > 0.01f);
        Assert.Equal(0f, Loud(_engine, Groove.Snare));
        Assert.Equal(0f, Loud(_engine, Mix.Lines));
        _engine.SetParam(ParamId.GroupMute1, 1); // the drones' group
        Play(1);
        Assert.True(Loud(_engine, Mix.Drones) < 1e-3f);
        Assert.True(Loud(_engine, Mix.Drones + 1) < 1e-3f);
    }

    [Fact]
    public void ThereIsACircleForEachInstrumentThatPlays()
    {
        using var app = new Controller(_engine, new PresetStore(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())));
        var display = new Display(_engine) { Mode = DisplayMode.Circles };
        using var bmp = new SKBitmap(400, 500);
        using var canvas = new SKCanvas(bmp);
        var kit = new Kit(app, new TouchInput()) { Canvas = canvas };
        void Watch() { for (int i = 0; i < 20; i++) { Play(0.03f); Thread.Sleep(10); display.Draw(kit, new(0, 0, 400, 500), DisplayMode.Circles, SKColors.Aqua); } }
        app.Set(ParamId.Volume1, 0);
        app.Set(ParamId.Volume2, 0);
        Play(1);
        Watch();
        Assert.Empty(display.InCircles);
        app.Set(ParamId.Volume1, 0.7f);
        _engine.Groove.Audition(Groove.Kick);
        _engine.Groove.Audition(Groove.Crash);
        Watch();
        Assert.Equal([Groove.Kick, Groove.Crash, Mix.Drones], display.InCircles);
    }
}
