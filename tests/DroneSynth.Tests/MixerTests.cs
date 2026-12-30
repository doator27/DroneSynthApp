using DroneSynth.Core;
using Xunit;

namespace DroneSynth.Tests;

public sealed class MixerTests
{
    private const ParamId Lead = ParamId.TrackGroup1 + Mix.Lines + 1;

    /// <summary>Nothing sounding: drones down and no effects, so one instrument at a time can be measured.</summary>
    private static Patch Quiet(bool play = false)
    {
        var p = new Patch();
        p[ParamId.Volume1] = p[ParamId.Volume2] = p[ParamId.DelayMix] = p[ParamId.ReverbMix] = p[ParamId.DrumReverb] = 0;
        for (int l = 0; l < 3; l++) p[ParamId.LineEcho1 + l * Params.LineStride] = p[ParamId.LineReverb1 + l * Params.LineStride] = 0;
        p[ParamId.PhonesVolume] = 1; p[ParamId.Analog] = 0; p[ParamId.Tempo] = 80; p[ParamId.Play] = play ? 1 : 0;
        return p;
    }

    private static Patch Drones()
    {
        var p = Quiet();
        p[ParamId.Volume1] = p[ParamId.Volume2] = 0.6f;
        p[ParamId.Pitch1] = Params.ExpInverse(100, Params.PitchMin, Params.PitchMax); p[ParamId.Pitch2] = Params.ExpInverse(500, Params.PitchMin, Params.PitchMax);
        return p;
    }

    private static (float[] L, float[] R) Run(SynthEngine e, float seconds)
    {
        var b = new float[(int)(seconds * SynthEngine.SampleRate) * 2];
        for (int i = 0; i < b.Length; i += 960) e.Process(b.AsSpan(i, Math.Min(960, b.Length - i)));
        return (b.Where((_, i) => i % 2 == 0).ToArray(), b.Where((_, i) => i % 2 == 1).ToArray());
    }
    private static (float[] L, float[] R) Play(Patch p, float seconds = 1.5f, float skip = 0.5f)
    {
        var e = new SynthEngine();
        e.Load(p);
        Run(e, skip);
        return Run(e, seconds);
    }
    private static float Rms(float[] x) => MathF.Sqrt(x.Sum(v => v * v) / x.Length);

    [Fact]
    public void LevelMuteAndSolo()
    {
        var p = Drones();
        float full = Rms(Play(p).L);
        p[ParamId.GroupLevel1] = 0.375f; // half way to its mark: a quarter of the level
        Assert.InRange(Rms(Play(p).L) / full, 0.24f, 0.26f);
        p[ParamId.GroupLevel1] = 0.75f; p[ParamId.GroupMute1] = 1;
        Assert.True(Rms(Play(p).L) < 1e-4f);
        p[ParamId.GroupMute1] = 0; p[ParamId.GroupSolo2] = 1;
        Assert.True(Rms(Play(p).L) < 1e-4f);
        p[ParamId.GroupSolo2] = 0; p[ParamId.GroupSolo6] = 1; // empty: silences nothing
        Assert.InRange(Rms(Play(p).L) / full, 0.99f, 1.01f);
    }

    [Fact]
    public void PanAndFilterSweep()
    {
        var p = Drones();
        p[ParamId.Volume2] = 0; p[ParamId.Pitch1] = Params.ExpInverse(300, Params.PitchMin, Params.PitchMax);
        float full = Rms(Play(p).L);
        p[ParamId.GroupPan1] = 1;
        var (l, r) = Play(p);
        Assert.True(Rms(l) < 1e-4f); Assert.InRange(Rms(r) / full, 0.99f, 1.01f);
        p[ParamId.GroupPan1] = 0.5f;
        foreach (float end in new[] { 0f, 1f }) { p[ParamId.GroupFilter1] = end; Assert.True(Rms(Play(p).L) < full * 0.3f, $"filter at {end}"); }
    }

    [Fact]
    public void DroneSplitIntoTwoGroupsCanBePlacedApart()
    {
        var p = Drones();
        p[ParamId.DelayMix] = 0.4f; p[ParamId.ReverbMix] = 0.4f;
        float together = Rms(Play(p, 2, 2).L);
        p[ParamId.TrackGroup1 + Mix.Drones + 1] = 5;
        Assert.InRange(Rms(Play(p, 2, 2).L) / together, 0.85f, 1.15f); // moving one doesn't change the sound
        p[ParamId.GroupMute1] = 1;
        var alone = Play(p, 1, 2).L;
        Assert.InRange(Enumerable.Range(1, alone.Length - 1).Count(i => alone[i - 1] < 0 && alone[i] >= 0), 450, 1100); // only the 500 Hz one
        p[ParamId.GroupMute6] = 1;
        Assert.True(Rms(Play(p, 1, 2).L) < 1e-4f);
    }

    [Fact]
    public void JoiningTheDronesAgainDoesNotClickOrRing()
    {
        var p = Drones();
        p[ParamId.TrackGroup1 + Mix.Drones + 1] = 5;
        var e = new SynthEngine();
        e.Load(p); Run(e, 1);
        e.SetParam(ParamId.TrackGroup1 + Mix.Drones + 1, 0); Run(e, 11);
        e.SetParam(ParamId.GroupMute1, 1); Run(e, 1);
        Assert.True(Rms(Run(e, 0.5f).L) < 1e-4f);
    }

    [Fact]
    public void RandomPanPutsEveryHitSomewhereNew()
    {
        var p = Quiet(true);
        p.Groove[0].Drum(0, "X...");
        float Side(float[] l, float[] r) => (Rms(r) - Rms(l)) / (Rms(r) + Rms(l));
        List<float> Places(float amount)
        {
            p[ParamId.GroupSpread2] = amount;
            var (l, r) = Play(p, 8, 0);
            return Enumerable.Range(0, 16).Select(i => (i * 24000 + 480)..(i * 24000 + 6000)).Select(x => Side(l[x], r[x])).ToList();
        }
        Assert.All(Places(0), s => Assert.InRange(s, -0.001f, 0.001f));
        var wide = Places(1);
        Assert.True(wide.Max() > 0.15f && wide.Min() < -0.15f, string.Join(' ', wide));
        Assert.True(wide.Distinct().Count() > 12);
    }

    [Fact]
    public void PumpDucksTheGroupButNotTheKick()
    {
        var p = Drones();
        p[ParamId.Play] = 1;
        p.Groove[0].Drum(0, "X...............");
        p[ParamId.DrumOn1] = 1; // silent kick
        p[ParamId.GroupPump1] = 1;
        var l = Play(p, 3, 0).L; // the second bar starts at 2 s
        Assert.True(Rms(l[96480..97920]) < Rms(l[60000..90000]) * 0.25f);
        p[ParamId.GroupPump1] = 0; p[ParamId.Volume1] = p[ParamId.Volume2] = 0; p[ParamId.DrumOn1] = 0;
        float kick = Rms(Play(p, 0.4f, 0).L);
        p[ParamId.GroupPump2] = 1;
        Assert.InRange(Rms(Play(p, 0.4f, 0).L) / kick, 0.99f, 1.01f);
    }

    [Fact]
    public void DriveAddsLoudnessWithoutBlowingUp()
    {
        var p = Quiet(true);
        p.Groove[0].Drum(6, "x...");
        float dry = Rms(Play(p).L);
        p[ParamId.GroupDrive2] = 1;
        var l = Play(p).L;
        Assert.True(Rms(l) > dry * 1.5f);
        Assert.True(l.Max(MathF.Abs) <= 1f);
    }

    [Theory]
    [InlineData(ParamId.GroupEcho4)] [InlineData(ParamId.GroupReverb4)]
    public void SendsReachTheSharedEffectsAndTheTailOutlastsAMute(ParamId send)
    {
        var p = Quiet();
        p[ParamId.LineDecay2] = 0.1f; p[ParamId.EchoTime] = 3;
        float Tail(float amount)
        {
            p[send] = amount;
            var e = new SynthEngine();
            e.Load(p); Run(e, 0.3f);
            e.Groove.Key(1, 60, true); Run(e, 0.1f);
            e.Groove.Key(1, 60, false); e.SetParam(ParamId.GroupMute4, 1); Run(e, 0.2f);
            return Rms(Run(e, 0.6f).L);
        }
        float none = Tail(0);
        Assert.True(none < 1e-4f, $"{none}");
        Assert.True(Tail(1) > 1e-3f);
    }

    [Fact]
    public void AnInstrumentFollowsItsNewGroup()
    {
        var p = Quiet();
        p[Lead] = 4; p[ParamId.GroupMute4] = 1; // out of the muted group
        var e = new SynthEngine();
        e.Load(p); e.Groove.Key(1, 60, true); Run(e, 0.2f);
        Assert.True(Rms(Run(e, 0.3f).L) > 0.01f);
        e.SetParam(ParamId.GroupMute5, 1); Run(e, 0.2f);
        Assert.True(Rms(Run(e, 0.3f).L) < 1e-4f);
    }

    [Theory]
    [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void EveryExtremeStaysCleanAndTurningKnobsDoesNotBreakIt(int seed)
    {
        var r = new Random(seed);
        var e = new SynthEngine();
        e.Load(PresetStore.Factory.First(x => x.Name == "NIGHT TRAIN"));
        for (int i = 0; i < 300; i++)
        {
            for (int k = 0; k < 6; k++)
            {
                var id = (ParamId)r.Next((int)ParamId.TrackGroup1, (int)ParamId.KeyLock + 1);
                e.SetParam(id, r.Next(3) / 2f * Params.Get(id).Max);
            }
            var (left, right) = Run(e, 0.03f);
            Assert.All(left.Concat(right), v => Assert.True(MathF.Abs(v) <= 1f));
        }
        for (var id = ParamId.TrackGroup1; id <= ParamId.GroupSolo6; id++) e.SetParam(id, Params.Get(id).Default); // whatever happened, it recovers
        Run(e, 0.5f);
        Assert.True(Rms(Run(e, 1).L) > 1e-3f, "went silent");
    }

    [Fact]
    public void GroupsAreSavedAndOldPresetsGetTheNeutralMix()
    {
        var p = new Patch();
        p.GroupNames[4] = "Low end"; p[ParamId.TrackGroup1] = 4; p[ParamId.GroupEcho5] = 0.3f;
        var q = Patch.FromJson(p.ToJson());
        Assert.Equal(p.GroupNames, q.GroupNames);
        Assert.Equal(p.Values, q.Values);
        p.Clone().GroupNames[4] = "Changed";
        Assert.Equal("Low end", p.GroupNames[4]);
        var old = Patch.FromJson("""{"Name":"OLD","Values":{"Cutoff1":0.5}}""");
        Assert.Equal(Mix.GroupNames, old.GroupNames);
        Assert.Equal([2, Groove.DrumCount, 4, 3], Enumerable.Range(0, 4).Select(g => Mix.Members(old, g)));
        Assert.Null(Mix.CleanName(" \n"));
        Assert.Equal("Group 6", Patch.FromJson("""{"Groups":["a","b","c","d","e"," "]}""").GroupNames[5]);
    }
}
