using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Your own sounds: bringing them in, choosing them for any instrument, recording and editing them.</summary>
public sealed partial class PhoneApp
{
    private int _target = Groove.DrumCount; // the instrument samples are chosen for, counted like the mixer's tracks
    private string _pack = "";
    private List<(string Name, int Count)> _packs = [];

    // ---- Bringing them in -----------------------------------------------------------------------------------

    private sealed record Importing(SampleImport Import, Task<string> Work);
    private volatile Importing? _importing;

    /// <summary>Takes files, folders or ZIP packs into the samples, in the background. May be called from any thread.</summary>
    /// <param name="done">Called when all are read, for a host that made copies.</param>
    public void Import(IReadOnlyList<string> paths, Action? done = null)
    {
        if (_importing is not null) { _app.Say("Still adding the ones before. Try again in a moment"); done?.Invoke(); return; }
        var import = new SampleImport(_app.Store, _host.Decode);
        _importing = new(import, Task.Run(() => { try { return import.Run(paths); } finally { done?.Invoke(); } }));
    }

    /// <summary>For each frame: tells how an import went once it is ready, and shows what it brought.</summary>
    private void WatchImport()
    {
        if (_importing is not { Work.IsCompleted: true } ready) return;
        _importing = null;
        _app.Say(ready.Work.IsCompletedSuccessfully ? ready.Work.Result : $"Couldn't add them: {ready.Work.Exception?.InnerException?.Message}", 10);
        if (ready.Import.Added == 0 || _sheet is not (Sheet.None or Sheet.Samples)) { if (_sheet == Sheet.Samples) FillSamples(); return; }
        _pack = ready.Import.Pack ?? "";
        Open(Sheet.Samples);
        FillSamples();
    }

    // ---- Choosing -------------------------------------------------------------------------------------------

    internal static string TargetName(int track) => track >= Core.Mix.Drones ? track == Core.Mix.Drones ? "Drone I" : "Drone II" : track >= Core.Mix.Lines ? Sections[3].Tabs[track - Core.Mix.Lines] : RowNames[track];
    internal static SKColor TargetColour(int track) => track >= Core.Mix.Drones ? track == Core.Mix.Drones ? Theme.Drone1 : Theme.Drone2 : track >= Core.Mix.Lines ? Theme.Lines[track - Core.Mix.Lines] : Theme.Beat;
    /// <summary>Every instrument in the order they are shown in.</summary>
    private static readonly int[] TargetOrder = [.. Groove.RowOrder, .. Enumerable.Range(Core.Mix.Lines, Core.Mix.Tracks - Core.Mix.Lines)];

    private void OpenSamples(int target)
    {
        _target = target;
        // Where its sample is now, or else where you were last.
        if (_app.Patch.SoundOf(target) is { } now) _pack = SampleName.PackOf(now);
        Open(Sheet.Samples);
        FillSamples();
    }

    private void FillSamples()
    {
        _app.Try("read your samples", () =>
        {
            _packs = [.. _app.Store.Packs()];
            if (_pack.Length > 0 && _packs.All(p => p.Name != _pack)) _pack = "";
            _samples = [.. _app.Store.Samples(_pack)];
        });
        // In a pack, those meant for this drum come first.
        if (_pack.Length > 0) { int kind = _target is >= Groove.DrumCount and < Core.Mix.Lines ? SampleName.Percussion : _target; _samples = [.. _samples.OrderBy(s => SampleName.DrumOf(s) == kind ? 0 : 1)]; }
    }

    private void Hear(int track)
    {
        if (track < Core.Mix.Lines) _app.Engine.Groove.Audition(track);
        else if (track < Core.Mix.Drones && _app.Get(ParamId.Play) == 0) _app.Preview(track - Core.Mix.Lines, Groove.HomeNotes[track - Core.Mix.Lines]);
    }

    private void SamplesSheet(SKRect r)
    {
        var c = TargetColour(_target);
        string? now = _app.Patch.SoundOf(_target);
        void Aim(int by)
        {
            _target = TargetOrder[(Array.IndexOf(TargetOrder, _target) + by + TargetOrder.Length) % TargetOrder.Length];
            FillSamples();
        }
        var tools = r.CutBottom(44);
        r.Bottom -= 8;
        var top = r.CutTop(44);
        r.Top += 8;
        _kit.Button(top.CutLeft(44), "target-", "‹", () => Aim(-1), size: 20);
        var own = top.CutRight(84);
        _kit.Button(top.CutRight(44), "target+", "›", () => Aim(1), size: 20);
        own.Left += 6;
        _kit.Button(own, "own-sound", "Built-in", () => { _app.UseSample(_target, null); Hear(_target); }, now is null ? c : null);
        top = top.Inset(8, 2);
        _kit.Text(now is null ? _target is >= Groove.DrumCount and < Core.Mix.Lines ? "Empty" : "Plays its built-in sound" : SampleName.Short(now), top.CutBottom(16), 12, Theme.Muted);
        _kit.Text($"For {TargetName(_target)}", top, 16, c, true);

        var mic = _app.Engine.Mic;
        if (mic is not null) { Recording(r, tools, mic); return; }
        bool busy = _importing is not null;
        _kit.Button(tools.Cell(0, 2, gap: 8), "import", busy ? $"Adding… {_importing!.Import.Added}" : "Import", () => { if (!busy) _host.PickSounds(); }, busy ? Theme.Motion : Theme.Go, 15);
        _kit.Button(tools.Cell(1, 2, gap: 8), "mic", "Record", () => _app.StartMic(), size: 15);

        if (_pack.Length > 0)
        {
            var head = r.CutTop(38);
            r.Top += 8;
            _kit.Button(head.CutLeft(64), "pack-back", "‹ All", () => { _pack = ""; _scroll = 0; FillSamples(); });
            _kit.Button(head.CutRight(112), "pack-kit", "Make a kit", () => _app.KitFrom(_pack), Theme.Beat);
            _kit.Text(_pack, head.Inset(8, 0), 15, Theme.Text, true);
        }
        int packs = _pack.Length > 0 ? 0 : _packs.Count;
        if (packs + _samples.Count == 0)
        {
            _kit.Paragraph(Computer ? "No samples yet. Drag sound files, a folder or a ZIP pack onto this window, or record one."
                : "No samples yet. Import takes sound files and whole packs as they are sold, in a ZIP file. You can also record one, or use Grab on the Samples page.", r.Inset(4, 8), 15, Theme.Muted);
            return;
        }
        List(r, packs + _samples.Count, (i, whole, seen) =>
        {
            if (i < packs)
            {
                var (pack, count) = _packs[i];
                Row(whole, seen, $"pack:{i}", pack, count == 1 ? "1 sound" : $"{count} sounds", now is not null && SampleName.PackOf(now) == pack, () => { _pack = pack; _scroll = _scrollSpeed = 0; FillSamples(); },
                    (_confirmDelete == pack + "/" ? "Sure?" : "Delete", Theme.Danger, () => Delete(pack + "/", () => _app.Store.DeletePack(pack), FillSamples)));
                return;
            }
            string name = _samples[i - packs];
            int kind = SampleName.DrumOf(name);
            Row(whole, seen, $"sample:{i - packs}", SampleName.Short(name), kind < 0 ? "" : kind == SampleName.Percussion ? "Percussion" : RowNames[kind], now == name,
                () => { _app.UseSample(_target, name); Hear(_target); },
                ("Edit", null, () => OpenEditor(name)),
                (_confirmDelete == name ? "Sure?" : "Delete", Theme.Danger, () => Delete(name, () => _app.Store.DeleteSample(name), FillSamples)));
        });
    }

    private void Recording(SKRect r, SKRect tools, MicTake mic)
    {
        _kit.Paragraph(_app.Get(ParamId.Play) > 0 && r.Height > 120 ? "Listening. The beat is playing too, so use headphones or stop it first." : "Listening. Up to 30 seconds.", r.CutTop(44), 14, Theme.Muted);
        _kit.Text($"{mic.Seconds:0.0} s", r.CutTop(Math.Min(50, r.Height / 2)), 30, Theme.Text, true);
        var bar = new SKRect(r.Left, r.MidY - 8, r.Right, r.MidY + 8);
        _kit.Box(bar, Theme.Raised, 8);
        _kit.Box(new(bar.Left, bar.Top, bar.Left + Math.Max(16, bar.Width * Math.Min(1, MathF.Sqrt(mic.Level))), bar.Bottom), mic.Level > 0.98f ? Theme.Danger : Theme.Go, 8);
        void Stop() { if (_app.StopMic() is { } take) { _pack = ""; Edit(take, false); } }
        _kit.Button(tools, "mic-stop", "Stop", Stop, Theme.Danger, 16);
        if (mic.Full) Stop();
    }

    // ---- Editing --------------------------------------------------------------------------------------------

    private Sample? _edited;
    private bool _editKept, _leaving; // it is in a file as it is now; and a tap to leave without that was answered with a warning
    private readonly Stack<Sample> _edits = new();
    private float _markFrom, _markTo = 1;
    private (Sample? Of, float[] Peaks) _shape = (null, []);
    private long _tryFrom;

    private void OpenEditor(string name)
    {
        Sample? s = null;
        if (_app.Try($"open {SampleName.Short(name)}", () => s = _app.Store.LoadSample(name))) Edit(s!, true);
    }

    private void Edit(Sample s, bool kept)
    {
        _edits.Clear();
        (_edited, _editKept, _leaving, _markFrom, _markTo, _tryFrom) = (s, kept, false, 0, 1, 0);
        Open(Sheet.Edit);
    }

    /// <summary>Back to the samples; changes that aren't saved need a second tap.</summary>
    private void LeaveEditor()
    {
        if (!_editKept && !_leaving) { _leaving = true; _app.Say("This isn't saved yet. Close again to leave it"); return; }
        _app.Engine.Groove.Try(null);
        _edited = null;
        _edits.Clear();
        Open(Sheet.Samples);
        FillSamples();
    }

    private void EditorSheet(SKRect r)
    {
        if (_edited is not { } s) return;
        bool low = r.Height < 360;
        int from = (int)(_markFrom * s.Frames), to = (int)(_markTo * s.Frames);
        bool all = _markFrom <= 0 && _markTo >= 1;
        void Change(Func<Sample, Sample> how, bool whole = true)
        {
            var next = how(s);
            if (ReferenceEquals(next, s)) return;
            _edits.Push(s);
            while (_edits.Count > 1 && _edits.Sum(e => (long)e.Data.Length) > 60_000_000) { var keep = _edits.Take(_edits.Count - 1).Reverse().ToArray(); _edits.Clear(); foreach (var e in keep) _edits.Push(e); }
            (_edited, _editKept, _leaving) = (next, false, false);
            if (whole) (_markFrom, _markTo) = (0, 1);
        }
        void Play()
        {
            _app.Engine.Groove.Try(all ? s : SampleEdit.Trim(s, from, to));
            _tryFrom = Environment.TickCount64;
        }

        // Keeping it
        var keep = r.CutBottom(low ? 38 : 46);
        r.Bottom -= 6;
        _kit.Button(keep.Cell(0, 4), "edit-play", all ? "Play" : "Play part", Play, Theme.Go, 14);
        _kit.Button(keep.Cell(1, 4), "edit-undo", "Undo", () => { if (_edits.TryPop(out var before)) (_edited, _editKept, _leaving, _markFrom, _markTo) = (before, false, false, 0, 1); }, size: 14);
        bool there = _app.Store.Has(s.Name);
        // A longer file than is used would lose its end, so that one only goes into a new file.
        bool over = there && !_edits.Append(s).Any(e => e.Cut);
        _kit.Button(keep.Cell(2, 4), "edit-save", "Save", () =>
        {
            if (!there) { SaveAs(s); return; }
            if (!over) { _app.Say("Only the first 30 seconds of this file are used. Save new keeps the original", 8); return; }
            if (_app.SaveSample(s)) { _editKept = true; _app.Say($"Saved {SampleName.Short(s.Name)}"); }
        }, _editKept || (there && !over) ? null : Theme.Drone1, 14);
        _kit.Button(keep.Cell(3, 4), "edit-new", "Save new", () => SaveAs(s), size: 14);

        // Its note, for playing it on a line or drone
        var note = r.CutBottom(low ? 34 : 42);
        r.Bottom -= 6;
        int root = RootNote.Of(s);
        void Root(int n) => Change(e => e with { Root = Math.Clamp(n, 0, 127), RootSure = true }, false);
        var words = note.CutLeft(note.Width * 0.3f);
        _kit.Text("Recorded at", words, 13, Theme.Muted, align: -1);
        _kit.Button(note.Cell(0, 5), "root-octave-", "−12", () => Root(root - 12));
        _kit.Button(note.Cell(1, 5), "root-", "−", () => Root(root - 1), size: 18);
        _kit.Text(NoteNames.Of(root), note.Cell(2, 5), 17, s.RootSure ? Theme.Text : Theme.Muted, true);
        _kit.Button(note.Cell(3, 5), "root+", "+", () => Root(root + 1), size: 18);
        _kit.Button(note.Cell(4, 5), "root-octave+", "+12", () => Root(root + 12));

        // Changing it
        var tools = r.CutBottom(low ? 74 : 90);
        r.Bottom -= 6;
        void Tool(int i, string id, string text, Action tap, SKColor? on = null) => _kit.Button(tools.Cell(i % 4, 4, i / 4, 2), id, text, tap, on);
        Tool(0, "edit-trim", "Trim", () => { if (all) _app.Say("Drag the two handles to the part you want, then tap Trim"); else Change(e => SampleEdit.Trim(e, from, to)); }, all ? null : Theme.Motion);
        Tool(1, "edit-silence", "Cut silence", () => Change(SampleEdit.CutSilence));
        Tool(2, "edit-loud", "Louder", () => Change(SampleEdit.Loudest, false));
        Tool(3, "edit-reverse", "Reverse", () => Change(SampleEdit.Reverse));
        Tool(4, "edit-in", "Fade in", () => Change(e => SampleEdit.Fade(e, from, all ? e.Frames / 4 : to, true), false));
        Tool(5, "edit-out", "Fade out", () => Change(e => SampleEdit.Fade(e, all ? e.Frames * 3 / 4 : from, to, false), false));
        Tool(6, "edit-loop", s.Loops ? "Loop: on" : "Loop: off", () => Change(e => e.Loops ? SampleEdit.Loop(e, 0, 0) : SampleEdit.Loop(e, from, to), false), s.Loops ? Theme.Drone1 : null);
        Tool(7, "edit-mark", "Mark all", () => (_markFrom, _markTo) = (0, 1));

        var info = r.CutBottom(18);
        _kit.Text($"{s.Seconds:0.00} s" + (all ? "" : $", marked {(to - from) / (float)s.Rate:0.00} s") + (s.Loops && !low ? ". The loop goes round while a note is held" : ""), info, 12, Theme.Muted);
        r.Bottom -= 4;
        Waveform(r, s);
    }

    private void SaveAs(Sample s) => _host.AskText("Save sample as", SampleName.Short(_app.Store.FreeName(s.Name)), text =>
    {
        string pack = SampleName.PackOf(s.Name), name = _app.Store.FreeName((pack.Length > 0 ? pack + "/" : "") + SampleName.Clean(text));
        if (!_app.SaveSample(s with { Name = name })) return;
        if (_edited is not null) { (_edited, _editKept) = (s with { Name = name }, true); _edits.Clear(); }
        _app.Say($"Saved {SampleName.Short(name)}");
    });

    /// <summary>The sound's picture, with a handle at each end of the marked part.</summary>
    private void Waveform(SKRect r, Sample s)
    {
        const float handle = 26;
        _kit.Box(r, Theme.Raised);
        var a = r.Inset(handle / 2 + 2, 6);
        int columns = 200;
        if (_shape.Of != s)
        {
            var peaks = new float[columns];
            for (int k = 0; k < columns; k++)
                for (long i = (long)k * s.Frames / columns, end = Math.Max(i + 1, (long)(k + 1) * s.Frames / columns); i < end && i < s.Frames; i++)
                    peaks[k] = MathF.Max(peaks[k], MathF.Max(MathF.Abs(s.Data[i * 2]), MathF.Abs(s.Data[i * 2 + 1])));
            _shape = (s, peaks);
        }
        float X(float at) => a.Left + a.Width * at;
        if (s.Loops) _kit.Box(new(X(s.LoopStart / (float)s.Frames), r.Top + 2, X(s.LoopEnd / (float)s.Frames), r.Bottom - 2), Theme.Drone1.WithAlpha(45), 4);
        for (int k = 0; k < columns; k++)
        {
            float at = (k + 0.5f) / columns, h = Math.Max(1, Math.Min(1, _shape.Peaks[k]) * a.Height / 2);
            _kit.Canvas.DrawRect(new(X(at) - a.Width / columns * 0.4f, a.MidY - h, X(at) + a.Width / columns * 0.4f, a.MidY + h), _kit.Fill(at >= _markFrom && at <= _markTo ? Theme.Motion : Theme.Muted.WithAlpha(110)));
        }
        float played = _tryFrom == 0 ? 2 : _markFrom + (Environment.TickCount64 - _tryFrom) / 1000f / s.Seconds;
        if (played <= _markTo) _kit.Box(new(X(played) - 1, r.Top, X(played) + 1, r.Bottom), Theme.Text, 0);

        float At(Finger f) => Math.Clamp((f.At.X - a.Left) / a.Width, 0, 1);
        // Anywhere on the picture moves the nearer handle.
        _kit.Zone(new("wave-mark", r)
        {
            Slop = 1,
            Down = f => { float at = At(f); f.Memory = at < (_markFrom + _markTo) / 2; Mark(f); },
            Move = Mark,
        });
        void Mark(Finger f)
        {
            float least = Math.Max(0.002f, 64f / s.Frames);
            if (least >= 0.5f) return;
            if (f.Memory is true) _markFrom = Math.Clamp(At(f), 0, _markTo - least); else _markTo = Math.Clamp(At(f), _markFrom + least, 1);
        }
        foreach (float at in new[] { _markFrom, _markTo })
        {
            _kit.Box(new(X(at) - 1.5f, r.Top, X(at) + 1.5f, r.Bottom), Theme.Text, 0);
            _kit.Canvas.DrawCircle(X(at), r.Bottom - 14, 9, _kit.Fill(Theme.Text));
        }
    }

    // ---- Kits -----------------------------------------------------------------------------------------------

    private List<UserKit> _userKits = [];

    private void OpenKits() { FillKits(); OpenTones("Drum kits", Tones.Kits, AllDrums); }

    private void FillKits()
    {
        _userKits = [];
        foreach (string name in _app.Store.Kits()) _app.Try($"read {name}", () => _userKits.Add(_app.Store.LoadKit(name)));
    }

    private void AskKitName() => _host.AskText("Save this kit as", "My kit", name => { if (_app.SaveKit(name)) FillKits(); });
}
