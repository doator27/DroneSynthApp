using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Keys the interface understands on a computer. The window turns real keys into these.</summary>
public enum Key { Left, Right, Up, Down, Enter, Escape, Backspace, Delete, More, Less, MuchMore, MuchLess, NextTab, LastTab, NextPage, LastPage, Play, OctaveDown, OctaveUp,
    Help, Presets, Save, Random, Record, Link, Live, Visualizer, Mute, Undo }

/// <summary>What a computer adds: a mouse wheel and second button, a keyboard, and typing text without a phone's own keyboard.</summary>
public sealed partial class PhoneApp
{
    private bool Computer => _host.Computer;
    /// <summary>Puts instructions the way the device is used.</summary>
    private string Word(string s) => !Computer ? s : s.Replace("Tap ", "Click ").Replace("tap ", "click ").Replace("with a finger", "with the mouse");

    // ---- Typing ---------------------------------------------------------------------------------------------

    private sealed record Question(string Title, Action<string> Done) { public string Text = ""; public bool Fresh = true; }
    private Question? _question;
    /// <summary>Text is being typed, so letters aren't notes.</summary>
    public bool Typing => _question is not null;

    /// <summary>Asks for text on the screen itself, for hosts without a keyboard of their own to show.</summary>
    public void Ask(string title, string text, Action<string> done)
    {
        Touch.CancelAll();
        ReleaseKeys();
        _question = new(title, done) { Text = text };
    }

    /// <summary>A typed character. The first one replaces the suggestion, as if it were selected.</summary>
    public void Type(char c)
    {
        if (_question is not { } q || char.IsControl(c)) return;
        if (q.Fresh) (q.Text, q.Fresh) = ("", false);
        if (q.Text.Length < 40) q.Text += c;
    }

    private void Answer(bool ok)
    {
        var q = _question;
        _question = null;
        if (ok && q is not null) q.Done(q.Text);
    }

    private void DrawQuestion(SKRect screen, Question q)
    {
        _kit.Canvas.DrawRect(screen, _kit.Fill(new(0, 0, 0, 170)));
        _kit.Zone(new("ask-shade", screen) { Tap = _ => Answer(false) });
        float w = Math.Min(screen.Width - 24, 420);
        var r = new SKRect(screen.MidX - w / 2, screen.MidY - 90, screen.MidX + w / 2, screen.MidY + 90);
        _kit.Box(r, Theme.Card, 18);
        _kit.Zone(new("ask", r));
        r = r.Inset(16);
        _kit.Text(q.Title, r.CutTop(28), 17, Theme.Text, true, -1);
        r.Top += 6;
        var field = r.CutTop(48);
        _kit.Box(field, Theme.Back);
        _kit.Outline(field, Theme.Drone1);
        var inside = field.Inset(12, 0);
        float width = Math.Min(inside.Width, Theme.Font(17, false).MeasureText(q.Text));
        if (q.Fresh && width > 0) _kit.Box(new(inside.Left - 3, field.Top + 10, inside.Left + width + 3, field.Bottom - 10), Theme.Line, 3);
        _kit.Text(q.Text, inside, 17, Theme.Text, align: -1);
        if (Environment.TickCount64 / 500 % 2 == 0) _kit.Box(new(inside.Left + width + 2, field.Top + 12, inside.Left + width + 4, field.Bottom - 12), Theme.Text, 0);
        var row = r.CutBottom(44);
        _kit.Button(row.Cell(0, 2, gap: 8), "ask-cancel", "Cancel", () => Answer(false), size: 15);
        _kit.Button(row.Cell(1, 2, gap: 8), "ask-ok", "OK", () => Answer(true), Theme.Drone1, 15);
    }

    // ---- Mouse ----------------------------------------------------------------------------------------------

    /// <summary>The zone a pointer is over, if a click would do something there.</summary>
    public bool Clickable(SKPoint at) => Touch.At(at) is { } z && (z.Tap ?? z.Move ?? z.Down) is not null && z.Id is not ("shade" or "ask-shade" or "roll" or "display");

    /// <summary>The mouse wheel: scrolls lists and the piano roll, and turns whatever control it is over.</summary>
    public void Wheel(SKPoint at, float notches, bool sideways)
    {
        _focus = null;
        if (Touch.At(at) is not { } z) return;
        if (Touch.Zones.Any(l => l.Id == "list" && l.Area.Contains(at))) { _scroll -= notches * 52; _scrollSpeed = 0; }
        else if (z.Id is "roll" or "roll-keys")
        {
            if (sideways) _rollLeft -= notches * _rollSpan / 8f; else _rollTop[_tab[RollSection]] -= notches * 48;
        }
        else if (z.Id == "more-strip") { _moreScroll -= notches * 92; _moreSpeed = 0; }
        else if (z.Turn is not null) z.Turn(notches * (sideways ? 0.002f : 0.02f));
        else if (ControlOf(z) is { } id && Params.Get(id) is var info && (info.Options is null || z.Id == id.ToString() && info.Steps > 2)) _app.Nudge(id, notches * (sideways ? 0.002f : 0.02f), Math.Sign(notches));
    }

    /// <summary>The second mouse button: what a long press does, and in the piano roll it removes the note.</summary>
    public void SecondClick(SKPoint at)
    {
        _focus = null;
        if (Touch.At(at) is not { } z) return;
        if (z.Second is not null) z.Second(at); else z.Long?.Invoke();
    }

    /// <summary>The control a zone belongs to: its id, or that of one of its options.</summary>
    private static ParamId? ControlOf(Zone z)
    {
        string name = z.Id.Split(':')[0];
        return name.Length > 0 && char.IsUpper(name[0]) && Enum.TryParse<ParamId>(name, out var id) ? id : null;
    }

    // ---- Keyboard -------------------------------------------------------------------------------------------

    private string? _focus;
    private readonly Dictionary<int, int> _keys = [];

    /// <summary>Notes on the letter keys, like a piano: semitones above the C of the octave on the Play page.</summary>
    public void NoteKey(int semitone, bool down)
    {
        if (!down) { if (_keys.Remove(semitone, out int old)) _app.NoteOff(old); return; }
        if (Typing || _keys.ContainsKey(semitone)) return;
        int note = Math.Min(127, (_octave + 1) * 12 + semitone);
        _keys[semitone] = note;
        _app.NoteOn(note);
    }

    /// <summary>Lets go of every note key, for when the window stops hearing the keyboard.</summary>
    public void ReleaseKeys() { foreach (int n in _keys.Values) _app.NoteOff(n); _keys.Clear(); }

    public void Press(Key key)
    {
        if (_question is { } q)
        {
            if (key == Key.Enter) Answer(true);
            else if (key == Key.Escape) Answer(false);
            else if (key is Key.Backspace or Key.Delete) { q.Text = q.Fresh || q.Text.Length == 0 ? "" : q.Text[..^1]; q.Fresh = false; }
            return;
        }
        switch (key)
        {
            case Key.Left: Go(-1, 0); break;
            case Key.Right: Go(1, 0); break;
            case Key.Up: Go(0, -1); break;
            case Key.Down: Go(0, 1); break;
            case Key.Enter: if (Focused is { } z) Touch.Press(z); break;
            case Key.Escape:
                if (_app.Learning is not null) _app.Learn(null);
                else if (!Back()) _focus = null;
                break;
            case Key.More: Turn(1, 0.01f); break;
            case Key.Less: Turn(-1, 0.01f); break;
            case Key.MuchMore: Turn(1, 0.1f); break;
            case Key.MuchLess: Turn(-1, 0.1f); break;
            case Key.Backspace or Key.Delete: if (Focused is { } d) { if (ControlOf(d) is { } reset) _app.Reset(reset); else d.DoubleTap?.Invoke(); } break;
            case Key.NextTab or Key.LastTab: Page(_section); ChooseTab((_tab[_section] + (key == Key.NextTab ? 1 : Current.Tabs.Length - 1)) % Current.Tabs.Length); break;
            case Key.NextPage: Page((_section + 1) % Sections.Length); break;
            case Key.LastPage: Page((_section + Sections.Length - 1) % Sections.Length); break;
            case Key.Play: _app.Cycle(ParamId.Play); break;
            case Key.OctaveDown: ReleaseKeys(); MoveOctave(-1); break;
            case Key.OctaveUp: ReleaseKeys(); MoveOctave(1); break;
            case Key.Help: if (_sheet == Sheet.Keys) Close(); else Open(Sheet.Keys); break;
            case Key.Presets: if (_sheet == Sheet.Presets) Close(); else OpenPresets(); break;
            case Key.Save: AskSave(); break;
            case Key.Random: _app.Randomize(); break;
            case Key.Record: _app.ToggleRecording(); break;
            case Key.Link:
                if (_app.Learning is not null) _app.Learn(null);
                else if (Focused is { } f && ControlOf(f) is { } id) _app.Learn(id);
                else _app.Say("Choose a knob with the arrow keys first, then press F7. Or right-click the knob");
                break;
            case Key.Live: _app.ToggleAux(); break;
            case Key.Visualizer: if (_fullDisplay) ChangeVisual(1); else Close(); OpenDisplay(); break;
            case Key.Mute: _app.ToggleMute(); break;
            case Key.Undo: _app.Undo(); break;
        }
    }

    /// <summary>Goes to a page by its number, from 0.</summary>
    public void Page(int section)
    {
        if (section < 0 || section >= Sections.Length || Typing) return;
        Close();
        (_section, _fullDisplay, _focus) = (section, false, null);
    }

    private void Turn(int direction, float step)
    {
        if (Focused is not { } z) return;
        if (z.Turn is not null) { z.Turn(direction * step); return; }
        if (ControlOf(z) is not { } id) return;
        _app.Nudge(id, direction * step, direction);
    }

    private Zone? Focused => _focus is null ? null : Touch.Zones.LastOrDefault(z => z.Id == _focus);

    /// <summary>Moves the outline to the nearest control in a direction.</summary>
    private void Go(int dx, int dy)
    {
        // Only what is on top: with a panel open, the page under it is out of reach.
        var zones = Touch.Zones.ToList();
        zones.RemoveRange(0, zones.FindLastIndex(z => z.Id == "sheet") + 1);
        zones.RemoveAll(z => z.Id is "list" or "display" or "roll" or "roll-keys" or "roll-map" or "keys" or "wave-board" || z.Area.Width < 8 || z.Area.Height < 8);
        if (zones.Count == 0) return;
        if (zones.LastOrDefault(z => z.Id == _focus) is not { } from)
        {
            // Starts on the page itself rather than its menus.
            _focus = (zones.FirstOrDefault(z => ControlOf(z) is not null) ?? zones[0]).Id;
            return;
        }
        Zone? best = null;
        float least = float.MaxValue;
        var a = from.Area;
        foreach (var z in zones)
        {
            var b = z.Area;
            // Measured between middles, so a control inside another one, such as the plus on a stepper, can be reached too.
            float ahead = dx * (b.MidX - a.MidX) + dy * (b.MidY - a.MidY);
            if (z.Id == _focus || ahead < 4) continue;
            float beside = dx != 0 ? Math.Max(0, Math.Max(b.Top - a.Bottom, a.Top - b.Bottom)) : Math.Max(0, Math.Max(b.Left - a.Right, a.Left - b.Right));
            float middle = dx != 0 ? Math.Abs(b.MidY - a.MidY) : Math.Abs(b.MidX - a.MidX), score = ahead + beside * 4 + middle * 0.3f;
            if (score < least) (best, least) = (z, score);
        }
        bool list = Touch.Zones.FirstOrDefault(z => z.Id == "list") is { } l && l.Area.Contains(a.MidX, a.MidY);
        if (dy != 0 && list)
        {
            // Keeps the row in view, with some of the next one.
            var view = Touch.Zones.First(z => z.Id == "list").Area;
            if (dy > 0 ? a.Bottom + 52 > view.Bottom : a.Top - 52 < view.Top) { _scroll += dy * 52; _scrollSpeed = 0; if (best is null || !view.Contains(best.Area.MidX, best.Area.MidY)) return; }
        }
        if (best is not null) _focus = best.Id;
    }

    /// <summary>For tests: every control the arrow keys can get to on the page as it was last drawn.</summary>
    internal HashSet<string> Reachable()
    {
        _focus = null;
        Go(0, 1);
        var seen = new HashSet<string> { _focus! };
        var left = new Queue<string>(seen);
        while (left.TryDequeue(out string? at))
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                _focus = at;
                Go(dx, dy);
                if (seen.Add(_focus)) left.Enqueue(_focus);
            }
        _focus = null;
        return seen;
    }

    private void DrawFocus() { if (Focused is { } z) _kit.Outline(z.Area.Inset(-2), Theme.Text, 12, 2); }

    // ---- The list of keys -----------------------------------------------------------------------------------

    private static readonly (string Keys, string What)[] Shortcuts =
    [
        ("Z to M, Q to P", "Play notes, with the black keys on the row above"), ("[ and ]", "Octave down, up"), ("Space", "Start or stop the beat"),
        ("Ctrl+1 to Ctrl+8", "Go to a page"), ("Tab, Shift+Tab", "Next, previous tab"), ("Ctrl+Tab", "Next page"),
        ("Arrow keys", "Choose a control"), ("+ and −", "Turn it"), ("Page Up, Page Down", "Turn it a lot"), ("Enter", "Press it"), ("Delete", "Put it back to where it started"),
        ("Esc", "Close what is open"), ("Ctrl+Z", "Undo"), ("Ctrl+S or F3", "Save the preset"), ("F1", "This list"), ("F2", "Presets"), ("F4", "Random sound"), ("F5", "Record"),
        ("F7", "Link the chosen control to a MIDI knob"), ("F9", "Live input"), ("F10", "Visualizer, and the next one"), ("F11", "Full screen"), ("F12", "Mute"),
        ("Ctrl and + or −", "Everything larger, smaller"), ("Ctrl+L", "Classic panel, and back"), ("Ctrl+Q", "Quit"),
        ("Mouse wheel", "Turn a knob or scroll. Shift is finer, and sideways in the piano roll"), ("Double-click", "Put a knob back to where it started"),
        ("Right-click", "Fine control and MIDI for a knob. In the piano roll, removes a note"),
    ];

    private void KeysSheet(SKRect r) => List(r, Shortcuts.Length, (i, whole, _) =>
    {
        whole.Right -= 8;
        _kit.Box(whole, Theme.Raised);
        var words = whole.Inset(12, 0);
        _kit.Text(Shortcuts[i].Keys, words.CutLeft(Math.Min(150, words.Width * 0.38f)), 14, Theme.Drone1, true, -1);
        words.Left += 8;
        _kit.Text(Shortcuts[i].What, words, 14, Theme.Text, align: -1);
    });
}
