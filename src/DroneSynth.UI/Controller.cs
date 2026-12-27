using System.Collections.Concurrent;
using DroneSynth.Core;

namespace DroneSynth.UI;

/// <summary>Everything the user can do, independent of drawing: the panel, keyboard and MIDI all go through here.</summary>
public sealed class Controller : IDisposable
{
    public SynthEngine Engine { get; }
    public PresetStore Store { get; }
    public AppSettings Settings { get; }
    public IMidiInput? Midi { get; }
    public IAuxInput? Aux { get; }
    public Patch Patch { get; private set; }

    private readonly Stack<Patch> _undo = new();
    private readonly Random _random = new();
    private readonly ConcurrentQueue<MidiMessage> _controls = new();
    private readonly object _noteLock = new();
    private readonly List<int> _held = [];
    private float _bend;
    private int _note = 60;
    private ParamId? _lastEdit;
    private long _lastEditTime, _messageUntil, _lastSave;
    private string _message = "";
    private bool _dirty;

    /// <summary>The control waiting for a MIDI knob to be moved, if any.</summary>
    public ParamId? Learning { get; private set; }

    public Controller(SynthEngine engine, PresetStore store, IMidiInput? midi = null, IAuxInput? aux = null)
    {
        (Engine, Store, Midi, Aux) = (engine, store, midi, aux);
        Settings = store.LoadSettings();
        Patch = store.LoadSession() ?? PresetStore.Factory[1].Clone();
        Engine.Load(Patch);
        if (midi is not null) midi.Received += OnMidi;
    }

    // ---- Messages -------------------------------------------------------------------------------------------

    public void Say(string text, int seconds = 5)
    {
        _message = text;
        _messageUntil = Environment.TickCount64 + seconds * 1000;
    }
    public string Message => Environment.TickCount64 < _messageUntil ? _message : "";

    // ---- Controls -------------------------------------------------------------------------------------------

    public float Get(ParamId id) => Patch[id];

    /// <summary>Sets a control. A run of changes to one control counts as a single undo step.</summary>
    public void Set(ParamId id, float value)
    {
        value = Params.Get(id).Clamp(value);
        if (value == Patch[id]) return;
        long now = Environment.TickCount64;
        if (_lastEdit != id || now - _lastEditTime > 1000) PushUndo();
        (_lastEdit, _lastEditTime) = (id, now);
        Patch[id] = value;
        Engine.SetParam(id, value);
        _dirty = true;
    }

    /// <summary>Moves a control by knob travel, or by whole options for a selector.</summary>
    public void Nudge(ParamId id, float travel, int options)
    {
        var info = Params.Get(id);
        Set(id, Get(id) + (info.Options is null ? travel : options));
    }

    /// <summary>Next option, wrapping round.</summary>
    public void Cycle(ParamId id) => Set(id, (Get(id) + 1) % Params.Get(id).Steps);
    public void Reset(ParamId id) => Set(id, Params.Get(id).Default);

    private void PushUndo()
    {
        _undo.Push(Patch.Clone());
        if (_undo.Count > 200)
        {
            var keep = _undo.Take(100).Reverse().ToArray();
            _undo.Clear();
            foreach (var p in keep) _undo.Push(p);
        }
        _lastEdit = null;
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var p)) { Say("Nothing to undo"); return; }
        Patch = p;
        _lastEdit = null;
        _dirty = true;
        Engine.Load(Patch);
        Say("Undone");
    }

    /// <summary>Switches to another sound but keeps the listening volume and key routing as they are.</summary>
    public void Load(Patch p)
    {
        PushUndo();
        var next = p.Clone();
        foreach (var id in new[] { ParamId.PhonesVolume, ParamId.KeyTarget }) next[id] = Patch[id];
        Patch = next;
        Engine.Load(next);
        _dirty = true;
    }

    public void Randomize()
    {
        Load(Randomizer.Create(_random, Patch));
        Say("New random sound. Ctrl+Z goes back");
    }

    // ---- Patch cables ---------------------------------------------------------------------------------------

    public void Connect(Jack a, Jack b)
    {
        if (a == b) return;
        if (Jacks.IsOutput(a) == Jacks.IsOutput(b)) { Say("A cable needs one output and one input"); return; }
        PushUndo();
        Patch.Connect(a, b);
        CablesChanged();
        Say("Connected. Scroll on the input jack (or +/-) to set the cable's level");
    }

    public void Disconnect(Jack j)
    {
        if (!Patch.Cables.Any(c => c.From == j || c.To == j)) return;
        PushUndo();
        Patch.Disconnect(j);
        CablesChanged();
        Say("Unplugged");
    }

    public void NudgeCable(Jack input, float amount)
    {
        int i = Patch.Cables.FindIndex(c => c.To == input);
        if (i < 0) return;
        var c = Patch.Cables[i];
        Patch.Cables[i] = c with { Level = MathF.Round(Math.Clamp(c.Level + amount, -1f, 1f), 3) };
        CablesChanged();
    }

    private void CablesChanged() { Engine.SetCables(Patch.Cables); _dirty = true; }

    // ---- Notes ----------------------------------------------------------------------------------------------

    /// <summary>The MIDI note the drones are following; 60 leaves the PITCH knobs as set.</summary>
    public int Note { get { lock (_noteLock) return _note; } }

    /// <summary>Drones never stop, so notes only move the pitch: the newest held note wins and the last one stays.</summary>
    public void NoteOn(int note)
    {
        lock (_noteLock) { _held.Remove(note); _held.Add(note); _note = note; UpdatePitch(); }
    }

    public void NoteOff(int note)
    {
        lock (_noteLock)
        {
            if (!_held.Remove(note) || _held.Count == 0) return;
            _note = _held[^1];
            UpdatePitch();
        }
    }

    /// <summary>Back to middle C, where the PITCH knobs are heard as set.</summary>
    public void NeutralNote() { lock (_noteLock) { _held.Clear(); _note = 60; UpdatePitch(); } }

    public void ReleaseNotes() { lock (_noteLock) _held.Clear(); }

    private void UpdatePitch() => Engine.KeyVolts = (_note - 60 + _bend * 2f) / 12f;

    // ---- MIDI -----------------------------------------------------------------------------------------------

    private void OnMidi(MidiMessage m)
    {
        if (m.IsNoteOn) NoteOn(m.Data1);
        else if (m.IsNoteOff) NoteOff(m.Data1);
        else if (m.IsPitchBend) lock (_noteLock) { _bend = ((m.Data2 << 7 | m.Data1) - 8192) / 8192f; UpdatePitch(); }
        else if (m.IsControlChange) _controls.Enqueue(m);
    }

    public void Learn(ParamId? id)
    {
        Learning = Learning is null ? id : null;
        if (Learning is { } p) Say($"Move a MIDI knob to control {Params.Get(p).Name}, or press F7 to cancel", 30);
        else Say("MIDI learn cancelled");
    }

    private void HandleControl(MidiMessage m)
    {
        if (Learning is { } target)
        {
            foreach (int old in Settings.MidiMap.Where(p => p.Value == target.ToString()).Select(p => p.Key).ToList()) Settings.MidiMap.Remove(old);
            Settings.MidiMap[m.Data1] = target.ToString();
            Learning = null;
            Try("save settings", () => Store.SaveSettings(Settings));
            Say($"MIDI control {m.Data1} now moves {Params.Get(target).Name}");
        }
        if (Settings.MidiMap.TryGetValue(m.Data1, out var name) && Enum.TryParse<ParamId>(name, out var id) && Enum.IsDefined(id))
            Set(id, m.Data2 / 127f * Params.Get(id).Max);
    }

    // ---- Recording, aux, housekeeping ------------------------------------------------------------------------

    public void ToggleRecording()
    {
        if (Engine.Recorder is { } r) { StopRecording(r); return; }
        Try("start recording", () =>
        {
            var file = Path.Combine(Store.RecordingsFolder, $"drone_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.wav");
            Engine.Recorder = new WavRecorder(file);
            Say($"Recording to {file}");
        });
    }

    private void StopRecording(WavRecorder r)
    {
        Engine.Recorder = null;
        r.Dispose();
        Say(r.Error is null ? $"Saved {r.FilePath}" : $"Recording failed: {r.Error.Message}", 15);
    }

    public void ToggleAux()
    {
        if (Aux is null) { Say("Live input isn't available here"); return; }
        string? error = Aux.SetEnabled(!Aux.Enabled);
        Say(error ?? (Aux.Enabled ? "Live input on. Turn up AUX LEVEL; use headphones to avoid feedback" : "Live input off"));
    }

    public bool SavePreset(string name)
    {
        name = PresetStore.CleanName(name);
        if (name.Length == 0) { Say("Type a name using letters or numbers"); return false; }
        return Try("save preset", () => { Patch.Name = name; Store.SaveUser(Patch); Say($"Saved {name}"); });
    }

    public bool Try(string what, Action action)
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException)
        {
            Say($"Couldn't {what}: {e.Message}", 10);
            return false;
        }
    }

    /// <summary>Called every frame.</summary>
    public void Update()
    {
        while (_controls.TryDequeue(out var m)) HandleControl(m);
        if (Engine.Recorder is { Error: not null } r) StopRecording(r);
        if (_dirty && Environment.TickCount64 - _lastSave > 5000) SaveSession();
    }

    private void SaveSession()
    {
        _dirty = false;
        _lastSave = Environment.TickCount64;
        Try("save session", () => Store.SaveSession(Patch));
    }

    public void Dispose()
    {
        if (Midi is not null) Midi.Received -= OnMidi;
        if (Engine.Recorder is { } r) StopRecording(r);
        SaveSession();
        Try("save settings", () => Store.SaveSettings(Settings));
    }
}
