using DroneSynth.Core;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;

namespace DroneSynth.UI;

/// <summary>The whole screen: draws the panel and turns mouse and keyboard input into controller actions.</summary>
public sealed class SynthPanel : ScreenSurface
{
    /// <summary>What the platform provides around the panel.</summary>
    public sealed record Host(Func<string> AudioStatus)
    {
        public Action? ToggleFullScreen { get; init; }
        public Action? Quit { get; init; }
        /// <summary>Goes to the modern interface.</summary>
        public Action? ChangeLook { get; init; }
        /// <summary>Asks for text with the platform's own keyboard: title, starting text, result (null = cancelled).</summary>
        public Func<string, string, Task<string?>>? AskText { get; init; }
    }

    private enum Overlay { None, Help, Presets, Save }

    private readonly Controller _app;
    private readonly Canvas _canvas;
    private readonly Visualizer _visual;
    private readonly List<Widget> _widgets;
    private readonly PanelLayout _layout;
    private readonly Host _host;
    private readonly List<Command> _commands;
    private readonly List<Widget> _bar = [];

    private int _selected;
    private bool _noteMode, _bigVisual, _fine;
    private int _page;
    private int _octave = 4;
    private JackWidget? _pending;
    private Point _mouseCell, _mousePixel;
    private int _slot;
    private bool _picking; // the preset list is showing samples
    private Hit _paint;
    private int _paintX;
    private NoteStep _dragNote;

    // Mouse drag
    private bool _wasDown, _wasRight, _dragged;
    private Widget? _held;
    private int _lastDragY;
    private float _dragValue;
    private int _playedByMouse = -1;
    private Widget? _lastClick;
    private long _lastClickTime;

    // Overlays
    private Overlay _overlay;
    private List<(string Name, bool User)> _presets = [];
    private int _presetIndex;
    private string _name = "";
    private Task<string?>? _asking;
    private string? _confirmDelete, _confirmReplace;

    public SynthPanel(Controller app, PanelLayout layout, Host host) : base(PanelLayout.Width, layout.Height)
    {
        (_app, _layout, _host) = (app, layout, host);
        _canvas = new Canvas(Surface);
        _visual = new Visualizer(app.Engine);
        _commands =
        [
            new("F1", "HELP", "HELP", () => _overlay = Overlay.Help),
            new("F2", "PRESETS", "PRESETS", OpenPresets),
            new("F3", "SAVE", "SAVE", OpenSave),
            new("F4", "RANDOM", "RANDOM", app.Randomize),
            new("F5", "RECORD", "RECORD", app.ToggleRecording, () => app.Engine.Recorder is not null),
            new("F6", "PLAY KEYS", null, ToggleNoteMode, () => _noteMode),
            new("F7", "MIDI LEARN", "MIDI", LearnSelected, () => app.Learning is not null),
            new("F8", "CABLES", "CABLES", () => app.Settings.ShowCables = !app.Settings.ShowCables, () => app.Settings.ShowCables),
            new("F9", "LIVE INPUT", "LIVE IN", app.ToggleAux, () => app.Aux?.Enabled ?? false),
            new("F10", "DISPLAY", "DISPLAY", NextDisplay),
            new("F11", "FULLSCREEN", null, () => host.ToggleFullScreen?.Invoke()),
            new("F12", "MUTE", "MUTE", app.ToggleMute, () => app.Engine.Muted),
        ];
        Command Tool(string label, Action run) => new("", label, null, run);
        _widgets = layout.Build(_commands, () => (_octave + 1) * 12,
            [Tool("NEW BEAT", app.NewBeat), Tool("NEW LINES", app.NewLines), Tool("COPY", app.CopyPattern), Tool("PASTE", app.PastePattern), Tool("CLEAR", app.ClearPattern)],
            [Tool("GRAB", () => app.Grab(_slot)), Tool("LOAD", OpenSamples), Tool("PLAY IT", () => app.Engine.Groove.Audition(Groove.DrumCount + _slot)), Tool("EMPTY", () => app.SetSample(_slot, null))]);
        if (layout.Touch)
        {
            void Bar(int slot, string label, Action run, Func<bool>? on = null) =>
                _bar.Add(new Button(PanelLayout.BarX + slot * 8, layout.StatusY, 7, 2, -1, "", label, run, on));
            Bar(0, "PAGE", () => ShowPage((_page + 1) % _layout.Pages));
            Bar(1, "PLAY", TogglePlay, () => app.Get(ParamId.Play) >= 0.5f);
            Bar(2, "-", () => Adjust(Selected, -1, _fine, false));
            Bar(3, "+", () => Adjust(Selected, 1, _fine, false));
            Bar(4, "FINE", () => _fine = !_fine, () => _fine);
            Bar(5, "UNDO", app.Undo);
            Bar(6, "MUTE", app.ToggleMute, () => app.Engine.Muted);
        }
        _selected = _widgets.FindIndex(w => w is Knob { Id: ParamId.Pitch1 });
        UseKeyboard = UseMouse = true;
        FocusOnMouseClick = true;
    }

    private Widget Selected => _widgets[_selected];
    private void Select(Widget w)
    {
        int i = _widgets.IndexOf(w);
        if (i < 0) return; // a bar button
        _selected = i;
        if (w.Section == PanelLayout.SamplerSection) _slot = (w.Area.Y - PanelLayout.SamplerY - 1) / w.Area.Height;
        _page = w.Page;
    }
    private readonly Dictionary<int, Widget> _lastOnPage = [];
    /// <summary>Turns to another page, selecting what was last used there.</summary>
    private void ShowPage(int page)
    {
        if (page == _page) return;
        _lastOnPage[_page] = Selected;
        _held = null;
        Select(_lastOnPage.TryGetValue(page, out var last) ? last : _widgets.First(w => w.Page == page));
        _page = page;
    }
    private void TogglePlay() => _app.Cycle(ParamId.Play);
    private Widget? WidgetAt(Point cell) =>
        _bar.FirstOrDefault(w => w.Area.Contains(cell)) ?? OnPage.FirstOrDefault(w => w.Area.Contains(cell));
    private IEnumerable<Widget> OnPage => _widgets.Where(w => w.Page == _page);

    /// <summary>On touch screens a near miss still counts: the closest widget within one cell.</summary>
    private Widget? Touched(Point cell) => WidgetAt(cell) ?? OnPage
        .Where(w => w.Area.Expand(1, 1).Contains(cell))
        .MinBy(w => Math.Abs(w.Area.Center.X - cell.X) + 2 * Math.Abs(w.Area.Center.Y - cell.Y));

    // ---- Commands -------------------------------------------------------------------------------------------

    private void NextDisplay()
    {
        _visual.Mode = (VisualMode)(((int)_visual.Mode + 1) % 3);
        _app.Say($"Display: {Visualizer.Name(_visual.Mode)}. Ctrl+F10 fills the screen");
    }

    private void ToggleNoteMode()
    {
        _noteMode = !_noteMode;
        _app.ReleaseNotes();
        _app.Say(_noteMode ? "Letter keys now play notes: Z row low, Q row high, [ ] octave" : "Letter keys now adjust controls");
    }

    private void LearnSelected()
    {
        if (_app.Learning is null && Selected is not ParamWidget) { _app.Say("Select a knob or switch first, then press F7"); return; }
        if (_app.Learning is null && _app.Midi is { Devices.Count: 0 }) _app.Midi.Rescan();
        if (_app.Learning is null && _app.Midi is null or { Devices.Count: 0 }) { _app.Say("No MIDI device found. Plug one in and press F7 again"); return; }
        _app.Learn((Selected as ParamWidget)?.Id);
    }

    private void OpenSamples()
    {
        _presets = [.. _app.Store.Samples().Select(n => (n, true))];
        if (_presets.Count == 0) { _app.Say(_layout.Touch ? "No samples yet. GRAB makes one from what is playing" : $"No samples yet. Use GRAB, or put WAV files in {_app.Store.SamplesFolder}", 15); return; }
        _picking = true;
        _presetIndex = Math.Max(0, _presets.FindIndex(p => p.Name == _app.Patch.Samples[_slot]));
        _confirmDelete = null;
        _overlay = Overlay.Presets;
    }

    private void OpenPresets()
    {
        _picking = false;
        _presets = [.. PresetStore.Factory.Select(p => (p.Name, false)), .. _app.Store.UserPresets().Select(n => (n, true))];
        int i = _presets.FindIndex(p => p.Name == _app.Patch.Name);
        _presetIndex = Math.Max(0, i);
        _confirmDelete = null;
        _overlay = Overlay.Presets;
    }

    private void OpenSave()
    {
        _name = PresetStore.CleanName(_app.Patch.Name);
        _confirmReplace = null;
        _overlay = Overlay.Save;
        if (_host.AskText is not null) _asking = _host.AskText("Preset name", _name);
    }

    private void LoadPreset(bool morph)
    {
        var (name, user) = _presets[_presetIndex];
        if (_picking)
        {
            _app.SetSample(_slot, name);
            _app.Engine.Groove.Audition(Groove.DrumCount + _slot);
            return;
        }
        _app.Try("load preset", () =>
        {
            var patch = user ? _app.Store.LoadUser(name) : PresetStore.Factory.First(p => p.Name == name);
            if (morph) { _app.Morph(patch); _overlay = Overlay.None; }
            else { _app.Load(patch); _app.Say($"Loaded {name}"); }
        });
    }

    private void DeletePreset()
    {
        var (name, user) = _presets[_presetIndex];
        if (!user) { _app.Say("Built-in presets can't be deleted"); return; }
        if (_confirmDelete != name) { _confirmDelete = name; return; }
        if (_picking)
        {
            _app.Try("delete sample", () => _app.Store.DeleteSample(name));
            _overlay = Overlay.None;
            if (_app.Store.Samples().Count > 0) OpenSamples();
            return;
        }
        _app.Try("delete preset", () => _app.Store.DeleteUser(name));
        OpenPresets();
    }

    private void SavePreset()
    {
        string clean = PresetStore.CleanName(_name);
        if (clean.Length > 0 && _app.Store.Exists(clean) && _confirmReplace != clean) { _confirmReplace = clean; return; }
        if (_app.SavePreset(_name)) _overlay = Overlay.None;
    }

    /// <summary>Uses the selected widget: press, toggle, or start/finish a cable.</summary>
    private void Activate(Widget w)
    {
        switch (w)
        {
            case Button b: b.Press(); break;
            case ParamWidget { Info.Options: not null } p: _app.Cycle(p.Id); break;
            case JackWidget j: PlugInto(j); break;
            case DrumCell d: _app.SetDrum(d.Drum, d.Step, NextHit(d)); break;
            case NoteCell n: _app.ToggleNote(n.Line, n.Step); break;
            case SongCell s: NextPattern(s); break;
        }
    }

    private SongSlot SlotAt(SongCell s) => _app.Patch.Groove.Song[s.Step];
    private void NextPattern(SongCell s) => _app.SetSong(s.Step, SlotAt(s) is { Pattern: 0 } ? new(1, 2) : SlotAt(s) with { Pattern = (byte)((SlotAt(s).Pattern + 1) % 5) });
    private void NextParts(SongCell s) { if (SlotAt(s).Pattern > 0) _app.SetSong(s.Step, SlotAt(s) with { Parts = (Parts)(((int)SlotAt(s).Parts + 1) % 4) }); }
    private void SetBars(SongCell s, int bars) { if (SlotAt(s).Pattern > 0) _app.SetSong(s.Step, SlotAt(s) with { Bars = (short)Math.Clamp(bars, 1, SongSlot.Longest) }); }

    private Hit HitAt(DrumCell d) => _app.EditPattern.Drums[d.Drum, d.Step];
    private Hit NextHit(DrumCell d) => (Hit)(((int)HitAt(d) + 1) % 4);
    private NoteStep NoteAt(NoteCell n) => _app.EditPattern.Notes[n.Line, n.Step];
    private void Accent(NoteCell n) { if (NoteAt(n) is { IsRest: false } s) _app.SetNote(n.Line, n.Step, s with { Accent = !s.Accent }); }
    private void Slide(NoteCell n) { if (NoteAt(n) is { IsRest: false } s) _app.SetNote(n.Line, n.Step, s with { Slide = !s.Slide }); }
    private void ClearStep(Widget? w)
    {
        if (w is DrumCell d) _app.SetDrum(d.Drum, d.Step, Hit.Off);
        else if (w is NoteCell n) _app.ClearNotes(n.Line, n.Step);
        else if (w is SongCell s) _app.SetSong(s.Step, default);
    }

    private void PlugInto(JackWidget j)
    {
        if (_pending is null)
        {
            _pending = j;
            j.Pending = true;
            _app.Say($"Cable from {JackName(j.Jack)}: choose {(Jacks.IsOutput(j.Jack) ? "an input" : "an output")}, {(_layout.Touch ? "or tap it again to cancel" : "Esc cancels")}", 30);
            return;
        }
        var from = _pending;
        CancelCable();
        if (from != j) _app.Connect(from.Jack, j.Jack);
        else _app.Say("Cable cancelled");
    }

    private void CancelCable()
    {
        if (_pending is not null) _pending.Pending = false;
        _pending = null;
    }

    private void Adjust(Widget w, int direction, bool fine, bool coarse)
    {
        float step = fine ? 0.001f : coarse ? 0.1f : 0.01f;
        if (w is ParamWidget p) _app.Nudge(p.Id, direction * step, direction);
        else if (w is JackWidget j) _app.NudgeCable(j.Jack, direction * (fine ? 0.01f : 0.05f));
        else if (w is DrumCell d) _app.SetDrum(d.Drum, d.Step, (Hit)Math.Clamp((int)HitAt(d) + direction, 0, 3));
        else if (w is NoteCell n) _app.SetNote(n.Line, n.Step, _app.Moved(n.Line, NoteAt(n), direction * (coarse ? ScaleOctave : 1)));
        else if (w is SongCell s) SetBars(s, SlotAt(s).Bars + direction);
        else if (w is Piano) _octave = Math.Clamp(_octave + direction, 0, 7);
    }

    /// <summary>How many scale notes make an octave.</summary>
    private int ScaleOctave => Enumerable.Range(0, 12).Count(n => _app.InKey(60 + n) == 60 + n);

    // ---- Mouse ----------------------------------------------------------------------------------------------

    public override bool ProcessMouse(MouseScreenObjectState state)
    {
        var mouse = state.Mouse;
        if (_layout.Touch) { Touch(mouse.ScreenPosition, mouse.LeftButtonDown); return true; }
        int wheel = Math.Sign(mouse.ScrollWheelValueChange) * -1; // SadConsole counts wheel-down as positive
        bool shift = GameHost.Instance.Keyboard.IsKeyDown(Keys.LeftShift) || GameHost.Instance.Keyboard.IsKeyDown(Keys.RightShift);
        Pointer(mouse.ScreenPosition, mouse.LeftButtonDown, mouse.RightButtonDown, wheel, shift);
        return true;
    }

    /// <summary>One finger, for touch screens. The position is in panel pixels. A long press works like a right-click.</summary>
    public void Touch(Point pixel, bool down)
    {
        long now = Environment.TickCount64;
        if (down && !_wasDown) (_touchStart, _touchPoint, _longPressed) = (now, pixel, false);
        if (!_dragged && Math.Abs(pixel.X - _touchPoint.X) + Math.Abs(pixel.Y - _touchPoint.Y) > 12) _touchStart = long.MaxValue;
        bool longPress = down && _wasDown && !_longPressed && _touchStart != long.MaxValue && now - _touchStart > 600
            && (_held is JackWidget or StepWidget || (_held is Piano && _app.KeyLine < 0)) && !_dragged; // held keys play on a synth line
        if (longPress) { _longPressed = true; CancelCable(); ReleasePiano(); _held = null; }
        Pointer(pixel, down, longPress, 0, false);
    }
    private long _touchStart;
    private Point _touchPoint;
    private bool _longPressed;

    private void Pointer(Point pixel, bool down, bool right, int wheel, bool fine)
    {
        fine |= _fine;
        _mousePixel = pixel;
        _mouseCell = new(pixel.X / FontSize.X, pixel.Y / FontSize.Y);
        bool pressed = down && !_wasDown, released = !down && _wasDown, rightPressed = right && !_wasRight;
        (_wasDown, _wasRight) = (down, right);

        if (_bigVisual) { if (pressed) _bigVisual = false; return; }
        if (_overlay != Overlay.None) { OverlayMouse(pressed, wheel); return; }

        var over = _layout.Touch ? Touched(_mouseCell) : WidgetAt(_mouseCell);
        if (pressed) Press(over, pixel.Y);
        else if (down && _held is not null) Drag(pixel.Y, fine);
        else if (released)
        {
            Drag(pixel.Y, fine); // the last movement can arrive together with the release
            Release(over);
        }

        if (rightPressed && over is JackWidget jack) { Select(jack); _app.Disconnect(jack.Jack); }
        else if (rightPressed && over is Piano) _app.NeutralNote();
        else if (rightPressed && over is StepWidget) { Select(over); ClearStep(over); }
        else if (rightPressed) CancelCable();
        if (wheel != 0 && over is not null and not Button) { Select(over); Adjust(over, wheel, fine, false); }
    }

    /// <summary>Selectors with few options step on when clicked; longer ones are only dragged.</summary>
    private static bool Cycles(ParamWidget p) => p.Info.Options is not null && p.Info.Steps <= 8;

    private void ReleasePiano()
    {
        if (_playedByMouse >= 0) _app.NoteOff(_playedByMouse);
        _playedByMouse = -1;
    }

    private void Press(Widget? over, int pixelY)
    {
        _held = over;
        _dragged = false;
        _lastDragY = pixelY;
        if (over is null)
        {
            if (_mouseCell.Y == 0 && TabAt(_mouseCell.X) is >= 0 and var tab) ShowPage(tab);
            else if (ScreenArea is { } screen && screen.Contains(_mouseCell)) _bigVisual = true;
            else if (_page == _layout.ExtrasPage && _mouseCell.Y >= _layout.VisualY && _mouseCell.Y < _layout.StatusY) _bigVisual = true;
            return;
        }
        Select(over);
        long now = Environment.TickCount64;
        bool twice = _lastClick == over && now - _lastClickTime < 350;
        (_lastClick, _lastClickTime) = (twice ? null : over, now);

        switch (over)
        {
            case DrumCell d: _paint = NextHit(d); _paintX = _mouseCell.X; _app.SetDrum(d.Drum, d.Step, _paint); break;
            case NoteCell n: _dragNote = NoteAt(n); _dragValue = 0; break;
            case Knob k when twice && !Cycles(k): _app.Reset(k.Id); _held = null; break;
            case Slider: Drag(pixelY, false); break;
            case ParamWidget p: _dragValue = _app.Get(p.Id); break;
            case JackWidget j when _pending is null: PlugInto(j); break;
            case JackWidget j: PlugInto(j); _held = null; break;
            case Button b: b.Press(); break;
            case Piano piano: _playedByMouse = piano.NoteAt(_mouseCell); _app.NoteOn(_playedByMouse); break;
        }
    }

    private void Drag(int pixelY, bool fine)
    {
        if (_held is Knob k)
        {
            int dy = _lastDragY - pixelY;
            if (!_dragged && Math.Abs(dy) < 3) return;
            _dragged = true;
            _lastDragY = pixelY;
            // Full travel is about 200 pixels, or 2000 with Shift.
            _dragValue = Math.Clamp(_dragValue + dy * k.Info.Max * (fine ? 0.0005f : 0.005f), 0f, k.Info.Max);
            _app.Set(k.Id, _dragValue);
        }
        else if (_held is Slider s) _app.Set(s.Id, s.ValueAt(_mousePixel.X, FontSize.X));
        else if (_held is DrumCell start) // paint along the drum's row
        {
            // Everything since the last frame, so a quick swipe leaves no gaps.
            int from = Math.Min(_paintX, _mouseCell.X), to = Math.Max(_paintX, _mouseCell.X);
            _paintX = _mouseCell.X;
            foreach (var cell in OnPage.OfType<DrumCell>().Where(d => d.Drum == start.Drum && d.Area.MaxExtentX >= from && d.Area.X <= to))
                _app.SetDrum(cell.Drum, cell.Step, _paint, newUndo: false);
        }
        else if (_held is NoteCell n)
        {
            int dy = _lastDragY - pixelY;
            if (!_dragged && Math.Abs(dy) < 6) return;
            bool first = !_dragged;
            _dragged = true;
            _app.SetNote(n.Line, n.Step, _app.Moved(n.Line, _dragNote, dy / 8), first);
        }
        else if (_held is Piano p && p.NoteAt(_mouseCell) is var note && note != _playedByMouse)
        {
            _app.NoteOn(note);
            _app.NoteOff(_playedByMouse);
            _playedByMouse = note;
        }
    }

    private void Release(Widget? over)
    {
        ReleasePiano();
        switch (_held)
        {
            case JackWidget when over is JackWidget target && target != _held && _pending is not null: PlugInto(target); break;
            case JackWidget when over != _held: CancelCable(); _app.Say("Cable cancelled"); break;
            case NoteCell n when !_dragged && over == n:
                if (_mouseCell.Y <= n.Area.Y || NoteAt(n).IsRest) _app.ToggleNote(n.Line, n.Step);
                else if (_mouseCell.X < n.Area.X + 3) Accent(n);
                else Slide(n);
                break;
            case SongCell s when over == s:
                int line = _mouseCell.Y - s.Area.Y;
                if (line <= 0 || SlotAt(s).Pattern == 0) NextPattern(s);
                else if (line == 1) SetBars(s, SlotAt(s).Bars >= SongSlot.Longest ? 1 : SlotAt(s).Bars * 2);
                else NextParts(s);
                break;
            case ParamWidget p when Cycles(p) && !_dragged && over == p:
                int option = p.OptionAt(_mouseCell);
                if (option >= 0 && option < p.Info.Steps && !(p is Switch && option == (int)_app.Get(p.Id))) _app.Set(p.Id, option);
                else if (p is not RadioList) _app.Cycle(p.Id);
                break;
        }
        _held = null;
    }

    private void OverlayMouse(bool pressed, int wheel)
    {
        if (_overlay == Overlay.Presets)
        {
            if (wheel != 0) MovePreset(-wheel);
            if (!pressed) return;
            if (!PresetBox.Contains(_mouseCell)) { _overlay = Overlay.None; return; }
            int line = _mouseCell.Y - PresetTop, row = line / RowHeight + PresetScroll;
            if (line >= 0 && line < PresetRows * RowHeight && row < _presets.Count)
            {
                if (row == _presetIndex) LoadPreset(false);
                (_presetIndex, _confirmDelete) = (row, null);
            }
            else if (_mouseCell.Y >= PresetBox.MaxExtentY - 2 && _mouseCell.Y < PresetBox.MaxExtentY)
                PresetAction((_mouseCell.X - PresetBox.X - 2) / 11);
        }
        else if (pressed && _overlay == Overlay.Help) _overlay = Overlay.None;
        else if (pressed && SaveBox.Contains(_mouseCell) && _layout.Touch) SavePreset();
        else if (pressed && !SaveBox.Contains(_mouseCell)) _overlay = Overlay.None;
    }

    private static readonly string[] PresetActions = ["LOAD", "MORPH", "DELETE", "CLOSE"];
    private void PresetAction(int i)
    {
        switch (i)
        {
            case 0: LoadPreset(false); break;
            case 1 when !_picking: LoadPreset(true); break;
            case 2: DeletePreset(); break;
            case 3: _overlay = Overlay.None; break;
        }
    }

    // ---- Keyboard -------------------------------------------------------------------------------------------

    private static readonly Dictionary<Keys, int> NoteKeys = new()
    {
        [Keys.Z] = 0, [Keys.S] = 1, [Keys.X] = 2, [Keys.D] = 3, [Keys.C] = 4, [Keys.V] = 5, [Keys.G] = 6, [Keys.B] = 7,
        [Keys.H] = 8, [Keys.N] = 9, [Keys.J] = 10, [Keys.M] = 11,
        [Keys.Q] = 12, [Keys.D2] = 13, [Keys.W] = 14, [Keys.D3] = 15, [Keys.E] = 16, [Keys.R] = 17, [Keys.D5] = 18, [Keys.T] = 19,
        [Keys.D6] = 20, [Keys.Y] = 21, [Keys.D7] = 22, [Keys.U] = 23, [Keys.I] = 24, [Keys.D9] = 25, [Keys.O] = 26, [Keys.D0] = 27, [Keys.P] = 28,
    };
    private readonly Dictionary<Keys, int> _sounding = [];

    public override bool ProcessKeyboard(Keyboard keyboard)
    {
        bool shift = keyboard.IsKeyDown(Keys.LeftShift) || keyboard.IsKeyDown(Keys.RightShift);
        bool ctrl = keyboard.IsKeyDown(Keys.LeftControl) || keyboard.IsKeyDown(Keys.RightControl);
        foreach (var key in keyboard.KeysReleased)
            if (_sounding.Remove(key.Key, out int note)) _app.NoteOff(note);
        foreach (var key in keyboard.KeysPressed) HandleKey(key.Key, key.Character, shift, ctrl);
        return true;
    }

    private void HandleKey(Keys key, char character, bool shift, bool ctrl)
    {
        if (ctrl && key == Keys.Q) { _host.Quit?.Invoke(); return; }
        if (ctrl && key == Keys.L) { _host.ChangeLook?.Invoke(); return; }
        if (key == Keys.F11) { _host.ToggleFullScreen?.Invoke(); return; }
        if (key == Keys.F12) { _app.ToggleMute(); return; }
        if (key == Keys.F5) { _app.ToggleRecording(); return; }
        if (ctrl && key == Keys.F10) { _bigVisual = !_bigVisual; return; }
        if (key == Keys.F10) { NextDisplay(); return; }
        if (_overlay != Overlay.None) { OverlayKey(key, character); return; }
        if (key == Keys.Escape)
        {
            if (_bigVisual) _bigVisual = false;
            else if (_app.Learning is not null) _app.Learn(null);
            else CancelCable();
            return;
        }
        if (ctrl && key == Keys.Z) { _app.Undo(); return; }
        if (ctrl && key == Keys.S) { OpenSave(); return; }
        if (key is >= Keys.F1 and <= Keys.F9) { _bigVisual = false; _commands[key - Keys.F1].Run(); return; }

        if (_noteMode && !ctrl && NoteKeys.TryGetValue(key, out int offset))
        {
            if (_sounding.ContainsKey(key)) return; // key repeat
            int note = Math.Min(127, (_octave + 1) * 12 + offset);
            _sounding[key] = note;
            _app.NoteOn(note);
            return;
        }

        switch (key)
        {
            case Keys.Left: Move(-1, 0); break;
            case Keys.Right: Move(1, 0); break;
            case Keys.Up: Move(0, -1); break;
            case Keys.Down: Move(0, 1); break;
            case Keys.Tab: JumpTo((Selected.Section + (shift ? PanelLayout.Sections - 1 : 1)) % PanelLayout.Sections); break;
            case Keys.OemPlus or Keys.Add or Keys.W: Adjust(Selected, 1, shift, ctrl); break;
            case Keys.OemMinus or Keys.Subtract or Keys.S: Adjust(Selected, -1, shift, ctrl); break;
            case Keys.PageUp: Adjust(Selected, 1, false, true); break;
            case Keys.PageDown: Adjust(Selected, -1, false, true); break;
            case Keys.Home when Selected is ParamWidget h: _app.Set(h.Id, 0); break;
            case Keys.End when Selected is ParamWidget e: _app.Set(e.Id, e.Info.Max); break;
            case Keys.Space: TogglePlay(); break;
            case Keys.G: ShowPage((_page + 1) % _layout.Pages); break;
            case Keys.A when Selected is SongCell song: NextParts(song); break;
            case Keys.A when Selected is NoteCell n: Accent(n); break;
            case Keys.D when Selected is NoteCell n: Slide(n); break;
            case Keys.Enter: Activate(Selected); break;
            case Keys.Delete or Keys.Back when Selected is ParamWidget p: _app.Reset(p.Id); break;
            case Keys.Delete or Keys.Back when Selected is JackWidget j: _app.Disconnect(j.Jack); break;
            case Keys.Delete or Keys.Back when Selected is StepWidget: ClearStep(Selected); break;
            case Keys.Delete or Keys.Back when Selected is Piano: _app.NeutralNote(); break;
            case Keys.OemOpenBrackets: _octave = Math.Max(0, _octave - 1); break;
            case Keys.OemCloseBrackets: _octave = Math.Min(7, _octave + 1); break;
            case >= Keys.D1 and <= Keys.D9: JumpTo(key - Keys.D1); break;
        }
    }

    private void JumpTo(int section) => Select(_widgets.Where(w => w.Section == section).OrderBy(w => w is Knob ? 0 : 1).First());

    private void Move(int dx, int dy)
    {
        if (Navigation.Next(OnPage.ToList(), Selected, dx, dy) is { } w) Select(w);
    }

    private void MovePreset(int by)
    {
        _presetIndex = Math.Clamp(_presetIndex + by, 0, _presets.Count - 1);
        _confirmDelete = null;
    }

    private void OverlayKey(Keys key, char character)
    {
        if (key == Keys.Escape) { _overlay = Overlay.None; return; }
        switch (_overlay)
        {
            case Overlay.Help: _overlay = Overlay.None; break;
            case Overlay.Presets:
                switch (key)
                {
                    case Keys.Up: MovePreset(-1); break;
                    case Keys.Down: MovePreset(1); break;
                    case Keys.Enter: LoadPreset(false); break;
                    case Keys.M when !_picking: LoadPreset(true); break;
                    case Keys.F2: _overlay = Overlay.None; break;
                    case Keys.Delete: DeletePreset(); break;
                }
                break;
            case Overlay.Save:
                if (key == Keys.Enter) SavePreset();
                else if (key == Keys.Back) { if (_name.Length > 0) _name = _name[..^1]; _confirmReplace = null; }
                else if ((char.IsAsciiLetterOrDigit(character) || character is ' ' or '-' or '_') && _name.Length < 24) { _name += character; _confirmReplace = null; }
                break;
        }
    }

    // ---- Drawing --------------------------------------------------------------------------------------------

    private static readonly Color[] Accents = [Dos.BrightRed, Dos.BrightGreen, Dos.BrightCyan, Dos.Yellow, Dos.Pink, Dos.BrightGreen, Dos.BrightCyan,
        Dos.Yellow, Dos.BrightRed, Dos.BrightGreen, Dos.BrightCyan, Dos.Pink, Dos.BrightRed, Dos.Yellow, Dos.BrightGreen];

    public override void Update(TimeSpan delta)
    {
        base.Update(delta);
        _app.Update();
        if (_asking is { IsCompleted: true } asked)
        {
            _asking = null;
            string? typed = asked.IsCompletedSuccessfully ? asked.Result : null;
            if (typed is null) _overlay = Overlay.None;
            else { _name = typed; SavePreset(); }
        }
        Draw();
        IsDirty = true;
    }

    private void Draw()
    {
        const int w = PanelLayout.Width;
        if (_bigVisual)
        {
            _visual.Draw(_canvas, new(0, 0, w, _layout.Height));
            return;
        }
        _canvas.Fill(0, 0, w, _layout.Height, Dos.Blue);
        DrawTitle();
        if (_page == 0)
        {
            Section(PanelLayout.LfoX, PanelLayout.LfoW, "ULTRA LFO", (17, "DESTINATIONS"));
            Section(PanelLayout.Drone1X, PanelLayout.DroneW, "DRONE I", (4, "3340 OSCILLATOR I"), (17, "3320 FILTER I"));
            Section(PanelLayout.Drone2X, PanelLayout.DroneW, "DRONE II", (4, "3340 OSCILLATOR II"), (17, "3320 FILTER II"));
            Section(PanelLayout.MixX, PanelLayout.MixW, "MIXER", (12, "DELAY"), (18, "REVERB"));
            DrawLfo();
            DrawMeters();
        }
        if (_page == _layout.ExtrasPage)
        {
            _canvas.Box(0, _layout.ExtrasY, w, PanelLayout.StripH, "EXTRAS", Dos.Gray, Dos.Blue, Dos.Yellow);
            _canvas.Box(0, _layout.MotionY, w, PanelLayout.StripH, "SEQUENCER / SCALE LOCK / MORPH / RANDOM", Dos.Gray, Dos.Blue, Dos.Yellow);
        }
        if (_page == _layout.GroovePage)
        {
            _canvas.Box(0, PanelLayout.TransportY, w, PanelLayout.StripH, "CLOCK / PATTERNS", Dos.Gray, Dos.Blue, Dos.Yellow);
            _canvas.Box(0, PanelLayout.DrumsY, w, _layout.DrumsH, "DRUM MACHINE", Dos.Gray, Dos.Blue, Dos.Yellow);
        }
        if (_page == _layout.LinesPage)
            for (int l = 0; l < Groove.LineCount; l++)
                _canvas.Box(0, _layout.LinesY + l * PanelLayout.LineH, w, PanelLayout.LineH, Groove.LineNames[l], Dos.Gray, Dos.Blue, Dos.Yellow);
        if (_page == _layout.StudioPage)
        {
            _canvas.Box(0, PanelLayout.SamplerY, w, _layout.SamplerH, "SAMPLER", Dos.Gray, Dos.Blue, Dos.Yellow);
            _canvas.Box(0, _layout.SongY, w, PanelLayout.SongH, "SONG", Dos.Gray, Dos.Blue, Dos.Yellow);
            _canvas.Box(0, _layout.PlayY, w, PanelLayout.StripH, "PLAY / ARPEGGIATOR / SAMPLES", Dos.Gray, Dos.Blue, Dos.Yellow);
            _canvas.Text(87, _layout.PlayY + 3, Cut($"SAMPLE {_slot + 1}: {_app.Patch.Samples[_slot] ?? "empty"}", 39), Dos.White, Dos.Blue);
            _canvas.Box(0, _layout.PianoY, w, PanelLayout.PianoH, $"KEYBOARD  OCT {_octave}", Dos.Gray, Dos.Blue, Dos.Yellow);
        }
        if (ScreenArea is { } screen) _visual.Draw(_canvas, screen);
        for (int i = 0; i < _widgets.Count; i++)
            if (_widgets[i].Page == _page)
                _widgets[i].Draw(new(_canvas, _app, i == _selected, Accents[_widgets[i].Section]));
        if (_page == _layout.ExtrasPage)
        {
            _canvas.Text(103, _layout.ExtrasY + 4, $"OCT {_octave}  NOTE {NoteNames.Of(_app.Note)}", Dos.Gray, Dos.Blue);
            _visual.Draw(_canvas, new(0, _layout.VisualY, w, _layout.VisualH));
        }
        if (_app.Settings.ShowCables) DrawCables();
        DrawStatus();
        foreach (var b in _bar) b.Draw(new(_canvas, _app, false, Dos.White));
        switch (_overlay)
        {
            case Overlay.Help: DrawHelp(); break;
            case Overlay.Presets: DrawPresets(); break;
            case Overlay.Save: DrawSave(); break;
        }
    }

    /// <summary>The small display under the groove and studio sections, when there is room for one.</summary>
    private Rectangle? ScreenArea
    {
        get
        {
            int top = _page == _layout.StudioPage ? _layout.StudioEnd : _page == _layout.LinesPage ? _layout.LinesEnd : _layout.StatusY;
            return _layout.StatusY - top >= 7 ? new(0, top, PanelLayout.Width, _layout.StatusY - top) : null;
        }
    }

    private void Section(int x, int w, string title, params (int Y, string Title)[] rules)
    {
        _canvas.Box(x, PanelLayout.Top, w, PanelLayout.PanelH, title, Dos.Gray, Dos.Blue, Dos.Yellow);
        foreach (var (y, t) in rules) _canvas.Rule(x, y, w, t, Dos.Gray, Dos.Blue, Dos.White);
    }

    private const int TabX = 13, TabW = 7;
    private int TabAt(int x) => x >= TabX && x < TabX + TabW * _layout.Pages ? (x - TabX) / TabW : -1;

    private void DrawTitle()
    {
        _canvas.Fill(0, 0, PanelLayout.Width, 1, Dos.Gray);
        _canvas.Text(1, 0, "DRONE SYNTH", Dos.Red, Dos.Gray);
        for (int i = 0; i < _layout.Pages; i++)
        {
            bool on = i == _page;
            _canvas.Fill(TabX + i * TabW, 0, TabW, 1, on ? Dos.Blue : Dos.Gray);
            _canvas.Centre(TabX + i * TabW, 0, TabW, _layout.PageNames[i], on ? Dos.Yellow : Dos.Black, on ? Dos.Blue : Dos.Gray);
        }
        _canvas.Centre(TabX + TabW * _layout.Pages + 1, 0, 56, _app.MorphProgress is { } m ? $"[ {_app.Patch.Name} - MORPH {m * 100:0}% ]" : $"[ {_app.Patch.Name} ]", Dos.Black, Dos.Gray);
        string right = _app.Engine.Recorder is { } r ? $"● REC {r.Length:hh\\:mm\\:ss} ".Replace('●', '•')
            : _app.Engine.Muted ? "MUTED "
            : _app.Engine.SleepRemaining is { Ticks: > 0 } left ? $"SLEEP {(int)left.TotalMinutes}:{left.Seconds:00} "
            : _host.AudioStatus() + " ";
        _canvas.Text(PanelLayout.Width - right.Length, 0, right, _app.Engine.Recorder is not null || _app.Engine.Muted ? Dos.Red : Dos.Black, Dos.Gray);
    }

    private void DrawLfo()
    {
        // Rate lights
        foreach (var (x, v) in new[] { (7, _app.Engine.Lfo1), (22, _app.Engine.Lfo2) })
            _canvas.Put(x, 9, '•', v > 0.33f ? Dos.BrightRed : v > -0.33f ? Dos.Red : Dos.Black, Dos.Blue);
        // Pictures of the two selected waves with the current position marked
        for (int tap = 1; tap <= 2; tap++)
        {
            int x0 = tap == 1 ? 2 : 16, wave = (int)_app.Get(tap == 1 ? ParamId.LfoWave1 : ParamId.LfoWave2);
            for (int i = 0; i < 12; i++)
            {
                float v = LfoWaves.Eval(tap, wave, (i + 0.5f) / 12f);
                int y = Math.Clamp((int)((0.5f - v * 0.5f) * 6), 0, 5);
                bool here = (int)((tap == 1 ? _app.Engine.LfoPhase : _app.Engine.LfoPhase2) * 12) == i;
                for (int j = 0; j < 3; j++) _canvas.Put(x0 + i, 23 + j, ' ', Dos.Gray, Dos.Black);
                _canvas.Put(x0 + i, 23 + y / 2, (y & 1) == 0 ? '▀' : '▄', here ? Dos.White : Dos.BrightRed, Dos.Black);
            }
        }
    }

    private float _meterL, _meterR;
    private void DrawMeters()
    {
        var (l, r) = _app.Engine.TakePeaks();
        _meterL = MathF.Max(l, _meterL * 0.92f);
        _meterR = MathF.Max(r, _meterR * 0.92f);
        const int width = 28;
        for (int row = 0; row < 2; row++)
        {
            float v = row == 0 ? _meterL : _meterR;
            int lit = (int)(Math.Clamp((20 * MathF.Log10(v + 1e-6f) + 48) / 48, 0, 1) * width);
            _canvas.Put(PanelLayout.MixX + 2, PanelLayout.MeterY + row, row == 0 ? 'L' : 'R', Dos.Gray, Dos.Blue);
            for (int i = 0; i < width; i++)
                _canvas.Put(PanelLayout.MixX + 4 + i, PanelLayout.MeterY + row, i < lit ? '■' : '·',
                    i >= lit ? Dos.BrightBlue : i > width - 4 ? Dos.BrightRed : i > width - 9 ? Dos.Yellow : Dos.BrightGreen, Dos.Blue);
        }
    }

    private void DrawCables()
    {
        JackWidget Find(Jack j) => _widgets.OfType<JackWidget>().First(w => w.Jack == j);
        foreach (var c in _app.Patch.Cables)
        {
            JackWidget a = Find(c.From), b = Find(c.To);
            // A cable to another page runs off the edge that leads there.
            Point From(JackWidget j) => j.Page == _page ? j.Hole : new(j.Hole.X, j.Page > _page ? _layout.StatusY : 0);
            if (a.Page == _page || b.Page == _page) Hang(From(a), From(b), JackWidget.CableColor(c));
        }
        if (_pending is not null && _held == _pending && _mouseCell != _pending.Hole) Hang(_pending.Hole, _mouseCell, Dos.Yellow);
    }

    /// <summary>Draws a cable drooping between two points, deeper the longer it is.</summary>
    private void Hang(Point a, Point b, Color color)
    {
        float sag = 2.5f + Math.Abs(a.X - b.X) * 0.06f;
        int steps = Math.Max(24, Math.Abs(a.X - b.X) * 2);
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            int x = (int)MathF.Round(a.X + (b.X - a.X) * t), y = (int)MathF.Round(a.Y + (b.Y - a.Y) * t + sag * 4 * t * (1 - t));
            _canvas.PutBehind(x, y, '•', color);
        }
    }

    private static string JackName(Jack j) => j switch
    {
        Jack.LfoRateIn => "LFO RATE in", Jack.LfoResetIn => "LFO RESET in", Jack.Wave1Out => "WAVE I out", Jack.Wave2Out => "WAVE II out",
        Jack.Pitch1In => "PITCH I in", Jack.Pwm1In => "PWM I in", Jack.Cutoff1In => "CUTOFF I in", Jack.Drone1Out => "DRONE I out",
        Jack.Pitch2In => "PITCH II in", Jack.Pwm2In => "PWM II in", Jack.Cutoff2In => "CUTOFF II in", Jack.Drone2Out => "DRONE II out",
        Jack.AuxIn => "AUX in", Jack.MainOut => "MAIN out", Jack.RandomOut => "RANDOM out", Jack.DriftOut => "DRIFT out", Jack.ClockOut => "CLOCK out", Jack.KickOut => "KICK out", Jack.BassOut => "BASS out", _ => "PHONES out",
    };

    private static string SectionName(int s) => s switch { 0 => "LFO", 1 => "DRONE I", 2 => "DRONE II", 3 => "MIXER", 4 => "EFFECTS", 5 => "EXTRAS", 6 => "MOTION",
        7 => "GROOVE", 8 => "DRUMS", 12 => "SAMPLER", 13 => "SONG", 14 => "PLAY", _ => Groove.LineNames[s - PanelLayout.LineSection] };

    private string ValueText(ParamWidget p) => p.Id == ParamId.Pitch2 && _app.Get(ParamId.PitchLink) >= 0.5f
        ? $"PITCH I {Knob.LinkedOffset(_app.Get(p.Id))}" : p.Info.Format(_app.Get(p.Id));

    private string Describe(Widget w)
    {
        switch (w)
        {
            case ParamWidget p:
                string cc = _app.Settings.MidiMap.FirstOrDefault(m => m.Value == p.Id.ToString()) is { Value: not null } map ? $"  [MIDI {map.Key}]" : "";
                return $"{SectionName(w.Section)} {p.Info.Name} = {ValueText(p)}{cc}   {p.Info.Help}";
            case JackWidget j:
                var cables = _app.Patch.Cables.Where(c => c.From == j.Jack || c.To == j.Jack).ToList();
                return JackName(j.Jack) + (cables.Count == 0 ? _layout.Touch ? "   Drag to another jack to patch" : "   Enter or drag to patch a cable"
                    : "   " + string.Join(", ", cables.Select(c => $"{JackName(c.From)} > {JackName(c.To)} {c.Level * 100:0}%")) + (_layout.Touch ? "" : "   Del unplugs"));
            case DrumCell d:
                return $"{Groove.DrumNames[d.Drum]} step {d.Step + 1}: {HitAt(d) switch { Hit.On => "hit", Hit.Accent => "accent", Hit.Maybe => "maybe (plays half the time)", _ => "off" }}   "
                    + (_layout.Touch ? "Tap to change, slide to paint, hold to clear" : "Click or Enter changes it, drag paints a row, Del clears");
            case SongCell g:
                var at = SlotAt(g);
                return $"SONG {g.Step + 1}: {(at.Pattern == 0 ? "empty" : $"pattern {(char)('A' + at.Pattern - 1)}, {at.Bars} bars, {(at.Parts == Parts.All ? "everything" : at.Parts == Parts.Drones ? "drones only" : at.Parts.ToString().ToLowerInvariant() + " and drones")}")}   "
                    + (_layout.Touch ? "Tap top, middle or bottom" : "Enter pattern, +/- bars, A parts, Del clears");
            case NoteCell n:
                var s = NoteAt(n);
                return $"{Groove.LineNames[n.Line]} step {n.Step + 1}: {(s.IsRest ? "rest" : NoteNames.Of(s.Note) + (s.Accent ? " accent" : "") + (s.Slide ? " slide" : ""))}   "
                    + (_layout.Touch ? "Drag for the note, tap for on/off" : "Drag or +/- for the note, Enter on/off, A accent, D slide");
            case Piano when _layout.Touch: return "KEYBOARD   Slide to play; - and + change octave; hold for middle C";
            case Piano: return "KEYBOARD   Click or drag to play; [ ] changes octave; Del or right-click returns to middle C (PITCH as set)";
            default: return "Enter to use";
        }
    }

    private void DrawStatus()
    {
        const int w = PanelLayout.Width;
        int y = _layout.StatusY, room = (_layout.Touch ? PanelLayout.BarX : w) - 2;
        _canvas.Fill(0, y, w, 1, Dos.Cyan);
        _canvas.Text(1, y, Cut(Describe(Selected), room), Dos.Black, Dos.Cyan);
        _canvas.Fill(0, y + 1, w, 1, Dos.Gray);
        string msg = _app.Message;
        if (msg.Length > 0) _canvas.Text(1, y + 1, Cut(msg, room), Dos.Red, Dos.Gray);
        else _canvas.Text(1, y + 1, Cut(_layout.Touch
            ? "Drag knobs up/down, double-tap resets. Drag jack to jack; hold a jack to unplug."
            : _noteMode
            ? "NOTES: Z-M low, Q-P high, [ ] octave   Arrows select   +/- adjust (Shift fine, Ctrl coarse)   F6 back to controls"
            : "Arrows select   W/S or +/- adjust (Shift fine, Ctrl coarse)   Enter use/patch   G next page   Space play   Ctrl+Z undo   F1 help", room), Dos.Black, Dos.Gray);
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

    private int RowHeight => _layout.Touch ? 2 : 1;
    private int PresetRows => _layout.Compact ? 10 : _layout.Touch ? 14 : 20;
    private Rectangle PresetBox => new(40, (_layout.Height - PresetRows * RowHeight - 6) / 2, 48, PresetRows * RowHeight + 6);
    private int PresetTop => PresetBox.Y + 2;
    private Rectangle SaveBox => new(39, _layout.Height / 2 - 4, 50, 8);
    private int PresetScroll => Math.Clamp(_presetIndex - PresetRows / 2, 0, Math.Max(0, _presets.Count - PresetRows));

    private void Window(Rectangle r, string title)
    {
        for (int y = r.Y + 1; y <= r.MaxExtentY + 1; y++) // DOS drop shadow
            for (int x = r.X + 2; x <= r.MaxExtentX + 2; x++) _canvas.Put(x, y, ' ', Dos.DarkGray, Dos.Black);
        _canvas.Fill(r.X, r.Y, r.Width, r.Height, Dos.Gray);
        _canvas.Box(r.X, r.Y, r.Width, r.Height, title, Dos.Black, Dos.Gray, Dos.Red);
    }

    private void DrawPresets()
    {
        Window(PresetBox, _picking ? $"SAMPLE {_slot + 1}" : "PRESETS");
        for (int i = 0; i < PresetRows && i + PresetScroll < _presets.Count; i++)
        {
            var (name, user) = _presets[i + PresetScroll];
            bool on = i + PresetScroll == _presetIndex;
            _canvas.Text(PresetBox.X + 3, PresetTop + i * RowHeight, " " + name.PadRight(32) + (_picking ? "         " : user ? "    USER " : "BUILT-IN "), on ? Dos.Yellow : Dos.Black, on ? Dos.Blue : Dos.Gray);
        }
        string hint = _confirmDelete is not null ? "Delete again to confirm"
            : _layout.Touch ? "Tap to choose, tap again to load" : _picking ? "↑↓ choose  Enter load  Del delete the file" : "↑↓ choose  Enter load  M morph  Del delete";
        int y = PresetBox.MaxExtentY;
        _canvas.Centre(PresetBox.X + 1, y - 3, 46, hint, _confirmDelete is null ? Dos.Black : Dos.Red, Dos.Gray);
        for (int i = 0; i < PresetActions.Length; i++)
        {
            if (_picking && i == 1) continue;
            int x = PresetBox.X + 2 + i * 11;
            _canvas.Fill(x, y - 2, 10, 2, Dos.Blue);
            _canvas.Centre(x, y - 2, 10, PresetActions[i], Dos.White, Dos.Blue);
            for (int k = 0; k < 10; k++) _canvas.Put(x + k, y - 1, '▄', Dos.Black, Dos.Blue);
        }
    }

    private void DrawSave()
    {
        Window(SaveBox, "SAVE PRESET");
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 2, "Name:", Dos.Black, Dos.Gray);
        bool blink = Environment.TickCount64 / 400 % 2 == 0;
        _canvas.Text(SaveBox.X + 9, SaveBox.Y + 2, (_name + (blink ? "█" : " ")).PadRight(26), Dos.Yellow, Dos.Blue);
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 4, _confirmReplace is null ? "" : _layout.Touch ? "That name exists. Tap here to replace it" : "That name exists. Enter again to replace it", Dos.Red, Dos.Gray);
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 5, _layout.Touch ? "Tap here to save, outside to cancel" : "Enter: save   Esc: cancel", Dos.Black, Dos.Gray);
    }

    private static readonly string[] HelpText =
    [
        "MOUSE",
        "  Drag a knob up/down, or scroll    Shift = fine",
        "  Double-click a knob               back to default",
        "  Click a switch or selector        change it",
        "  Drag from jack to jack            patch a cable",
        "  Scroll on an input jack           cable level, -100% to +100%",
        "  Right-click a jack / the piano    unplug / back to neutral pitch",
        "  Click the display                 fill the screen",
        "",
        "KEYBOARD",
        "  Arrows, Tab, 1-9                  select a control / section",
        "  G / Space                         next page / play and stop",
        "  W/S, +/-, PgUp/PgDn               adjust (Shift fine, Ctrl coarse)",
        "  Home / End / Del                  minimum / maximum / default",
        "  Enter                             use a switch, button or jack",
        "  F6                                play notes with the letter keys",
        "  Ctrl+Z  Ctrl+S  Ctrl+Q            undo / save preset / quit",
        "  Ctrl+L                            the modern look, and back",
        "",
        "GOOD TO KNOW",
        "  The drones never stop. Notes only move their pitch; middle C",
        "  leaves PITCH as set. VOL/DRV above 80% overdrives the drone.",
        "  EVOLVE slowly moves controls for you; 0 returns them.",
        "  VOLUME is what you hear. MAIN is what gets recorded.",
        "  MORPH (in PRESETS) slowly turns this sound into another.",
        "  RAND steps to a new voltage every LFO cycle; DRIFT glides.",
        "",
        "GROOVE (drums and synth lines)",
        "  Click a drum step                 hit > accent > maybe > off",
        "  Drag along a drum row             paint steps",
        "  Drag a note up/down               pitch; click for on/off",
        "  Click under a note                accent / slide (keys A, D)",
        "  Right-click a step                clear it",
        "  PUMP lets the kick duck the drones. Patch KICK, CLOCK or BASS",
        "  into the drones to move them with the beat.",
        "",
        "STUDIO",
        "  GRAB samples the last bar you heard into the selected sample row.",
        "  Song slots: click the pattern, the bars or the parts. LOOP = SONG.",
        "  KEYS picks what notes play. REC writes them into the pattern.",
        "  ARP plays held keys, or that line's own steps, note by note.",
    ];

    private static readonly string[] TouchHelp =
    [
        "TOUCH",
        "  Drag a knob up/down               FINE slows it down",
        "  Double-tap a knob                 back to default",
        "  Tap a switch or selector          change it",
        "  Drag from jack to jack            patch a cable (or tap both)",
        "  Hold a jack / the piano           unplug / neutral pitch",
        "  - and +                           adjust the selected control",
        "  Tap the display                   fill the screen",
        "",
        "GOOD TO KNOW",
        "  The drones never stop. Notes only move their pitch; middle C",
        "  leaves PITCH as set. VOL/DRV above 80% overdrives the drone.",
        "  EVOLVE slowly moves controls for you; 0 returns them.",
        "  VOLUME is what you hear. MAIN is what gets recorded.",
        "  MORPH (in PRESETS) slowly turns this sound into another.",
        "  DRUMS: tap a step for hit > accent > maybe > off; slide to paint.",
        "  LINES: drag a note for pitch, tap under it for accent or slide.",
        "  Hold a step to clear it. GRAB samples the last bar you heard.",
    ];

    private void DrawHelp()
    {
        var text = _layout.Touch ? TouchHelp : HelpText;
        var r = new Rectangle(27, (_layout.Height - text.Length - 8) / 2, 74, text.Length + 8);
        Window(r, "HELP");
        for (int i = 0; i < text.Length; i++)
            _canvas.Text(r.X + 3, r.Y + 2 + i, text[i], text[i].StartsWith(' ') ? Dos.Black : Dos.Red, Dos.Gray);
        _canvas.Text(r.X + 3, r.MaxExtentY - 4, "Your files:", Dos.Red, Dos.Gray);
        _canvas.Text(r.X + 3, r.MaxExtentY - 3, "  " + Cut(_app.Store.Root, 66), Dos.Black, Dos.Gray);
        _canvas.Centre(r.X + 1, r.MaxExtentY - 1, r.Width - 2, _layout.Touch ? "Tap to close" : "Any key closes", Dos.Black, Dos.Gray);
    }
}
