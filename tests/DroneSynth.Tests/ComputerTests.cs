using DroneSynth.Core;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Tests;

/// <summary>The modern interface with a mouse and keyboard, as the desktop app has it.</summary>
// The current theme is shared, so classes that open the interface take turns.
[Collection("Interface")]
public sealed class ComputerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dronesynth-desk-" + Guid.NewGuid().ToString("N"));
    private readonly Controller _app;
    private readonly PhoneApp _ui;
    private readonly SKSurface _surface = SKSurface.Create(new SKImageInfo(1000, 700));
    private readonly Host _host = new();

    private sealed class Host : IPhoneHost
    {
        public PhoneApp? Ui;
        public string Did = "";
        public string AudioStatus => "48 kHz";
        public bool Computer => true;
        public void ToggleFullScreen() => Did = "full";
        public void ShowClassicPanel() => Did = "classic";
        public void OpenFolder() => Did = "folder";
        public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) => Ui!.Ask(title, text, done);
    }

    public ComputerTests()
    {
        _app = new Controller(new SynthEngine(), new PresetStore(_dir));
        _app.Load(new Patch());
        _host.Ui = _ui = new PhoneApp(_app, _host);
        Frame();
    }
    public void Dispose() { _app.Dispose(); _surface.Dispose(); if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

    private void Frame() => _ui.Draw(_surface.Canvas, 960, 600, default);
    private SKPoint Mid(string id) { var r = _ui.Touch.Zones.Last(z => z.Id == id).Area; return new(r.MidX, r.MidY); }
    private bool Shown(string id) => _ui.Touch.Zones.Any(z => z.Id == id);
    private void Click(string id) { var p = Mid(id); _ui.Touch.Down(0, p); _ui.Touch.Up(0, p); Frame(); }
    private void Press(params Key[] keys) { foreach (var k in keys) { _ui.Press(k); Frame(); } }

    [Fact]
    public void ANameIsTypedAndSaved()
    {
        Press(Key.Save);
        Assert.True(_ui.Typing);
        foreach (char c in "Desk 12x") _ui.Type(c); // replaces the suggestion
        Press(Key.Backspace, Key.Enter);
        Assert.False(_ui.Typing);
        Assert.Contains("Desk 12", _app.Store.UserPresets());
        Press(Key.Save);
        _ui.NoteKey(4, true); // letters don't play while typing
        Assert.Equal(60, _app.Note);
        foreach (char c in "No") _ui.Type(c);
        Press(Key.Escape);
        Assert.False(_ui.Typing);
        Assert.DoesNotContain("No", _app.Store.UserPresets());
    }

    [Fact]
    public void TheWheelTurnsKnobsAndScrollsLists()
    {
        float before = _app.Get(ParamId.Cutoff1);
        _ui.Wheel(Mid("Cutoff1"), 2, false);
        Assert.Equal(before + 0.04f, _app.Get(ParamId.Cutoff1), 0.001f);
        _ui.Wheel(Mid("Cutoff1"), -1, true);
        Assert.Equal(before + 0.038f, _app.Get(ParamId.Cutoff1), 0.001f);
        Press(Key.Presets);
        Assert.True(Shown("preset:0"));
        _ui.Wheel(Mid("list"), -5, false);
        Frame();
        Assert.False(Shown("preset:0"));
        Assert.True(Shown("preset:6"));
    }

    [Fact]
    public void RightClickOpensAKnobAndRemovesANote()
    {
        _ui.SecondClick(Mid("Pitch1"));
        Frame();
        Assert.True(Shown("fine+"));
        Press(Key.Escape);
        _ui.Page(4);
        Frame();
        var at = Mid("roll");
        int Hits() => _app.EditPattern.Hits.Cast<Hit>().Count(h => h != Hit.Off);
        int before = Hits();
        Click("roll");
        Assert.Equal(before + 1, Hits());
        _ui.SecondClick(at);
        Assert.Equal(before, Hits());
    }

    [Fact]
    public void ArrowKeysReachEveryControlOnEveryPage()
    {
        for (int s = 0; s < PhoneApp.SectionCount; s++)
            for (int t = 0; t < PhoneApp.TabCount(s); t++)
            {
                _ui.Show(s, t);
                Frame();
                // Everything that can be reached by arrows from the first control, however long the way.
                var controls = _ui.Touch.Zones.Where(z => Enum.TryParse<ParamId>(z.Id.Split(':')[0], out _) && char.IsUpper(z.Id[0])).Select(z => z.Id).ToHashSet();
                var seen = _ui.Reachable();
                Assert.True(controls.IsSubsetOf(seen), $"{s}/{t}: {string.Join(", ", controls.Except(seen))}");
            }
    }

    [Fact]
    public void TheChosenControlIsTurnedAndPutBack()
    {
        Press(Key.Right);
        float before = _app.Get(ParamId.Pitch1);
        Press(Key.More, Key.More, Key.MuchMore);
        Assert.Equal(before + 0.12f, _app.Get(ParamId.Pitch1), 0.001f);
        Press(Key.Delete);
        Assert.Equal(before, _app.Get(ParamId.Pitch1));
        Press(Key.NextPage);
        Assert.True(Shown("LfoRate"));
        Press(Key.NextTab);
        Assert.True(Shown("SeqRate"));
        Press(Key.LastTab, Key.LastPage, Key.Play);
        Assert.Equal(1, _app.Get(ParamId.Play));
    }

    [Fact]
    public void LetterKeysPlayNotesUntilLetGo()
    {
        _app.Set(ParamId.KeyTarget, 0);
        _ui.NoteKey(4, true);
        Assert.Equal(64, _app.Note);
        _ui.NoteKey(4, true); // the key repeating
        _ui.NoteKey(7, true);
        Assert.Equal(67, _app.Note);
        _ui.NoteKey(7, false);
        Assert.Equal(64, _app.Note);
        _ui.ReleaseKeys();
        _ui.NoteKey(4, false);
    }

    [Fact]
    public void TheMenuHasWhatOnlyAComputerNeeds()
    {
        foreach (var (id, did) in new[] { ("classic", "classic"), ("folder", "folder"), ("fullscreen", "full") }) { Click("more"); Click(id); Assert.Equal(did, _host.Did); }
        Click("more");
        Click("keyboard");
        Assert.True(Shown("list"));
        Assert.False(Shown("battery"));
    }
}
