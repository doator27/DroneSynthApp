using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Panels that slide over the page: presets, samples, a control's details, updates and everything else.</summary>
public sealed partial class PhoneApp
{
    private ParamId _detail;
    private string _detailLabel = "";
    private float _scroll, _scrollSpeed;
    private string? _confirmDelete;
    private List<(string Name, bool User)> _presets = [];
    private List<string> _samples = [];

    private void DrawSheet(SKRect screen, SKRect safe)
    {
        _kit.Canvas.DrawRect(screen, _kit.Fill(new(0, 0, 0, 150)));
        _kit.Zone(new("shade", screen) { Tap = _ => CloseSheet() });
        float width = Math.Min(screen.Width - safe.Left - safe.Right, _sheet == Sheet.Wave && _wide ? 860 : 520), top = safe.Top + 12, room = screen.Height - top - safe.Bottom;
        float height = Math.Min(room, _sheet switch
        {
            Sheet.More => Computer ? 460 : _updates is null ? 440 : 600,
            Sheet.Themes => 620,
            Sheet.Sync => 430,
            Sheet.Style => 760,
            Sheet.Triplet => 520,
            Sheet.Edit => 600,
            Sheet.OwnMeters => 560,
            Sheet.Mood => 760,
            Sheet.Genre => 680,
            Sheet.Wave => 760,
            Sheet.Blank => 560,
            Sheet.Control => 300,
            Sheet.Update => 260,
            _ => Math.Max(room * 0.8f, 330),
        });
        var r = new SKRect(screen.MidX - width / 2, screen.Height - safe.Bottom - height, screen.MidX + width / 2, screen.Height - safe.Bottom);
        _kit.Box(new(r.Left, r.Top, r.Right, r.Bottom + 40), Theme.Card, 22);
        _kit.Zone(new("sheet", r)); // stops taps reaching the shade
        r = r.Inset(16, 12);
        var head = r.CutTop(44);
        _kit.IconButton(head.CutRight(44), "close", Icon.Close, CloseSheet);
        r.Top += 8;
        switch (_sheet)
        {
            case Sheet.More: Title(head, "More"); More(r); break;
            case Sheet.Presets: Title(head, "Presets"); Presets(r); break;
            case Sheet.Samples: Title(head, _app.Engine.Mic is null ? "Samples" : "Recording"); SamplesSheet(r); break;
            case Sheet.Control: Title(head, _detailLabel); Control(r); break;
            case Sheet.Key: Title(head, _app.ActiveScale > 0 || _app.Get(ParamId.Scale) > 0 ? _app.KeyName : "Key"); KeySheet(r); break;
            case Sheet.Library: Title(head, "Drop in"); LibrarySheet(r); break;
            case Sheet.Tones: Title(head, _toneTitle); TonesSheet(r); break;
            case Sheet.Meter: Title(head, _meterTrack < 0 ? "Time signatures" : _meterFor == 1 ? "Drum kit time signature" : _meterFor == 2 ? "Time signature of all" : $"{TrackName(_meterTrack)} time signature"); MeterSheet(r); break;
            case Sheet.Mood: Title(head, "Mood"); MoodSheet(r); break;
            case Sheet.Genre: Title(head, "Genre"); GenreSheet(r); break;
            case Sheet.Wave: Title(head, $"{Waves.Parts[_wavePart]} wave"); WaveSheet(r); break;
            case Sheet.Themes: Title(head, "Themes"); ThemesSheet(r); break;
            case Sheet.Sync: Title(head, "Headphone sync"); SyncSheet(r); break;
            case Sheet.Triplet: Title(head, $"{TrackName(_tripletTrack)} triplet"); TripletSheet(r); break;
            case Sheet.Style: Title(head, "Styles for Random"); StyleSheet(r); break;
            case Sheet.Blank: Title(head, "Blank slate"); BlankSheet(r); break;
            case Sheet.Keys: Title(head, "Keyboard and mouse"); KeysSheet(r); break;
            case Sheet.Midi: Title(head, "MIDI keyboards"); MidiSheet(r); break;
            case Sheet.Edit: Title(head, SampleName.Short(_edited?.Name ?? "")); EditorSheet(r); break;
            case Sheet.OwnMeters: Title(head, "My time signatures"); OwnMetersSheet(r); break;
            case Sheet.Update: Title(head, "Update"); Update(r); break;
        }
    }

    private void CloseSheet() { if (_sheet == Sheet.Edit) LeaveEditor(); else Close(); }

    /// <summary>Every theme as a small picture of itself. Tapping one changes the app at once.</summary>
    private void ThemesSheet(SKRect r)
    {
        if (Theme.Now.Trip != Trip.None)
        {
            bool moves = _app.Settings.ThemeMoves;
            _kit.Button(r.CutBottom(38), "theme-moves", moves ? "The background moves" : "The background stands still", () =>
            {
                _app.Settings.ThemeMoves = !moves;
                _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
            }, moves ? Theme.Drone1 : null, 14);
            r.Bottom -= 8;
        }
        int columns = r.Height < 300 ? 6 : r.Width > 400 ? 4 : 3, rows = (Look.All.Length + columns - 1) / columns;
        for (int i = 0; i < Look.All.Length; i++)
        {
            var look = Look.All[i];
            var cell = r.Cell(i % columns, columns, i / columns, rows, 8);
            bool here = look == Theme.Now;
            float round = 12 * look.Round;
            void Piece(SKRect at, SKColor c, float corner) => _kit.Canvas.DrawRoundRect(at, corner, corner, _kit.Fill(c));
            Piece(cell, look.Trip == Trip.None ? look.Floor : look.Swirl[1], round);
            if (look.Trip != Trip.None) // a few of its bands
                for (int k = 0; k < look.Swirl.Length; k++) _kit.Canvas.DrawRoundRect(cell.Inset(0.8f + k * 1.2f), round, round, _kit.Stroke(look.Swirl[k], 1.3f));
            var card = cell.Inset(5);
            Piece(card, look.Card, round * 0.7f);
            card = card.Inset(8, 5);
            var colours = card.CutBottom(Math.Min(14, card.Height * 0.3f));
            SKColor[] some = [look.Drone1, look.Drone2, look.Motion, look.Beat, look.Blue, look.Pink];
            for (int k = 0; k < some.Length; k++) Piece(colours.Cell(k, some.Length, gap: 3), some[k], 4 * look.Round);
            if (card.Height > 42 && card.Width > 84) _kit.Text(look.About, card.CutBottom(card.Height * 0.44f), 12, look.Muted, align: -1);
            _kit.Text(look.Name, card, 15, look.Text, true, -1);
            _kit.Canvas.DrawRoundRect(cell.Inset(1), round, round, _kit.Stroke(here ? Theme.Drone1 : Theme.Line, here ? 3 : 1));
            _kit.Zone(new($"theme:{look.Name}", cell) { Tap = _ =>
            {
                Theme.Use(look.Name);
                _app.Settings.Theme = look.Name;
                _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
            } });
        }
    }

    /// <summary>Matches the screen to Bluetooth headphones that are later than they say.</summary>
    private void SyncSheet(SKRect r)
    {
        bool wireless = _host.Wireless == true, low = r.Height < 300;
        int late = _app.Engine.Listening.Behind * 1000 / SynthEngine.SampleRate, extra = _app.Settings.HeadphoneDelay;
        r.Top += _kit.Paragraph(wireless
            ? "Bluetooth plays everything a little late. The playheads, pictures and recorded notes wait for it. If the dot flashes before you hear the beat, press Later."
            : "Bluetooth headphones play everything a little late, and the screen waits for them. Connect a pair to adjust it here.", r, low ? 13 : 15, Theme.Muted) + 8;
        if (!low)
        {
            const string live = "Keys and pads you tap still sound late over Bluetooth. For playing live, use the speaker or a cable.";
            _kit.Paragraph(live, r.CutBottom(_kit.Paragraph(live, r, 13, Theme.Muted, false) + 4), 13, Theme.Muted);
            r.Bottom -= 6;
        }
        var row = r.CutBottom(46);
        r.Bottom -= 8;
        void Move(int to)
        {
            _app.Settings.HeadphoneDelay = Math.Clamp(to, -500, 1000);
            _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
        }
        if (wireless)
        {
            _kit.Button(row.Cell(0, 3, gap: 8), "sync-earlier", "Earlier", () => Move(extra - 20), size: 15);
            _kit.Button(row.Cell(1, 3, gap: 8), "sync-reset", extra == 0 ? "Automatic" : $"{extra:+0;-0} ms", () => Move(0), extra == 0 ? null : Theme.Drone1, 15);
            _kit.Button(row.Cell(2, 3, gap: 8), "sync-later", "Later", () => Move(extra + 20), size: 15);
        }
        bool playing = _app.Get(ParamId.Play) > 0;
        var side = r.CutRight(Math.Min(130, r.Width * 0.4f));
        _kit.Button(new(side.Left, side.MidY - 23, side.Right, side.MidY + 23), "sync-play", playing ? "Stop" : "Play", () => _app.Cycle(ParamId.Play), playing ? Theme.Go : null, 15);
        int step = _app.Engine.Groove.Step;
        bool flash = step >= 0 && step % 4 == 0;
        var at = new SKPoint(r.Left + 40, r.MidY);
        _kit.Canvas.DrawCircle(at, 26, _kit.Fill(flash ? Theme.Beat : Theme.Raised));
        _kit.Text(_app.Engine.Listening.Known ? $"{late} ms late" : "", new(at.X + 40, r.Top, r.Right - 6, r.Bottom), 17, Theme.Text, true, -1);
    }

    private void Title(SKRect r, string s) => _kit.Text(s, r, 20, Theme.Text, true, -1);

    private void More(SKRect r)
    {
        var parts = _updates is null ? [r] : r.Share(false, 10, 1.95f, 1);
        bool recording = _app.Engine.Recorder is not null, live = _app.Aux?.Enabled == true, low = parts[0].Height < 260;
        void Item(int i, string id, string text, Action tap, SKColor? on = null, bool close = true) =>
            _kit.Button(parts[0].Cell(i % (low ? 3 : 2), low ? 3 : 2, i / (low ? 3 : 2), low ? Computer ? 5 : 4 : Computer ? 7 : 6, 8), id, text, () => { if (close) Close(); tap(); }, on, 15);
        Item(0, "random", "Random sound", _app.Randomize);
        Item(1, "record", recording ? "Stop recording" : "Record", _app.ToggleRecording, recording ? Theme.Danger : null);
        Item(2, "save", "Save preset", AskSave);
        Item(3, "live", live ? "Live input is on" : "Live input", _app.ToggleAux, live ? Theme.Go : null);
        Item(4, "full", "Visualizer", OpenDisplay);
        Item(5, "blank", "Blank slate", () => Open(Sheet.Blank));
        Item(6, "midi", "MIDI keyboards", OpenMidi, _app.Midi?.Devices.Count > 0 ? Theme.Go : null);
        Item(7, "themes", "Themes", () => Open(Sheet.Themes));
        if (_host.RunsFreely is { } free)
            Item(8, "battery", free ? "Battery: unrestricted" : "Play with screen off", () =>
            {
                if (free) _app.Say("The battery saver leaves this app alone, so it can go on playing with the screen off");
                else _host.AskToRunFreely();
            }, free ? null : Theme.Motion);
        if (_host.Wireless is { } wireless) Item(9, "sync", "Headphone sync", () => Open(Sheet.Sync), wireless ? Theme.Go : null);
        Item(Computer ? 12 : 10, "samples", "My samples", () => OpenSamples(_target));
        Item(Computer ? 13 : 11, "own-meters", "Time signatures", () => OpenOwnMeters([]));
        if (Computer)
        {
            Item(11, "keyboard", "Keys and mouse", () => Open(Sheet.Keys));
            Item(8, "fullscreen", "Full screen", _host.ToggleFullScreen);
            Item(9, "folder", "Open files folder", _host.OpenFolder);
            Item(10, "classic", "Classic panel", _host.ShowClassicPanel);
        }
        if (_updates is null) return;
        var b = parts[1];
        if (_host.AudioDetail is { Length: > 0 } sound) _kit.Text(sound, b.CutBottom(20), 12, Theme.Muted, align: -1);
        _kit.Text($"Version {_updates.CurrentVersion}", b.CutTop(22), 13, Theme.Muted, align: -1);
        var row = b.CutTop(46);
        _kit.Button(row.Cell(0, 2, gap: 8), "check", "Check for updates", () => { CheckForUpdate(); _updateOffered = true; Open(Sheet.Update); }, size: 14);
        bool auto = _app.Settings.CheckForUpdates;
        _kit.Button(row.Cell(1, 2, gap: 8), "auto", auto ? "Check daily: on" : "Check daily: off", () =>
        {
            _app.Settings.CheckForUpdates = !auto;
            _app.Try("save settings", () => _app.Store.SaveSettings(_app.Settings));
        }, auto ? Theme.Drone1 : null, 14);
        b.Top += 6;
        _kit.Paragraph("Checking asks GitHub for the newest version. Nothing about you is sent.", b, 12, Theme.Muted);
    }

    private void AskSave() => _host.AskText("Save preset as", TitleCase(_app.Patch.Name), name =>
    {
        // Saving over your own preset of the same name is what "save" means; say so rather than ask.
        bool existed = _app.Store.Exists(name);
        if (_app.SavePreset(name)) _app.Say(existed ? $"Replaced {name}" : $"Saved {name}");
    });

    private void OpenPresets()
    {
        _presets = [.. _app.Store.UserPresets().Select(n => (n, true)), .. PresetStore.Factory.Select(p => (p.Name, false))];
        Open(Sheet.Presets);
    }

    /// <summary>A list you can fling.</summary>
    private void List(SKRect r, int count, Action<int, SKRect, SKRect> row)
    {
        const float h = 52;
        float most = Math.Max(0, count * h - r.Height);
        if (!Touch.IsHeld("list")) { _scroll += _scrollSpeed; _scrollSpeed *= 0.92f; }
        _scroll = Math.Clamp(_scroll, 0, most);
        _kit.Zone(new("list", r) { Move = Fling });
        _kit.Canvas.Save();
        _kit.Canvas.ClipRect(r);
        for (int i = Math.Max(0, (int)(_scroll / h)); i < count && i * h - _scroll < r.Height; i++)
        {
            var whole = new SKRect(r.Left, r.Top + i * h - _scroll, r.Right, r.Top + (i + 1) * h - _scroll - 6);
            var seen = whole;
            if (seen.IntersectsWith(r)) { seen.Intersect(r); row(i, whole, seen); }
        }
        _kit.Canvas.Restore();
        if (most > 0) _kit.Box(new(r.Right - 3, r.Top + r.Height * _scroll / (count * h), r.Right, r.Top + r.Height * (_scroll + r.Height) / (count * h)), Theme.Muted, 1.5f);
    }
    private void Fling(Finger f) { _scroll -= f.Step.Y; _scrollSpeed = -f.Step.Y; }

    /// <summary>One line of a list: the name, and buttons at the right end.</summary>
    private void Row(SKRect whole, SKRect seen, string id, string name, string note, bool here, Action tap, params (string Text, SKColor? Color, Action Tap)[] buttons)
    {
        whole.Right -= 8;
        _kit.Box(whole, here ? Theme.Line : Theme.Raised);
        _kit.Zone(new(id, seen) { Move = Fling, Tap = _ => tap() });
        var words = whole.Inset(12, 4);
        for (int i = buttons.Length - 1; i >= 0; i--)
        {
            var b = words.CutRight(whole.Width < 400 && buttons.Length > 1 ? 60 : 76);
            words.Right -= 4;
            var (text, color, action) = buttons[i];
            _kit.Text(text, b, 13, color ?? Theme.Text, true);
            b.Intersect(seen);
            _kit.Zone(new($"{id}:{i}", b) { Move = Fling, Tap = _ => action() });
        }
        if (note.Length > 0) { _kit.Text(note, words.CutBottom(15), 11, Theme.Muted, align: -1); }
        _kit.Text(name, words, 16, here ? Theme.Drone1 : Theme.Text, true, -1);
    }

    private void Presets(SKRect r)
    {
        var tools = r.CutBottom(46);
        r.Bottom -= 8;
        _kit.Button(tools.Cell(0, 3, gap: 8), "save", "Save", () => { Close(); AskSave(); }, Theme.Drone1, 15);
        _kit.Button(tools.Cell(1, 3, gap: 8), "random", "Random", _app.Randomize, size: 15);
        _kit.Button(tools.Cell(2, 3, gap: 8), "blank", "Blank slate", () => Open(Sheet.Blank), size: 15);
        List(r, _presets.Count, (i, whole, seen) =>
        {
            var (name, user) = _presets[i];
            void With(Action<Patch> use) => _app.Try("load preset", () => use(user ? _app.Store.LoadUser(name) : PresetStore.Factory.First(p => p.Name == name)));
            var morph = ("Morph", (SKColor?)Theme.Motion, (Action)(() => With(_app.Morph)));
            bool here = _app.Patch.Name == name;
            if (user) Row(whole, seen, $"preset:{i}", TitleCase(name), "Yours", here, () => With(_app.Load), morph,
                (_confirmDelete == name ? "Sure?" : "Delete", Theme.Danger, () => Delete(name, () => _app.Store.DeleteUser(name), OpenPresets)));
            else Row(whole, seen, $"preset:{i}", TitleCase(name), "Built in", here, () => With(_app.Load), morph);
        });
    }

    /// <summary>The first tap asks, the second deletes.</summary>
    private void Delete(string name, Action delete, Action refresh)
    {
        if (_confirmDelete != name) { _confirmDelete = name; return; }
        float keep = _scroll;
        _app.Try("delete it", delete);
        refresh();
        _scroll = keep;
    }

    /// <summary>Asks for a control's value as a number.</summary>
    private void AskValue(ParamId id, string label)
    {
        var info = Params.Get(id);
        if (info.Options is { } options) { _host.AskText($"{label}, {options[0]} to {options[^1]}", info.Format(_app.Get(id)), s => _app.Type(id, s), TypedText.Number); return; }
        var typed = Typed.Of(id);
        _host.AskText($"{label}, {typed.Range}", typed.Text(_app.Get(id)), s => _app.Type(id, s), typed.Ratio ? TypedText.Ratio : TypedText.Number);
    }

    private void Control(SKRect r)
    {
        var info = Params.Get(_detail);
        r.Top += _kit.Paragraph(info.Help + ".", r, 15, Theme.Muted) + 8;
        var row = r.CutTop(56);
        r.Top += 10;
        void Fine(int by) => _app.Nudge(_detail, by * 0.005f, by);
        _kit.Button(row.CutLeft(64), "fine-", "−", () => Fine(-1), size: 24);
        _kit.Button(row.CutRight(64), "fine+", "+", () => Fine(1), size: 24);
        _kit.Text(Kit.Value(_detail, _app.Get(_detail)), row, 26, Theme.Text, true);
        if (Params.Get(_detail).Options is null) _kit.Zone(new("type-value", row) { Tap = _ => AskValue(_detail, _detailLabel) });
        var tools = r.CutTop(46);
        bool midi = _app.Midi is not null;
        _kit.Button(tools.Cell(0, midi ? 2 : 1, gap: 8), "reset", "Reset", () => _app.Reset(_detail), size: 15);
        if (midi) _kit.Button(tools.Cell(1, 2, gap: 8), "learn", _app.Learning is null ? "Link a MIDI knob" : "Cancel MIDI link", () => _app.Learn(_detail), _app.Learning is null ? null : Theme.Motion, 15);
    }

    private void Update(SKRect r)
    {
        var u = _updates!;
        string text = u.State switch
        {
            UpdateState.Checking => "Looking for a newer version…",
            UpdateState.UpToDate => $"You have the newest version, {u.CurrentVersion}.",
            UpdateState.Available => $"Version {u.NewVersion} is ready. You have {u.CurrentVersion}. Your presets and samples stay as they are.",
            UpdateState.Downloading => $"Downloading version {u.NewVersion}…",
            UpdateState.Installing => "Your phone will now ask whether to install it. The sound stops while it updates.",
            UpdateState.Failed => u.Problem + ".",
            _ => "",
        };
        r.Top += _kit.Paragraph(text, r, 16, Theme.Text) + 14;
        if (u.State == UpdateState.Downloading)
        {
            var bar = r.CutTop(12);
            _kit.Box(bar, Theme.Raised, 6);
            _kit.Box(new(bar.Left, bar.Top, bar.Left + Math.Max(12, bar.Width * u.Progress), bar.Bottom), Theme.Go, 6);
        }
        if (u.State is not (UpdateState.Available or UpdateState.Failed)) return;
        var row = r.CutTop(50);
        _kit.Button(row.Cell(0, 2, gap: 8), "later", "Not now", Close, size: 16);
        if (u.State == UpdateState.Available) _kit.Button(row.Cell(1, 2, gap: 8), "update", "Update", () => { _app.SaveSession(); _ = u.Download(); }, Theme.Go, 16);
        else _kit.Button(row.Cell(1, 2, gap: 8), "retry", "Try again", CheckForUpdate, size: 16);
    }
}
