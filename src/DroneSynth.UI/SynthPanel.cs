using DroneSynth.Core;
using SadConsole;
using SadConsole.Input;
using SadRogue.Primitives;

namespace DroneSynth.UI;

/// <summary>The whole screen: draws the panel and turns mouse and keyboard input into controller actions.</summary>
public sealed class SynthPanel : ScreenSurface
{
    private enum Overlay { None, Help, Presets, Save }

    private readonly Controller _app;
    private readonly Canvas _canvas;
    private readonly Visualizer _visual;
    private readonly List<Widget> _widgets;
    private readonly Action _toggleFullScreen, _quit;
    private readonly Func<string> _audioStatus;

    private int _selected;
    private bool _noteMode, _bigVisual;
    private int _octave = 4;
    private JackWidget? _pending;
    private Point _mouseCell;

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
    private string? _confirmDelete, _confirmReplace;

    public SynthPanel(Controller app, Func<string> audioStatus, Action toggleFullScreen, Action quit)
        : base(PanelLayout.Width, PanelLayout.Height)
    {
        (_app, _audioStatus, _toggleFullScreen, _quit) = (app, audioStatus, toggleFullScreen, quit);
        _canvas = new Canvas(Surface);
        _visual = new Visualizer(app.Engine);
        _widgets = PanelLayout.Build(new(
        [
            ("HELP", () => _overlay = Overlay.Help, null),
            ("PRESETS", OpenPresets, null),
            ("SAVE", OpenSave, null),
            ("RANDOM", app.Randomize, null),
            ("RECORD", app.ToggleRecording, () => app.Engine.Recorder is not null),
            ("PLAY KEYS", ToggleNoteMode, () => _noteMode),
            ("MIDI LEARN", LearnSelected, () => app.Learning is not null),
            ("CABLES", () => app.Settings.ShowCables = !app.Settings.ShowCables, () => app.Settings.ShowCables),
            ("LIVE INPUT", app.ToggleAux, () => app.Aux?.Enabled ?? false),
            ("DISPLAY", NextDisplay, null),
            ("FULLSCREEN", toggleFullScreen, null),
            ("MUTE", () => app.Engine.Muted = !app.Engine.Muted, () => app.Engine.Muted),
        ], () => (_octave + 1) * 12));
        _selected = _widgets.FindIndex(w => w is Knob { Id: ParamId.Pitch1 });
        UseKeyboard = UseMouse = true;
        FocusOnMouseClick = true;
    }

    private Widget Selected => _widgets[_selected];
    private void Select(Widget w) => _selected = _widgets.IndexOf(w);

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

    private void OpenPresets()
    {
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
    }

    private void LoadPreset()
    {
        var (name, user) = _presets[_presetIndex];
        _app.Try("load preset", () =>
        {
            _app.Load(user ? _app.Store.LoadUser(name) : PresetStore.Factory.First(p => p.Name == name));
            _app.Say($"Loaded {name}");
        });
    }

    private void DeletePreset()
    {
        var (name, user) = _presets[_presetIndex];
        if (!user) { _app.Say("Built-in presets can't be deleted"); return; }
        if (_confirmDelete != name) { _confirmDelete = name; return; }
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
        }
    }

    private void PlugInto(JackWidget j)
    {
        if (_pending is null)
        {
            _pending = j;
            j.Pending = true;
            _app.Say($"Cable from {JackName(j.Jack)}: choose {(Jacks.IsOutput(j.Jack) ? "an input" : "an output")}, Esc cancels", 30);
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
        else if (w is Piano) _octave = Math.Clamp(_octave + direction, 0, 7);
    }

    // ---- Mouse ----------------------------------------------------------------------------------------------

    public override bool ProcessMouse(MouseScreenObjectState state)
    {
        var mouse = state.Mouse;
        bool down = mouse.LeftButtonDown, right = mouse.RightButtonDown;
        _mouseCell = state.SurfaceCellPosition;
        bool pressed = down && !_wasDown, released = !down && _wasDown, rightPressed = right && !_wasRight;
        (_wasDown, _wasRight) = (down, right);
        int wheel = Math.Sign(mouse.ScrollWheelValueChange) * -1; // SadConsole counts wheel-down as positive

        if (_bigVisual) { if (pressed) _bigVisual = false; return true; }
        if (_overlay != Overlay.None) { OverlayMouse(pressed, wheel); return true; }

        bool shift = GameHost.Instance.Keyboard.IsKeyDown(Keys.LeftShift) || GameHost.Instance.Keyboard.IsKeyDown(Keys.RightShift);
        var over = _widgets.FirstOrDefault(w => w.Area.Contains(_mouseCell));

        if (pressed) Press(over, mouse.ScreenPosition.Y);
        else if (down && _held is not null) Drag(mouse.ScreenPosition.Y, shift);
        else if (released)
        {
            Drag(mouse.ScreenPosition.Y, shift); // the last movement can arrive together with the release
            Release(over);
        }

        if (rightPressed && over is JackWidget jack) { Select(jack); _app.Disconnect(jack.Jack); }
        else if (rightPressed && over is Piano) _app.NeutralNote();
        else if (rightPressed) CancelCable();
        if (wheel != 0 && over is not null and not Button) { Select(over); Adjust(over, wheel, shift, false); }
        return true;
    }

    private void Press(Widget? over, int pixelY)
    {
        _held = over;
        _dragged = false;
        _lastDragY = pixelY;
        if (over is null)
        {
            if (_mouseCell.Y >= PanelLayout.VisualY && _mouseCell.Y < PanelLayout.VisualY + PanelLayout.VisualH) _bigVisual = true;
            return;
        }
        Select(over);
        long now = Environment.TickCount64;
        bool twice = _lastClick == over && now - _lastClickTime < 350;
        (_lastClick, _lastClickTime) = (twice ? null : over, now);

        switch (over)
        {
            case Knob k when twice && k.Info.Options is null: _app.Reset(k.Id); _held = null; break;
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
        else if (_held is Piano p && p.NoteAt(_mouseCell) is var note && note != _playedByMouse)
        {
            _app.NoteOn(note);
            _app.NoteOff(_playedByMouse);
            _playedByMouse = note;
        }
    }

    private void Release(Widget? over)
    {
        if (_playedByMouse >= 0) { _app.NoteOff(_playedByMouse); _playedByMouse = -1; }
        switch (_held)
        {
            case JackWidget when over is JackWidget target && target != _held && _pending is not null: PlugInto(target); break;
            case JackWidget when over != _held: CancelCable(); _app.Say("Cable cancelled"); break;
            case ParamWidget { Info.Options: not null } p when !_dragged && over == p:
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
            int row = _mouseCell.Y - PresetTop + PresetScroll;
            if (PresetBox.Contains(_mouseCell))
            {
                if (_mouseCell.Y >= PresetTop && _mouseCell.Y < PresetTop + PresetRows && row < _presets.Count)
                {
                    _presetIndex = row;
                    _confirmDelete = null;
                    LoadPreset();
                }
            }
            else _overlay = Overlay.None;
        }
        else if (pressed && _overlay == Overlay.Help) _overlay = Overlay.None;
        else if (pressed && !SaveBox.Contains(_mouseCell)) _overlay = Overlay.None;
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
        if (ctrl && key == Keys.Q) { _quit(); return; }
        if (key == Keys.F11) { _toggleFullScreen(); return; }
        if (key == Keys.F12) { _app.Engine.Muted = !_app.Engine.Muted; return; }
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
        if (key is >= Keys.F1 and <= Keys.F9) { _bigVisual = false; _widgets.OfType<Button>().ElementAt(key - Keys.F1).Press(); return; }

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
            case Keys.Enter or Keys.Space: Activate(Selected); break;
            case Keys.Delete or Keys.Back when Selected is ParamWidget p: _app.Reset(p.Id); break;
            case Keys.Delete or Keys.Back when Selected is JackWidget j: _app.Disconnect(j.Jack); break;
            case Keys.Delete or Keys.Back when Selected is Piano: _app.NeutralNote(); break;
            case Keys.OemOpenBrackets: _octave = Math.Max(0, _octave - 1); break;
            case Keys.OemCloseBrackets: _octave = Math.Min(7, _octave + 1); break;
            case >= Keys.D1 and <= Keys.D6: JumpTo(key - Keys.D1); break;
        }
    }

    private void JumpTo(int section) => _selected = _widgets.FindIndex(w => w.Section == section && w is Knob);

    private void Move(int dx, int dy)
    {
        if (Navigation.Next(_widgets, Selected, dx, dy) is { } w) Select(w);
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
                    case Keys.Up: MovePreset(-1); LoadPreset(); break;
                    case Keys.Down: MovePreset(1); LoadPreset(); break;
                    case Keys.Enter or Keys.F2: _overlay = Overlay.None; break;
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

    private static readonly Color[] Accents = [Dos.BrightRed, Dos.BrightGreen, Dos.BrightCyan, Dos.Yellow, Dos.Pink, Dos.BrightGreen];

    public override void Update(TimeSpan delta)
    {
        base.Update(delta);
        _app.Update();
        Draw();
        IsDirty = true;
    }

    private void Draw()
    {
        if (_bigVisual)
        {
            _visual.Draw(_canvas, new(0, 0, PanelLayout.Width, PanelLayout.Height));
            return;
        }
        const int w = PanelLayout.Width;
        _canvas.Fill(0, 0, w, PanelLayout.Height, Dos.Blue);
        DrawTitle();
        Section(PanelLayout.LfoX, PanelLayout.LfoW, "ULTRA LFO", (17, "DESTINATIONS"));
        Section(PanelLayout.Drone1X, PanelLayout.DroneW, "DRONE I", (4, "3340 OSCILLATOR I"), (17, "3320 FILTER I"));
        Section(PanelLayout.Drone2X, PanelLayout.DroneW, "DRONE II", (4, "3340 OSCILLATOR II"), (17, "3320 FILTER II"));
        Section(PanelLayout.MixX, PanelLayout.MixW, "MIXER", (12, "DELAY"), (18, "REVERB"));
        _canvas.Box(0, PanelLayout.ExtrasY, w, PanelLayout.ExtrasH, "EXTRAS", Dos.Gray, Dos.Blue, Dos.Yellow);
        DrawLfo();
        DrawMeters();
        for (int i = 0; i < _widgets.Count; i++)
            _widgets[i].Draw(new(_canvas, _app, i == _selected, Accents[_widgets[i].Section]));
        _canvas.Text(103, 31, $"OCT {_octave}  NOTE {NoteNames.Of(_app.Note)}", Dos.Gray, Dos.Blue);
        if (_app.Settings.ShowCables) DrawCables();
        _visual.Draw(_canvas, new(0, PanelLayout.VisualY, w, PanelLayout.VisualH));
        DrawStatus();
        switch (_overlay)
        {
            case Overlay.Help: DrawHelp(); break;
            case Overlay.Presets: DrawPresets(); break;
            case Overlay.Save: DrawSave(); break;
        }
    }

    private void Section(int x, int w, string title, params (int Y, string Title)[] rules)
    {
        _canvas.Box(x, PanelLayout.Top, w, PanelLayout.PanelH, title, Dos.Gray, Dos.Blue, Dos.Yellow);
        foreach (var (y, t) in rules) _canvas.Rule(x, y, w, t, Dos.Gray, Dos.Blue, Dos.White);
    }

    private void DrawTitle()
    {
        _canvas.Fill(0, 0, PanelLayout.Width, 1, Dos.Gray);
        _canvas.Text(1, 0, "DRONE SYNTH", Dos.Red, Dos.Gray);
        _canvas.Centre(0, 0, PanelLayout.Width, $"[ {_app.Patch.Name} ]", Dos.Black, Dos.Gray);
        string right = _app.Engine.Recorder is { } r ? $"● REC {r.Length:hh\\:mm\\:ss} ".Replace('●', '•')
            : _app.Engine.Muted ? "MUTED " : _audioStatus() + " ";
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
                bool here = (int)(_app.Engine.LfoPhase * 12) == i;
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
        Point Hole(Jack j) => _widgets.OfType<JackWidget>().First(w => w.Jack == j).Hole;
        foreach (var c in _app.Patch.Cables) Hang(Hole(c.From), Hole(c.To), JackWidget.CableColor(c));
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
        Jack.AuxIn => "AUX in", Jack.MainOut => "MAIN out", _ => "PHONES out",
    };

    private static string SectionName(int s) => s switch { 0 => "LFO", 1 => "DRONE I", 2 => "DRONE II", 3 => "MIXER", 4 => "EFFECTS", _ => "EXTRAS" };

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
                return JackName(j.Jack) + (cables.Count == 0 ? "   Enter or drag to patch a cable"
                    : "   " + string.Join(", ", cables.Select(c => $"{JackName(c.From)} > {JackName(c.To)} {c.Level * 100:0}%")) + "   Del unplugs");
            case Piano: return "KEYBOARD   Click or drag to play; [ ] changes octave; Del or right-click returns to middle C (PITCH as set)";
            default: return "Enter to use";
        }
    }

    private void DrawStatus()
    {
        const int w = PanelLayout.Width;
        _canvas.Fill(0, 46, w, 1, Dos.Cyan);
        _canvas.Text(1, 46, Cut(Describe(Selected), w - 2), Dos.Black, Dos.Cyan);
        _canvas.Fill(0, 47, w, 1, Dos.Gray);
        string msg = _app.Message;
        if (msg.Length > 0) _canvas.Text(1, 47, Cut(msg, w - 2), Dos.Red, Dos.Gray);
        else _canvas.Text(1, 47, _noteMode
            ? "NOTES: Z-M low, Q-P high, [ ] octave   Arrows select   +/- adjust (Shift fine, Ctrl coarse)   F6 back to controls"
            : "Arrows select   W/S or +/- adjust (Shift fine, Ctrl coarse)   Enter use/patch   Tab or 1-6 section   Ctrl+Z undo   F1 help", Dos.Black, Dos.Gray);
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

    private const int PresetRows = 20, PresetTop = 13;
    private static readonly Rectangle PresetBox = new(44, 10, 40, 27), SaveBox = new(39, 18, 50, 8);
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
        Window(PresetBox, "PRESETS");
        for (int i = 0; i < PresetRows && i + PresetScroll < _presets.Count; i++)
        {
            var (name, user) = _presets[i + PresetScroll];
            bool on = i + PresetScroll == _presetIndex;
            _canvas.Text(PresetBox.X + 3, PresetTop + i, name.PadRight(26) + (user ? "    USER" : "BUILT-IN"), on ? Dos.Yellow : Dos.Black, on ? Dos.Blue : Dos.Gray);
        }
        string hint = _confirmDelete is null ? "↑↓ or click: load   Del: delete" : $"Press Del again to delete";
        _canvas.Centre(PresetBox.X + 1, PresetBox.MaxExtentY - 2, 38, hint, _confirmDelete is null ? Dos.Black : Dos.Red, Dos.Gray);
        _canvas.Centre(PresetBox.X + 1, PresetBox.MaxExtentY - 1, 38, "Enter or Esc: close", Dos.Black, Dos.Gray);
    }

    private void DrawSave()
    {
        Window(SaveBox, "SAVE PRESET");
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 2, "Name:", Dos.Black, Dos.Gray);
        bool blink = Environment.TickCount64 / 400 % 2 == 0;
        _canvas.Text(SaveBox.X + 9, SaveBox.Y + 2, (_name + (blink ? "█" : " ")).PadRight(26), Dos.Yellow, Dos.Blue);
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 4, _confirmReplace is null ? "" : "That name exists. Enter again to replace it", Dos.Red, Dos.Gray);
        _canvas.Text(SaveBox.X + 3, SaveBox.Y + 5, "Enter: save   Esc: cancel", Dos.Black, Dos.Gray);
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
        "  Arrows, Tab, 1-6                  select a control / section",
        "  W/S, +/-, PgUp/PgDn               adjust (Shift fine, Ctrl coarse)",
        "  Home / End / Del                  minimum / maximum / default",
        "  Enter                             use a switch, button or jack",
        "  F6                                play notes with the letter keys",
        "  Ctrl+Z  Ctrl+S  Ctrl+Q            undo / save preset / quit",
        "",
        "GOOD TO KNOW",
        "  The drones never stop. Notes only move their pitch; middle C",
        "  leaves PITCH as set. VOL/DRV above 80% overdrives the drone.",
        "  EVOLVE slowly moves controls for you; 0 returns them.",
        "  VOLUME is what you hear. MAIN is what gets recorded.",
    ];

    private void DrawHelp()
    {
        var r = new Rectangle(27, 7, 74, HelpText.Length + 8);
        Window(r, "HELP");
        for (int i = 0; i < HelpText.Length; i++)
            _canvas.Text(r.X + 3, r.Y + 2 + i, HelpText[i], HelpText[i].StartsWith(' ') ? Dos.Black : Dos.Red, Dos.Gray);
        _canvas.Text(r.X + 3, r.MaxExtentY - 4, "Your files:", Dos.Red, Dos.Gray);
        _canvas.Text(r.X + 3, r.MaxExtentY - 3, "  " + Cut(_app.Store.Root, 66), Dos.Black, Dos.Gray);
        _canvas.Centre(r.X + 1, r.MaxExtentY - 1, r.Width - 2, "Any key closes", Dos.Black, Dos.Gray);
    }
}
