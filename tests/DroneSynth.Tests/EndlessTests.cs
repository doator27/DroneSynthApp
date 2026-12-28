using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

/// <summary>Music that makes itself up.</summary>
public sealed class EndlessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-endless-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    /// <summary>Fast, so that a lot happens in little time.</summary>
    private static Patch Quick(int scale = 3, int root = 9, bool wander = false)
    {
        var p = new Patch();
        p[ParamId.Scale] = scale; p[ParamId.ScaleRoot] = root; p[ParamId.Tempo] = Params.Get(ParamId.Tempo).Max;
        p[ParamId.Endless] = p[ParamId.Play] = 1; p[ParamId.EndlessPace] = 1; p[ParamId.EndlessBusy] = 0.6f; p[ParamId.EndlessKey] = wander ? 1 : 0;
        return p;
    }

    /// <summary>Plays for a while and calls back at the start of each bar, once it is written.</summary>
    private static void Bars(SynthEngine e, int bars, Action<Pattern, int> bar)
    {
        var b = new float[960];
        for (int seen = -1, n = 0, i = 0; n < bars; i++)
        {
            Assert.True(i < 200_000);
            e.Process(b);
            Assert.All(b, x => Assert.True(float.IsFinite(x)));
            if (e.Groove.PlayingPattern >= 0 || e.Groove.Step < 0 || e.Groove.PatternBar == seen) continue;
            seen = e.Groove.PatternBar;
            bar(e.Groove.Current, seen * Groove.Ticks);
            n++;
        }
    }

    [Theory]
    [InlineData(3, 9)]
    [InlineData(6, 1)]
    [InlineData(20, 6)]
    [InlineData(39, 11)]
    public void EveryNoteIsInTheChosenKey(int scale, int root)
    {
        var e = new SynthEngine(scale);
        e.Load(Quick(scale, root));
        int notes = 0;
        Bars(e, 40, (p, from) =>
        {
            for (int t = from; t < from + Groove.Ticks; t++)
                for (int l = 0; l < Groove.LineCount; l++)
                    foreach (byte n in p.Ticks[l, t].All()) { notes++; Assert.Equal(n, Scales.SnapMidi(n, scale, root)); }
        });
        Assert.True(notes > 60, $"only {notes} notes");
        Assert.Equal((scale, root), (e.Endless.Scale, e.Endless.Root));
    }

    [Fact]
    public void ItChangesLittleByLittleAndDoesNotRepeat()
    {
        var e = new SynthEngine(5);
        e.Load(Quick());
        var bars = new List<string>();
        var sounds = new HashSet<string>();
        float biggest = 0;
        var before = new float[Endless.PartNames.Length];
        Bars(e, 100, (p, from) =>
        {
            bars.Add(string.Join(' ', Enumerable.Range(from, Groove.Ticks).Select(t => $"{p.Ticks[1, t].Note}{p.Ticks[2, t].Note}")));
            for (int i = 0; i < before.Length; i++)
            {
                if (e.Endless.SoundOf(i) is { } s) sounds.Add(i + s);
                biggest = Math.Max(biggest, Math.Abs(e.Endless.Presence(i) - before[i]));
                before[i] = e.Endless.Presence(i);
            }
        });
        Assert.True(bars.Distinct().Count() > 60, $"{bars.Distinct().Count()} different bars");
        Assert.True(sounds.Count > 12, $"{sounds.Count} sounds");
        Assert.InRange(biggest, 0.05f, 0.5f); // instruments fade, never jump
    }

    [Fact]
    public void WanderingVisitsOtherKeysAndNoKeyFindsItsOwn()
    {
        var e = new SynthEngine(3);
        e.Load(Quick(wander: true));
        var keys = new HashSet<string>();
        Bars(e, 120, (_, _) => keys.Add(e.Endless.KeyName));
        Assert.Contains("A Minor", keys);
        Assert.True(keys.Count >= 3, string.Join(", ", keys));

        e = new SynthEngine(3);
        e.Load(Quick(0));
        Bars(e, 2, (_, _) => { });
        Assert.True(e.Endless.Scale >= 2);
    }

    [Fact]
    public void ANewKeyIsTakenUpAtTheNextBar()
    {
        var e = new SynthEngine(3);
        var p = Quick();
        p[ParamId.EndlessPace] = 0;
        e.Load(p);
        Bars(e, 3, (_, _) => { });
        e.SetParam(ParamId.ScaleRoot, 2);
        bool chord = false;
        Bars(e, 2, (q, from) => chord = q.Ticks[2, from].IsChord);
        Assert.True(chord);
        Assert.Equal("D Minor", e.Endless.KeyName);
    }

    [Fact]
    public void ItStaysAtAPleasantLevelOverAnySound()
    {
        Parallel.ForEach(PresetStore.Factory, preset =>
        {
            var e = new SynthEngine(7);
            var p = preset.Clone();
            p[ParamId.Endless] = p[ParamId.Play] = 1;
            e.Load(p);
            var b = new float[96000];
            for (int s = 0; s < 24; s++)
            {
                e.Process(b);
                float rms = MathF.Sqrt(b.Average(x => x * x)), peak = b.Max(MathF.Abs);
                if (s < 3) continue;
                Assert.True(rms > 0.004f, $"{preset.Name} is silent at {s} s: {rms}");
                Assert.True(rms < 0.6f, $"{preset.Name} is too loud at {s} s: {rms}");
            }
        });
    }

    [Fact]
    public void TheUsersMusicIsLeftAloneAndComesBack()
    {
        using var app = new Controller(new SynthEngine(2), new PresetStore(_dir));
        app.Load(PresetStore.Factory.First(f => f.Name == "NIGHT TRAIN"));
        app.Set(ParamId.Play, 1);
        string before = app.Patch.ToJson();
        app.Set(ParamId.Endless, 1);
        var b = new float[96000];
        for (int i = 0; i < 12; i++) { app.Engine.Process(b); app.Update(); }
        Assert.Equal(-1, app.Engine.Groove.PlayingPattern);
        app.Set(ParamId.Endless, 0);
        Assert.Equal(1, app.Get(ParamId.Play)); // it was playing before
        Assert.Equal(before, app.Patch.ToJson());
        for (int i = 0; i < 4; i++) app.Engine.Process(b);
        Assert.True(app.Engine.Groove.PlayingPattern >= 0);

        app.Set(ParamId.Endless, 1);
        app.Load(PresetStore.Factory[0]); // another sound under the same music
        Assert.Equal((1f, 1f), (app.Get(ParamId.Endless), app.Get(ParamId.Play)));
        app.Set(ParamId.Play, 0);
        Assert.Equal(0, app.Get(ParamId.Endless));
    }
}
