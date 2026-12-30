using DroneSynth.Core;

namespace DroneSynth.Tests;

public class TripletTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly Controller _app;
    public TripletTests() => _app = new(new SynthEngine(), new PresetStore(_dir));
    public void Dispose() { _app.Dispose(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }
    private static Triplet Of(string name) => Triplet.All.First(t => t.Name == name);

    /// <summary>When each sound starts, in samples: where it is loud after a quiet moment.</summary>
    private static List<int> Starts(Patch p, float seconds)
    {
        foreach (var id in new[] { ParamId.Volume1, ParamId.Volume2, ParamId.DrumReverb, ParamId.DelayMix, ParamId.ReverbMix, ParamId.LineEcho2, ParamId.LineReverb2, ParamId.Analog }) p[id] = 0;
        p[ParamId.MainOut] = 0.8f;
        p[ParamId.DrumDecay1 + Groove.Rim] = 0;
        p[ParamId.Tempo] = 120 - 40;
        p[ParamId.Play] = 1;
        var e = new SynthEngine();
        e.Load(p);
        var b = new float[480 * 2];
        var x = new List<float>();
        while (x.Count < seconds * 48000) { e.Process(b); for (int i = 0; i < 480; i++) x.Add(MathF.Abs(b[i * 2]) + MathF.Abs(b[i * 2 + 1])); }
        var starts = new List<int>();
        for (int i = 0, last = -9999; i < x.Count; i++)
        {
            if (x[i] < 0.02f) continue;
            if (i - last > 400) starts.Add(i);
            last = i;
        }
        return starts;
    }

    [Theory]
    [InlineData("1/2", 0f)] [InlineData("1/4", 0f)] [InlineData("1/8", 0f)] [InlineData("1/16", 0f)] [InlineData("1/32", 0f)] [InlineData("1/4", 1f)] [InlineData("1/8", 1f)] [InlineData("1/16", 0.7f)]
    public void ThreeNotesAreEvenlySpreadAlsoWithSwing(string name, float swing)
    {
        var kind = Of(name);
        foreach (bool own in new[] { false, true })
        {
            var p = new Patch();
            if (own) p.Groove.SetMeter(Groove.Rim, Meter.Find("4/4"));
            _app.Load(p);
            Assert.Equal(0, _app.PutTriplet(Groove.Rim, 0, kind));
            _app.Set(ParamId.Swing, swing);
            var starts = Starts(_app.Patch, 3.9f).Where(s => s > 95900).ToList(); // the second bar: the sound fades in at first
            Assert.Equal(3, starts.Count);
            double apart = kind.Span / 3.0 * 1500; // a 64th is 1500 samples at 120
            for (int i = 1; i < 3; i++) Assert.InRange(starts[i] - starts[0], apart * i - 60, apart * i + 60);
        }
    }

    [Fact]
    public void TheThreeNotesOfALineEachPlayAndCanDiffer()
    {
        int track = Groove.LineTrack(1);
        _app.SetTick(1, 16, new NoteStep(60, true, false, 16));
        Assert.Equal(16, _app.PutTriplet(track, 16, Of("1/8"), 1));
        var p = _app.EditPattern;
        Assert.Equal([(16, 0, 60), (21, 1, 62), (26, 2, 64)], Enumerable.Range(0, 64).Where(t => !p.Ticks[1, t].IsRest).Select(t => (t, (int)p.Ticks[1, t].Late, (int)p.Ticks[1, t].Note)));
        Assert.All(new[] { 16, 21, 26 }, t => Assert.Equal((16, Of("1/8")), Triplet.Find(p, track, t)));
        _app.SetTick(1, 21, _app.Moved(1, p.Ticks[1, 21], 5)); // still in its place
        Assert.Equal(1, p.Ticks[1, 21].Late);
        // Another kind from any of its notes, then one note again.
        Assert.Equal(16, _app.PutTriplet(track, 26, Of("1/4")));
        Assert.Equal([16, 26, 37], Enumerable.Range(0, 64).Where(t => !p.Ticks[1, t].IsRest));
        _app.TakeTriplet(track, 37);
        Assert.Equal([16], Enumerable.Range(0, 64).Where(t => !p.Ticks[1, t].IsRest));
        Assert.Equal((32, 0), (p.Ticks[1, 16].Length, p.Ticks[1, 16].Late));
        Assert.Equal(-1, _app.PutTriplet(track, 48, Of("1/4"))); // no room
        _app.Undo(); _app.Undo(); _app.Undo(); _app.Undo();
        Assert.Equal(new NoteStep(60, true, false, 16), _app.EditPattern.Ticks[1, 16]);
    }

    [Fact]
    public void NeighboursAreToldApart()
    {
        foreach (var kind in Triplet.All.Skip(2))
        {
            _app.ClearPattern();
            for (int at = 0; at < 64; at += kind.Span) Assert.Equal(at, _app.PutTriplet(Groove.Hat, at, kind));
            var p = _app.EditPattern;
            var hits = Enumerable.Range(0, 64).Where(t => p.Hits[Groove.Hat, t] != Hit.Off).ToArray();
            Assert.Equal(64 / kind.Span * 3, hits.Length);
            Assert.All(hits, t => Assert.Equal((t / kind.Span * kind.Span, kind), Triplet.Find(p, Groove.Hat, t)));
        }
        // A note on its own before a triplet isn't part of one, and a triplet that lost a note still is one.
        _app.ClearPattern();
        _app.SetHit(Groove.Hat, 0, Hit.On);
        _app.PutTriplet(Groove.Hat, 16, Of("1/8"));
        _app.PutTriplet(Groove.Hat, 32, Of("1/4"));
        Assert.Null(Triplet.Find(_app.EditPattern, Groove.Hat, 0));
        _app.SetHit(Groove.Hat, 42, Hit.Off);
        Assert.All(new[] { 32, 53 }, t => Assert.Equal((32, Of("1/4")), Triplet.Find(_app.EditPattern, Groove.Hat, t)));
        _app.ClearPattern();
        for (int t = 0; t < 64; t += 2) _app.SetHit(Groove.Snare, t, Hit.On);
        Assert.All(Enumerable.Range(0, 64), t => Assert.Null(Triplet.Find(_app.EditPattern, Groove.Snare, t)));
    }

    [Fact]
    public void TripletsAreKeptEverywhere()
    {
        _app.PutTriplet(Groove.Snare, 0, Of("1/8"));
        _app.SetHit(Groove.Snare, 5, Hit.Accent);  // still a triplet
        _app.SetHit(Groove.Snare, 10, Hit.Maybe);
        _app.PutTriplet(Groove.LineTrack(0), 32, Of("1/16"), 3);
        string drums = _app.EditPattern.DrumText(Groove.Snare), line = _app.EditPattern.LineText(0);
        var q = Patch.FromJson(_app.Patch.ToJson());
        Assert.Equal(_app.EditPattern.Hits, q.Groove[0].Hits);
        Assert.Equal(_app.EditPattern.Ticks, q.Groove[0].Ticks);
        _app.SetBars(6);
        Assert.Equal(1, _app.EditPattern.Hits.Late(Groove.Snare, 64 * 5 + 5));
        Assert.Equal(2, _app.EditPattern.LateOf(Groove.LineTrack(0), 64 * 4 + 32 + 2));
        _app.SetBars(1);
        _app.SetMeter(Groove.Snare, Meter.Find("3/4"));
        Assert.Equal((Hit.Accent, 1), (_app.EditPattern.HitAt(Groove.Snare, 5), _app.EditPattern.LateAt(Groove.Snare, 5)));
        _app.SetMeter(Groove.Snare, 0);
        Assert.Equal((drums, line), (_app.EditPattern.DrumText(Groove.Snare), _app.EditPattern.LineText(0)));

        foreach (int l in new[] { -1, 0 })
        {
            var clip = Clip.FromJson("x", Clip.From("x", _app.EditPattern, l, 0, 64).ToJson());
            var to = new Pattern();
            clip.PutInto(to, l, 0);
            Assert.Equal(l < 0 ? drums : line, l < 0 ? to.DrumText(Groove.Snare) : to.LineText(0));
        }
        _app.RollDrum(Groove.Snare, 4);
        Assert.Equal(0, _app.EditPattern.Hits.Late(Groove.Snare, 4) + _app.EditPattern.Hits.Late(Groove.Snare, 5) + _app.EditPattern.Hits.Late(Groove.Snare, 6));
    }

    [Fact]
    public void TheHatPedalClosesTheOpenHatAndHasItsOwnPlace()
    {
        var p = new Patch();
        var kit = new DrumKit(48000);
        for (int d = 0; d < Groove.DrumCount; d++) kit.Set(d, 1, p[ParamId.DrumTune1 + d], p[ParamId.DrumDecay1 + d], 0);
        Span<float> l = stackalloc float[Groove.RowCount], r = stackalloc float[Groove.RowCount];
        kit.Trigger(Groove.OpenHat, 1f);
        float open = 0, after = 0, foot = 0;
        for (int i = 0; i < 2400; i++) { kit.Step(l, r); open = Math.Max(open, MathF.Abs(l[Groove.OpenHat])); }
        kit.Trigger(Groove.Pedal, 1f);
        for (int i = 0; i < 2400; i++) { kit.Step(l, r); after = Math.Max(after, MathF.Abs(l[Groove.OpenHat])); foot = Math.Max(foot, MathF.Abs(l[Groove.Pedal])); }
        Assert.True(open > 0.1f && after < 0.001f && foot > 0.1f, $"{open} {after} {foot}");
        Assert.Equal(Groove.Pedal, Controller.RowFor(44));
        Assert.Equal(Groove.Hat, Controller.RowFor(42));

        // A sound saved before there was a pedal: samples and lines stay where they were.
        var old = Patch.FromJson("""{"Values":{"SampleLevel1":0.2,"TrackGroup9":4},"Meters":{"SMP 1":"3/4"},"Patterns":[{"Drums":{"RIDE":"x...............","SMP 1":"X..............."},"Lines":{}}]}""");
        Assert.Equal(Hit.Off, old.Groove[0].Hits[Groove.Pedal, 0]);
        Assert.Equal(Hit.Accent, old.Groove[0].Hits[Groove.DrumCount, 0]);
        Assert.Equal((0, Meter.Find("3/4")), (old.Groove.MeterOf(Groove.Pedal), old.Groove.MeterOf(Groove.DrumCount)));
        Assert.Equal((4, 1), (Mix.GroupOf(old, Groove.DrumCount), Mix.GroupOf(old, Groove.Pedal)));
    }
}
