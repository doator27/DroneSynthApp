using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Which on-screen keyboard suits a question.</summary>
public enum TypedText { Words, Number, Ratio }

/// <summary>What the interface needs from the phone, or from the window it has on a computer.</summary>
public interface IPhoneHost
{
    /// <summary>Short state of the sound output, such as "48 kHz".</summary>
    string AudioStatus { get; }
    /// <summary>How hard the phone works on the sound, and any gaps in it.</summary>
    string AudioDetail => "";
    /// <summary>Whether the sound goes to Bluetooth headphones; null where nobody knows.</summary>
    bool? Wireless => null;
    /// <summary>Whether Android's battery saver leaves the app alone; null when there is no such thing.</summary>
    bool? RunsFreely => null;
    /// <summary>Asks Android for that.</summary>
    void AskToRunFreely() { }
    /// <summary>On a computer, with a mouse and keyboard. The rest is only asked for there.</summary>
    bool Computer => false;
    void ToggleFullScreen() { }
    /// <summary>Goes to the text-mode front panel.</summary>
    void ShowClassicPanel() { }
    /// <summary>Opens the folder with presets, samples and recordings.</summary>
    void OpenFolder() { }
    /// <summary>Lets the user choose sound files or packs, which then go to <see cref="PhoneApp.Import"/>.</summary>
    void PickSounds() { }
    /// <summary>Reads a kind of sound file only the system knows, such as MP3. Null when it can't. Called in the background.</summary>
    Sample? Decode(string path) => null;
    /// <summary>Shows the keyboard and calls back with the text, unless cancelled.</summary>
    /// <remarks>May be called while drawing, so on any thread.</remarks>
    void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words);
}

/// <summary>The whole phone interface: top bar, pages, navigation and sheets. Call from one thread at a time.</summary>
public sealed partial class PhoneApp
{
    private readonly Controller _app;
    private readonly IPhoneHost _host;
    private readonly Updates? _updates;
    private readonly Kit _kit;
    private readonly Display _display;
    public TouchInput Touch { get; } = new();

    private sealed record Section(string Name, Icon Icon, Func<SKColor> Colour, string[] Tabs) { public SKColor Color => Colour(); }
    private static readonly Section[] Sections =
    [
        new("Drones", Icon.Drones, () => Theme.Drone1, ["Drone I", "Drone II", "Main", "Space"]),
        new("Motion", Icon.Motion, () => Theme.Motion, ["LFO", "Steps", "Cables", "Evolve"]),
        new("Beat", Icon.Beat, () => Theme.Beat, ["Drums", "Samples", "Clock"]),
        new("Lines", Icon.Lines, () => Theme.Lines[0], ["Bass", "Lead", "Chords"]),
        new("Roll", Icon.Roll, () => Theme.Drone2, ["Drums", "Bass", "Lead", "Chords"]),
        new("Song", Icon.Song, () => Theme.Song, ["Song", "Endless"]),
        new("Play", Icon.Keys, () => Theme.Play, ["Keys", "Arp"]),
        new("Mix", Icon.Mix, () => Theme.Lines[2], ["Faders", "Effects", "Groups"]),
    ];
    private int _section;
    private readonly int[] _tab = new int[Sections.Length];
    private bool _wide;
    private readonly TripBackground _trip = new();

    private enum Sheet { None, More, Presets, Samples, Control, Update, Key, Library, Tones, Midi, Meter, Mood, Genre, Wave, Keys, Blank, Themes, Sync, Style, Triplet, Edit, OwnMeters }
    private Sheet _sheet;
    private bool _fullDisplay;
    private bool _updateOffered;

    public PhoneApp(Controller app, IPhoneHost host, Updates? updates = null)
    {
        (_app, _host, _updates) = (app, host, updates);
        Theme.Use(app.Settings.Theme);
        _display = new(app.Engine) { Mode = Enum.TryParse<DisplayMode>(app.Settings.Visualizer, out var shown) && Enum.IsDefined(shown) ? shown : DisplayMode.Wave };
        _kit = new(app, Touch) { Details = (id, label) => { (_detail, _detailLabel) = (id, label); Open(Sheet.Control); }, Typing = AskValue };
        if (updates is not null && app.Settings.CheckForUpdates && DateTime.UtcNow - app.Settings.LastUpdateCheck > TimeSpan.FromDays(1)) CheckForUpdate();
    }

    /// <summary>Goes to a page. Used by tests; everyone else taps.</summary>
    public void Show(int section, int tab) { _section = section; _tab[section] = tab; Close(); }
    public static int SectionCount => Sections.Length;
    public static int TabCount(int section) => Sections[section].Tabs.Length;

    /// <summary>The Back button. False when there is nothing to close.</summary>
    public bool Back()
    {
        if (_sheet == Sheet.Edit) { LeaveEditor(); return true; }
        if (_sheet == Sheet.Samples && _pack.Length > 0 && _app.Engine.Mic is null) { _pack = ""; _scroll = 0; FillSamples(); return true; }
        if (_sheet != Sheet.None) { Close(); return true; }
        if (_fullDisplay) { _fullDisplay = false; return true; }
        return false;
    }

    private void Open(Sheet s) { Touch.CancelAll(); _sheet = s; _scroll = _scrollSpeed = 0; _confirmDelete = null; }
    private void Close()
    {
        Touch.CancelAll();
        if (_app.Engine.Mic is not null) _app.StopMic();
        if (_sheet == Sheet.Midi) (_app.Midi as IWirelessMidi)?.StopSearching();
        _sheet = Sheet.None;
    }

    /// <summary>Draws a frame. Size and safe area are in dp; the canvas must already be scaled to dp.</summary>
    public void Draw(SKCanvas canvas, float width, float height, SKRect safe)
    {
        Touch.CheckLongPress();
        WatchImport();
        Touch.Clear();
        _kit.Canvas = canvas;
        _kit.Overlay = null;
        canvas.Clear(Theme.Back);
        if (Theme.Now.Trip != Trip.None) _trip.Draw(canvas, width, height, Theme.Now, Environment.TickCount64, _app.Settings.ThemeMoves);
        else if (Theme.Now.Floor != Theme.Back)
        {
            using var shader = SKShader.CreateLinearGradient(new(0, 0), new(0, height), [Theme.Back, Theme.Now.Floor], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader };
            canvas.DrawRect(0, 0, width, height, paint);
        }
        var r = new SKRect(safe.Left, safe.Top, width - safe.Right, height - safe.Bottom);
        _wide = width > height;
        _kit.Largest = _wide && Roomy(height) ? 64 : 44;
        if (_fullDisplay) FullDisplay(r);
        else
        {
            Navigation(_wide ? r.CutLeft(68) : r.CutBottom(62));
            r = r.Inset(10, 0);
            TopBar(r.CutTop(54));
            if (Roomy(height))
            {
                var strip = r.CutTop(Math.Clamp(height * 0.11f, _wide ? 64 : 84, 120));
                _display.Draw(_kit, strip, _display.Mode, Current.Color);
                _kit.Zone(new("display", strip) { Tap = _ => OpenDisplay() });
                r.Top += 4;
            }
            var s = Current;
            if (!_wide && s.Tabs.Length > 1) _kit.Tabs(r.CutTop(42), s.Tabs, _tab[_section], TabColor, ChooseTab);
            else r.Top += 4;
            r.Bottom -= 8;
            Page(r);
        }
        // Over the display, or the top bar where there is none: never over the controls being used.
        Toast(new(safe.Left, safe.Top + (Roomy(height) && !_fullDisplay ? 58 : 4), width - safe.Right, height));
        if (_updates?.State == UpdateState.Available && !_updateOffered) { _updateOffered = true; if (_sheet == Sheet.None) Open(Sheet.Update); }
        if (_sheet != Sheet.None) DrawSheet(new(0, 0, width, height), safe);
        DrawFocus();
        _kit.Overlay?.Invoke();
        if (_question is { } asked) DrawQuestion(new(0, 0, width, height), asked);
    }

    /// <summary>Tall enough for a strip with the visualizer.</summary>
    private bool Roomy(float height) => height > (_wide ? 560 : 740);

    private void ChooseTab(int i)
    {
        Touch.CancelAll();
        _tab[_section] = i;
        if (_section == RollSection) (_rollEditing, _rollSelect, _chosen) = (true, false, (-1, 0));
    }

    private Section Current => Sections[_section];
    private SKColor TabColor => _section switch { 0 when _tab[0] == 1 => Theme.Drone2, 3 => Theme.Lines[_tab[3]], RollSection => PartColors[_tab[RollSection]], _ => Current.Color };

    private void Navigation(SKRect r)
    {
        _kit.Canvas.DrawRect(_wide ? new(0, 0, r.Right, 9999) : new(0, r.Top, 9999, 9999), _kit.Fill(Theme.Panel));
        for (int i = 0; i < Sections.Length; i++)
        {
            var cell = _wide ? r.Cell(0, 1, i, Sections.Length, 0) : r.Cell(i, Sections.Length, gap: 0);
            bool here = i == _section;
            int pick = i;
            if (here) _kit.Box(new(cell.MidX - 24, cell.MidY - 23, cell.MidX + 24, cell.MidY + 4), Theme.Raised, 13);
            _kit.Draw(Sections[i].Icon, new(cell.MidX, cell.MidY - 9), 9, here ? Sections[i].Color : Theme.Muted);
            _kit.Text(Sections[i].Name, new(cell.Left, cell.MidY + 6, cell.Right, cell.MidY + 24), 12, here ? Theme.Text : Theme.Muted, here);
            _kit.Zone(new($"nav:{Sections[i].Name}", cell) { Tap = _ => { Touch.CancelAll(); _section = pick; } });
        }
    }

    private void TopBar(SKRect r)
    {
        r = r.Inset(0, 5);
        _kit.IconButton(r.CutRight(44), "more", Icon.More, () => Open(Sheet.More));
        r.Right -= 6;
        bool playing = _app.Get(ParamId.Play) > 0;
        _kit.IconButton(r.CutRight(52), "play", playing ? Icon.Stop : Icon.Play, () => _app.Cycle(ParamId.Play), playing ? Theme.Go : null, PlayHere);
        r.Right -= 6;
        bool muted = _app.Engine.Muted;
        _kit.IconButton(r.CutRight(44), "mute", muted ? Icon.Mute : Icon.Sound, _app.ToggleMute, muted ? Theme.Danger : null);
        r.Right -= 6;
        _kit.IconButton(r.CutRight(44), "undo", Icon.Undo, _app.Undo);
        r.Right -= 6;
        if (_wide && Current.Tabs.Length > 1)
        {
            _kit.Tabs(r.CutLeft(Math.Min(Current.Tabs.Length * 86, r.Width - 150)), Current.Tabs, _tab[_section], TabColor, ChooseTab);
            r.Left += 8;
        }
        // The sound's name opens the presets.
        bool recording = _app.Engine.Recorder is not null;
        _kit.Box(r, Touch.IsHeld("presets") ? Theme.Line : Theme.Panel, 12);
        _kit.Draw(Icon.Down, new(r.Right - 18, r.MidY), 8, Theme.Muted);
        var text = r.Inset(14, 4);
        text.Right -= 18;
        string small = _app.MorphProgress is { } m ? $"Morphing {m * 100:0}%" : recording ? "● Recording"
            : _host.AudioStatus != "48 kHz" ? _host.AudioStatus : _app.Engine.SleepRemaining is { Ticks: > 0 } left ? $"Sleep in {Math.Ceiling(left.TotalMinutes):0} min" : "Preset";
        _kit.Text(small, text.CutTop(14), 11, recording ? Theme.Danger : Theme.Muted, align: -1);
        _kit.Text(TitleCase(_app.Patch.Name), text, 16, Theme.Text, true, -1);
        _kit.Zone(new("presets", r) { Tap = _ => OpenPresets() });
    }

    /// <summary>Built-in names are in capitals; shown more gently here.</summary>
    private static string TitleCase(string s) => s.Any(char.IsLower) ? s : string.Join(' ', s.Split(' ').Select(w => w.Length < 2 || w == "PWM" ? w : w[0] + w[1..].ToLowerInvariant()));

    private void Toast(SKRect r)
    {
        if (_app.Message is not { Length: > 0 } message) return;
        float w = Math.Min(r.Width - 24, 440), h = _kit.Paragraph(message, new(0, 0, w - 28, 0), 14, Theme.Text, false) + 18;
        var box = new SKRect(r.MidX - w / 2, r.Top, r.MidX + w / 2, r.Top + h);
        _kit.Overlay += () =>
        {
            _kit.Box(box, Theme.Line, 12);
            _kit.Paragraph(message, box.Inset(14, 9), 14, Theme.Text);
        };
    }

    private long _controlsUntil, _nextVisual;
    private void OpenDisplay() { _fullDisplay = true; ShowControls(); }
    private void ShowControls() => _controlsUntil = Environment.TickCount64 + 4000;

    private void ChangeVisual(int by)
    {
        int count = Enum.GetValues<DisplayMode>().Length;
        _display.Mode = (DisplayMode)(((int)_display.Mode + by + count) % count);
        _nextVisual = Environment.TickCount64 + 25_000;
        SaveVisual();
    }

    private void SaveVisual()
    {
        _app.Settings.Visualizer = _display.Mode.ToString();
        _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
    }

    /// <summary>The visualizer over the whole screen. Its buttons go away after a moment and come back with a tap.</summary>
    private void FullDisplay(SKRect r)
    {
        bool turns = _app.Settings.VisualizerChanges;
        if (turns && Environment.TickCount64 > _nextVisual)
        {
            if (_nextVisual > 0) _display.Mode = (DisplayMode)(((int)_display.Mode + 1) % Enum.GetValues<DisplayMode>().Length);
            _nextVisual = Environment.TickCount64 + 25_000;
        }
        _display.Draw(_kit, r.Inset(8), _display.Mode, Theme.Drone1);
        bool controls = Environment.TickCount64 < _controlsUntil;
        _kit.Zone(new("display", r) { Tap = _ => { if (controls) ChangeVisual(1); ShowControls(); } });
        if (!controls) return;
        _kit.IconButton(new(r.Right - 60, r.Top + 16, r.Right - 16, r.Top + 60), "close", Icon.Close, () => _fullDisplay = false);
        var bar = new SKRect(r.MidX - Math.Min(r.Width - 32, 380) / 2, r.Bottom - 68, r.MidX + Math.Min(r.Width - 32, 380) / 2, r.Bottom - 20);
        void Item(int i, string id, string text, Action tap, SKColor? on = null) => _kit.Button(bar.Cell(i, 3, gap: 8), id, text, () => { tap(); ShowControls(); }, on, 15);
        Item(0, "visual-back", "Previous", () => ChangeVisual(-1));
        Item(1, "visual-turns", turns ? "Changing" : "Stay on this", () =>
        {
            _app.Settings.VisualizerChanges = !turns;
            _nextVisual = Environment.TickCount64 + 25_000;
            SaveVisual();
        }, turns ? Theme.Drone1 : null);
        Item(2, "visual-next", "Next", () => ChangeVisual(1));
        var name = new SKRect(r.MidX - 80, bar.Top - 40, r.MidX + 80, bar.Top - 10);
        _kit.Box(name, Theme.Card.WithAlpha(200));
        if (_display.Mode == DisplayMode.Standing && !(_display.Standing.Match > 0.995f))
            _kit.Button(new(r.MidX - 120, name.Top - 48, r.MidX + 120, name.Top - 6), "standing-tune", _display.Standing.Found ? "Tune the drones exactly" : "Tune the drones to one", () => { _app.TuneToStandingWave(); ShowControls(); }, Theme.Drone1, 15);
        _kit.Text(_display.Mode == DisplayMode.Standing ? "Standing wave" : _display.Mode == DisplayMode.Rig ? "Light rig" : _display.Mode.ToString(), name, 15, Theme.Text, true);
    }

    private void CheckForUpdate()
    {
        _app.Settings.LastUpdateCheck = DateTime.UtcNow;
        _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
        _updateOffered = false;
        _ = _updates!.Check();
    }
}
