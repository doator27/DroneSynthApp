using DroneSynth.Core;
using DroneSynth.UI;

namespace DroneSynth.Tests;

public sealed class PanelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-" + Guid.NewGuid());
    private readonly Controller _app;
    private readonly FakeMidi _midi = new();
    private static readonly Command[] Commands = Enumerable.Range(1, 12).Select(i => new Command($"F{i}", "X", i is 6 or 11 ? null : "X", () => { })).ToArray();
    private static readonly Command[] Tools = Enumerable.Range(1, 5).Select(i => new Command("", $"T{i}", null, () => { })).ToArray();
    private readonly List<Widget> _widgets = new PanelLayout(false, false).Build(Commands, () => 60, Tools, Tools[..4]);
    public static TheoryData<bool, bool> Layouts => new() { { false, false }, { false, true }, { true, true }, { true, false } };

    private sealed class FakeMidi : IMidiInput
    {
        public IReadOnlyList<string> Devices => ["test"];
        public event Action<MidiMessage>? Received;
        public void Send(int a, int b, int c) => Received?.Invoke(new(a, b, c));
        public void Rescan() { }
        public void Dispose() { }
    }

    public PanelTests() => _app = new Controller(new SynthEngine(), new PresetStore(_dir), _midi);
    public void Dispose() { _app.Dispose(); Directory.Delete(_dir, true); }

    [Theory, MemberData(nameof(Layouts))]
    public void EveryControlAndJackIsOnThePanelOnce(bool compact, bool touch)
    {
        var widgets = new PanelLayout(compact, touch).Build(Commands, () => 60, Tools, Tools[..4]);
        // The mixer's groups are edited on the phone only.
        Assert.Equal(Enum.GetValues<ParamId>().Where(p => p < ParamId.TrackGroup1 || p is ParamId.LfoSync or ParamId.LfoRate2), widgets.OfType<ParamWidget>().Select(w => w.Id).Distinct().Order());
        Assert.Equal(Enum.GetValues<Jack>(), widgets.OfType<JackWidget>().Select(w => w.Jack).Order());
    }

    [Theory, MemberData(nameof(Layouts))]
    public void WidgetsFitAndDoNotOverlap(bool compact, bool touch)
    {
        var layout = new PanelLayout(compact, touch);
        foreach (var page in layout.Build(Commands, () => 60, Tools, Tools[..4]).GroupBy(w => w.Page))
        {
            var w = page.ToList();
            for (int i = 0; i < w.Count; i++)
            {
                var a = w[i].Area;
                int bottom = page.Key == layout.ExtrasPage ? layout.VisualY : layout.StatusY;
                Assert.True(a.X > 0 && a.Y > 0 && a.MaxExtentX < PanelLayout.Width - 1 && a.MaxExtentY < bottom, a.ToString());
                for (int j = i + 1; j < w.Count; j++) Assert.False(a.Intersects(w[j].Area), $"{a} / {w[j].Area}");
            }
        }
        Assert.True(layout.VisualH >= 11);
    }

    [Theory, MemberData(nameof(Layouts))]
    public void ArrowKeysReachEveryWidget(bool compact, bool touch)
    {
        foreach (var page in new PanelLayout(compact, touch).Build(Commands, () => 60, Tools, Tools[..4]).GroupBy(w => w.Page))
        {
            var all = page.ToList();
            var seen = new HashSet<Widget> { all[0] };
            var todo = new Queue<Widget>(seen);
            while (todo.TryDequeue(out var w))
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (Navigation.Next(all, w, dx, dy) is { } n && seen.Add(n)) todo.Enqueue(n);
            Assert.Empty(all.Except(seen).Select(w => w.Area.ToString()));
        }
    }

    [Fact]
    public void BlendStartsAtOneSoundAndEndsAtTheOther()
    {
        Patch a = PresetStore.Factory[8], b = PresetStore.Factory[5];
        Assert.Equal(a.Values, Controller.Blend(a, b, 0).Values);
        Assert.Equal(b.Values, Controller.Blend(a, b, 1).Values);
        Assert.Equal(b.Cables, Controller.Blend(a, b, 1).Cables);
        var early = Controller.Blend(a, b, 0.25f);
        Assert.Equal(a.Cables.Count, early.Cables.Count);
        Assert.Equal(a.Cables[0].Level * 0.5f, early.Cables[0].Level, 4);
        Assert.All(Controller.Blend(a, b, 0.5f).Cables, c => Assert.Equal(0, c.Level, 4));
    }

    [Fact]
    public void ControlsMovedByHandWinOverAMorph()
    {
        _app.Set(ParamId.MorphTime, 0); // 2 seconds
        _app.Morph(PresetStore.Factory[6]);
        _app.Set(ParamId.Cutoff1, 0.111f);
        Thread.Sleep(2100);
        _app.Update();
        Assert.Null(_app.MorphProgress);
        Assert.Equal(0.111f, _app.Get(ParamId.Cutoff1));
        Assert.Equal(PresetStore.Factory[6][ParamId.Cutoff2], _app.Get(ParamId.Cutoff2));
        Assert.Equal("WHISTLING FILTERS", _app.Patch.Name);
    }

    [Fact]
    public void SleepTimerSurvivesLoadingButNotRestarting()
    {
        _app.Set(ParamId.Sleep, 2);
        Assert.Equal(30, _app.Engine.SleepRemaining.TotalMinutes, 2);
        _app.Load(PresetStore.Factory[2]);
        Assert.Equal(2, _app.Get(ParamId.Sleep));
        _app.SaveSession();
        using var again = new Controller(new SynthEngine(), new PresetStore(_dir));
        Assert.Equal(0, again.Get(ParamId.Sleep));
    }

    [Fact]
    public void KnobValuesFitInsideKnobs()
    {
        foreach (var k in _widgets.OfType<Knob>())
            for (int i = 0; i <= 200; i++)
            {
                string t = k.Info.Format(k.Info.Options is null ? i / 200f : i % k.Info.Steps);
                Assert.True(t.Length <= 5, $"{k.Id}: {t}");
            }
    }

    [Fact]
    public void UndoRestoresValuesRunsAndCables()
    {
        float before = _app.Get(ParamId.Reso1);
        _app.Set(ParamId.Reso1, 0.1f);
        _app.Set(ParamId.Reso1, 0.9f); // same movement
        int cables = _app.Patch.Cables.Count;
        _app.Connect(Jack.Wave1Out, Jack.LfoRateIn);
        _app.Undo();
        Assert.Equal(cables, _app.Patch.Cables.Count);
        _app.Undo();
        Assert.Equal(before, _app.Get(ParamId.Reso1));
    }

    [Fact]
    public void NewestHeldNoteWinsAndLastNoteStays()
    {
        _midi.Send(0x90, 48, 100);
        _midi.Send(0x90, 72, 100);
        Assert.Equal(1f, _app.Engine.KeyVolts);
        _midi.Send(0x80, 72, 0);
        Assert.Equal(-1f, _app.Engine.KeyVolts);
        _midi.Send(0x80, 48, 0);
        Assert.Equal(-1f, _app.Engine.KeyVolts);
        _app.NeutralNote();
        Assert.Equal(0f, _app.Engine.KeyVolts);
    }

    [Fact]
    public void MidiLearnMapsAndRemembers()
    {
        _app.Learn(ParamId.Cutoff1);
        _midi.Send(0xB0, 74, 127);
        _app.Update();
        Assert.Equal(1f, _app.Get(ParamId.Cutoff1));
        _midi.Send(0xB0, 74, 0);
        _app.Update();
        Assert.Equal(0f, _app.Get(ParamId.Cutoff1));
        Assert.Equal("Cutoff1", new PresetStore(_dir).LoadSettings().MidiMap[74]);
    }

    [Fact]
    public void LoadingAPresetKeepsListeningVolume()
    {
        _app.Set(ParamId.PhonesVolume, 0.123f);
        _app.Load(PresetStore.Factory[3]);
        Assert.Equal(0.123f, _app.Get(ParamId.PhonesVolume));
        Assert.Equal("ENGINE ROOM", _app.Patch.Name);
    }
}
