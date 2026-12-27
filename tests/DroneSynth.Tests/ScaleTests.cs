using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

public sealed class ScaleTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-scales-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    [Fact]
    public void EveryScaleIsWellFormedAndDifferent()
    {
        Assert.Equal(["OFF", "CHROM", "MAJOR", "MINOR", "DORIA", "PENT+", "PENT-", "5THS"], Scales.Names[..8]); // presets rely on the order
        Assert.Equal(Scales.All.Length, Scales.Names.Distinct().Count());
        foreach (var s in Scales.All.Skip(1))
        {
            Assert.Equal(0, s.Notes[0]);
            Assert.Equal(s.Notes.Distinct().Order(), s.Notes);
            Assert.True(s.Notes[^1] < 12 && s.Code.Length <= 5 && s.From.Length > 0, s.Name);
            if (s.Cents is not null) Assert.Equal(s.Notes.Length, s.Cents.Length);
        }
        Assert.Equal(Scales.All.Length - 1, Scales.All.Skip(1).Select(s => string.Join(',', s.Notes) + "/" + string.Join(',', s.Cents ?? [])).Distinct().Count());
    }

    [Fact]
    public void PlayedNotesUseTheScalesOwnTuning()
    {
        float Hz(int scale, int root, int note, bool locked = true)
        {
            var p = new Patch();
            p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.LineEcho2] = p[ParamId.LineReverb2] = p[ParamId.LineReso2] = 0;
            p[ParamId.LineWave2] = 0.5f; p[ParamId.LineCutoff2] = 0.9f; p[ParamId.Scale] = scale; p[ParamId.ScaleRoot] = root; p[ParamId.KeyLock] = locked ? 0 : 1;
            var e = new SynthEngine();
            e.Load(p);
            e.Groove.Key(1, note, true);
            var b = new float[SynthEngine.SampleRate * 4];
            e.Process(b);
            var x = b.Where((_, i) => i % 2 == 0).Skip(SynthEngine.SampleRate).ToArray();
            return Enumerable.Range(1, x.Length - 1).Count(i => x[i - 1] < 0 && x[i] >= 0) * (float)SynthEngine.SampleRate / x.Length;
        }
        int rast = Array.IndexOf(Scales.Names, "RAST");
        Assert.InRange(Hz(rast, 0, 76), 638.5f, 642.5f); // half way between D#5 and E5
        Assert.InRange(Hz(rast, 2, 78), 717, 721);       // the same step from D: F# half flat
        Assert.InRange(Hz(rast, 0, 79), 782, 786);       // G as on a piano
        Assert.InRange(Hz(2, 0, 73), 521, 525);          // C# in C major goes to C
        Assert.InRange(Hz(2, 0, 73, false), 552, 557);   // and stays C# when any note goes
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void ARandomLineLeavesTheOthersAloneAndStaysInKey(int line)
    {
        var r = new Random(9);
        for (int scale = 2; scale < Scales.All.Length; scale++)
            for (int root = 0; root < 12; root++)
            {
                var p = new Pattern().Line(0, "36 - 40").Line(1, "60 - 64").Line(2, "48 - 52");
                var before = Enumerable.Range(0, 3).Select(p.LineText).ToArray();
                GrooveMaker.Line(r, p, line, scale, root);
                for (int l = 0; l < 3; l++) if (l != line) Assert.Equal(before[l], p.LineText(l));
                var notes = Enumerable.Range(0, 16).Select(i => p.Notes[line, i]).Where(n => !n.IsRest).ToList();
                Assert.NotEmpty(notes);
                Assert.All(notes, n => Assert.Equal(n.Note, Scales.SnapMidi(n.Note, scale, root)));
            }
    }

    [Fact]
    public void RandomLinesMayLeaveTheKeyOnlyWhenAllowed()
    {
        var p = new Pattern();
        int outside = 0;
        for (int i = 0; i < 20; i++)
        {
            GrooveMaker.Lines(new Random(i), p, 2, 0, true);
            foreach (var n in p.Notes) if (!n.IsRest && Scales.SnapMidi(n.Note, 2, 0) != n.Note) outside++;
        }
        Assert.True(outside > 20);
    }

    [Fact]
    public void TheSwitchRemembersTheKeyAndChoosingAScaleTurnsItOn()
    {
        using var app = new Controller(new SynthEngine(), new PresetStore(_dir));
        app.Load(new Patch());
        app.ToggleKeyLock();
        Assert.Equal(3, app.ActiveScale); // no scale yet: minor
        app.Set(ParamId.Scale, 19); app.Set(ParamId.ScaleRoot, 9);
        Assert.Equal("A Hijaz", app.KeyName);
        app.ToggleKeyLock();
        Assert.Equal((0, 61), (app.ActiveScale, app.InKey(61)));
        app.Set(ParamId.Scale, 20);
        Assert.Equal(20, app.ActiveScale);
        app.Undo();
        Assert.Equal((0, 19), (app.ActiveScale, (int)app.Get(ParamId.Scale)));
        for (int i = 0; i < 40; i++)
        {
            app.Set(ParamId.Scale, 19); app.Set(ParamId.KeyLock, 0);
            app.NewSteps();
            Assert.All(Enumerable.Range(0, 8), s => Assert.Equal(0, Scales.SnapMidi(60 + (int)app.Get(ParamId.Step1 + s) - 12, 19, 0) - (60 + (int)app.Get(ParamId.Step1 + s) - 12)));
        }
    }

    [Fact]
    public void PresetsKeepTheSwitchAndOldOnesStayLocked()
    {
        var p = new Patch();
        p[ParamId.Scale] = 30; p[ParamId.KeyLock] = 1;
        Assert.Equal(p.Values, Patch.FromJson(p.ToJson()).Values);
        Assert.Equal(3, Scales.Active(Patch.FromJson("""{"Values":{"Scale":3}}""").Values));
    }
}
