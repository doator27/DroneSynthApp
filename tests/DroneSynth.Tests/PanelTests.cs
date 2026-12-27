using DroneSynth.Core;
using DroneSynth.UI;

namespace DroneSynth.Tests;

public sealed class PanelTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-" + Guid.NewGuid());
    private readonly Controller _app;
    private readonly FakeMidi _midi = new();
    private readonly List<Widget> _widgets = PanelLayout.Build(new(Enumerable.Repeat(("X", (Action)(() => { }), (Func<bool>?)null), 12).ToArray(), () => 60));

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

    [Fact]
    public void EveryControlAndJackIsOnThePanelOnce()
    {
        Assert.Equal(Enum.GetValues<ParamId>(), _widgets.OfType<ParamWidget>().Select(w => w.Id).Order());
        Assert.Equal(Enum.GetValues<Jack>(), _widgets.OfType<JackWidget>().Select(w => w.Jack).Order());
    }

    [Fact]
    public void WidgetsFitAndDoNotOverlap()
    {
        for (int i = 0; i < _widgets.Count; i++)
        {
            var a = _widgets[i].Area;
            Assert.True(a.X > 0 && a.Y > 0 && a.MaxExtentX < PanelLayout.Width - 1 && a.MaxExtentY < PanelLayout.VisualY);
            for (int j = i + 1; j < _widgets.Count; j++) Assert.False(a.Intersects(_widgets[j].Area), $"{i} {a} / {j} {_widgets[j].Area}");
        }
    }

    [Fact]
    public void ArrowKeysReachEveryWidget()
    {
        var seen = new HashSet<Widget> { _widgets[0] };
        var todo = new Queue<Widget>(seen);
        while (todo.TryDequeue(out var w))
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                if (Navigation.Next(_widgets, w, dx, dy) is { } n && seen.Add(n)) todo.Enqueue(n);
        Assert.Empty(_widgets.Except(seen).Select(w => w.Area.ToString()));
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
