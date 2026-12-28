using System.Collections.Concurrent;

namespace DroneSynth.Core;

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
    private Patch? _morphFrom, _morphTo;
    private long _morphStart;
    private bool _sleeping, _playedBefore;

    /// <summary>Raised with the file path after a recording is saved.</summary>
    public event Action<string>? RecordingSaved;

    /// <summary>The control waiting for a MIDI knob to be moved, if any.</summary>
    public ParamId? Learning { get; private set; }

    public Controller(SynthEngine engine, PresetStore store, IMidiInput? midi = null, IAuxInput? aux = null)
    {
        (Engine, Store, Midi, Aux) = (engine, store, midi, aux);
        Settings = store.LoadSettings();
        Patch = store.LoadSession() ?? PresetStore.Factory[1].Clone();
        Patch[ParamId.Sleep] = Patch[ParamId.LiveRecord] = Patch[ParamId.Hold] = 0;
        Engine.Load(Patch);
        SyncSamples();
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
        if (id == ParamId.KeyTarget) ReleaseNotes();
        long now = Environment.TickCount64;
        if (id != ParamId.Sleep && (_lastEdit != id || now - _lastEditTime > 1000)) PushUndo();
        (_lastEdit, _lastEditTime) = (id, now);
        Patch[id] = value;
        // A control moved by hand drops out of a running morph.
        if (_morphFrom is not null) { _morphFrom[id] = value; _morphTo![id] = value; }
        Engine.SetParam(id, value);
        _dirty = true;
        if (id == ParamId.Scale && value > 0 && Patch[ParamId.KeyLock] > 0) Quietly(ParamId.KeyLock, 0); // choosing a scale means wanting to hear it
        // LFO II starts out at LFO I's speed, so switching sync off doesn't make it jump. Moving its own speed means wanting it apart.
        if (id == ParamId.LfoSync && value == 1 && Patch[ParamId.LfoRate2] == Params.Get(ParamId.LfoRate2).Default) Quietly(ParamId.LfoRate2, Patch[ParamId.LfoRate]);
        if (id == ParamId.LfoRate2 && Patch[ParamId.LfoSync] != 1) Quietly(ParamId.LfoSync, 1);
        if (id == ParamId.LfoSync && value == 2) OneLfoEach();
        if (id == ParamId.Sleep) SleepChanged(value);
        // Endless music needs the clock running, and stopping the clock ends it.
        if (id == ParamId.Endless)
        {
            if (value > 0) { _playedBefore = Patch[ParamId.Play] > 0; StyleTempo(); }
            else OwnTempo();
            Quietly(ParamId.Play, value > 0 || _playedBefore ? 1 : 0);
            Say(value > 0 ? "Endless music. Your sound and patterns stay as they are" : "Endless music has stopped");
        }
        if (id is ParamId.EndlessMood or ParamId.EndlessGenre) StyleChosen();
        if (id == ParamId.Play && value == 0 && Patch[ParamId.Endless] > 0) { Quietly(ParamId.Endless, 0); OwnTempo(); Say("Endless music has stopped"); }
    }

    /// <summary>A ratio is between the drones, so where both were moved by the same LFO each now gets its own.</summary>
    private void OneLfoEach()
    {
        bool changed = false;
        foreach (var (one, two) in new[] { (ParamId.DestOsc1, ParamId.DestOsc2), (ParamId.DestFilter1, ParamId.DestFilter2) })
        {
            if (Patch[one] != Patch[two]) continue;
            Quietly(one, 0);
            Quietly(two, 1);
            changed = true;
        }
        if (changed) Say("LFO I now moves Drone I, and LFO II moves Drone II");
    }

    /// <summary>Sets the ratio from typed text such as 1.5 or 3:2.</summary>
    public void TypeRatio(string text)
    {
        if (Params.TryRatio(text, out float ratio)) Set(ParamId.LfoRatio, Params.RatioKnob(ratio));
        else Say("Type a number from 1/16 to 16, such as 1.5 or 3/2");
    }

    private Style Style => Genre.Of((int)Patch[ParamId.EndlessGenre], (int)Patch[ParamId.EndlessMood]);
    private bool Plain => Patch[ParamId.EndlessGenre] == 0 && Patch[ParamId.EndlessMood] == 0;
    private float? _ownTempo;

    /// <summary>A mood or genre comes with a speed and a number of notes and drums that suit it, which can then be changed.</summary>
    private void StyleChosen()
    {
        var style = Style;
        Quietly(ParamId.EndlessPace, style.Pace);
        Quietly(ParamId.EndlessBusy, style.Notes);
        Quietly(ParamId.EndlessDrums, style.Drums);
        if (Patch[ParamId.Endless] > 0) { if (Plain) OwnTempo(); else StyleTempo(); }
        var (mood, genre) = (Mood.All[(int)Patch[ParamId.EndlessMood]], Genre.All[(int)Patch[ParamId.EndlessGenre]]);
        string name = mood == Mood.All[0] ? genre.Name : genre == Genre.All[0] ? mood.Name : $"{mood.Name} {genre.Name}";
        Say(Plain ? "Ambient, in any mood: it goes wherever it likes" : Patch[ParamId.Scale] > 1 ? $"{name}, in your key: {KeyName}. For its own scales choose Any note as the key"
            : genre != Genre.All[0] ? $"{name}. {genre.About}" : $"{name}. {mood.About}");
    }

    private void StyleTempo()
    {
        if (Plain) return;
        _ownTempo ??= Patch[ParamId.Tempo];
        Quietly(ParamId.Tempo, Style.Bpm - Params.Bpm(0));
    }

    /// <summary>Goes back to the tempo from before the mood, so your patterns play as they did.</summary>
    private void OwnTempo()
    {
        if (_ownTempo is { } tempo) Quietly(ParamId.Tempo, tempo);
        _ownTempo = null;
    }

    /// <summary>Sets a control as part of the current undo step.</summary>
    private void Quietly(ParamId id, float value)
    {
        Patch[id] = value;
        if (_morphFrom is not null) { _morphFrom[id] = value; _morphTo![id] = value; }
        Engine.SetParam(id, value);
    }

    /// <summary>The scale everything is kept in, or 0 for any note.</summary>
    public int ActiveScale => Scales.Active(Patch.Values);
    /// <summary>The note that is heard for a written or played one.</summary>
    public int InKey(int midi) => Scales.SnapMidi(midi, ActiveScale, (int)Get(ParamId.ScaleRoot));

    /// <summary>Turns "stay in key" on or off. The first time there may be no scale yet, so it starts with minor.</summary>
    public void ToggleKeyLock()
    {
        if (Get(ParamId.Scale) == 0) Set(ParamId.Scale, 3);
        else Cycle(ParamId.KeyLock);
        Say(ActiveScale > 0 ? $"Everything stays in {KeyName}" : "Any note goes");
    }
    /// <summary>The chosen key, such as "A Hijaz".</summary>
    public string KeyName => $"{Scales.Roots[(int)Get(ParamId.ScaleRoot)]} {Scales.All[(int)Get(ParamId.Scale)].Name}";

    /// <summary>Moves a control by knob travel, or by whole options for a selector.</summary>
    public void Nudge(ParamId id, float travel, int options)
    {
        var info = Params.Get(id);
        Set(id, Get(id) + (info.Options is null ? travel : options));
    }

    /// <summary>Next option, wrapping round.</summary>
    public void Cycle(ParamId id) => Set(id, (Get(id) + 1) % Params.Get(id).Steps);
    public void Reset(ParamId id) => Set(id, Params.Get(id).Default);

    // ---- More drones ----------------------------------------------------------------------------------------

    private (int Drone, DroneControl Control) _lastMore = (-2, 0);
    private int _layout;

    /// <summary>All drones, the first two included.</summary>
    public int DroneCount => Patch.More.Count + 2;

    /// <summary>Adds or takes away drones at the end. New ones carry on with the layout chosen last.</summary>
    public void SetDroneCount(int count)
    {
        count = Math.Clamp(count, 2, MoreDrone.MostDrones);
        if (count == DroneCount) return;
        ChangeMore(more =>
        {
            int before = more.Count;
            if (count - 2 < before) { more.RemoveRange(count - 2, before + 2 - count); return; }
            while (more.Count < count - 2) more.Add(Patch.Plain ? DroneLayout.Plain(Patch) : new());
            DroneLayout.Apply(_layout, Patch, before, _random);
        });
    }

    /// <summary>Tunes and spreads every drone after the second in one go.</summary>
    public void ArrangeDrones(int layout)
    {
        _layout = layout;
        if (Patch.More.Count == 0) { SetDroneCount(8); return; }
        ChangeMore(_ => DroneLayout.Apply(layout, Patch, 0, _random));
    }

    public void RemoveDrone(int i) { if (i >= 0 && i < Patch.More.Count) ChangeMore(more => more.RemoveAt(i)); }

    /// <summary>Puts a copy after a drone.</summary>
    public void CopyDrone(int i)
    {
        if (i < 0 || i >= Patch.More.Count) return;
        if (Patch.More.Count >= MoreDrone.Most) { Say($"{MoreDrone.MostDrones} drones is the most"); return; }
        ChangeMore(more => more.Insert(i + 1, more[i].Clone()));
    }

    private void ChangeMore(Action<List<MoreDrone>> change)
    {
        PushUndo();
        FinishMorph();
        change(Patch.More);
        SendMore();
    }
    private void SendMore() { Engine.SetMore(Patch.More); _dirty = true; }

    /// <summary>A drone's control; -1 reads the first of them, standing for all.</summary>
    public float GetMore(int drone, DroneControl c) => Patch.More.Count == 0 ? MoreDrone.Info(c).Default : Patch.More[Math.Clamp(drone, 0, Patch.More.Count - 1)][c];

    /// <summary>Sets a control of one drone, or with -1 of all of them. A run of changes to one control is a single undo step.</summary>
    public void SetMore(int drone, DroneControl c, float value) => EditMore(drone, c, _ => value);

    /// <summary>Turns a knob of one drone, or with -1 of all of them, which keep their differences.</summary>
    public void TurnMore(int drone, DroneControl c, float travel) => EditMore(drone, c, v => v + travel);

    private void EditMore(int drone, DroneControl c, Func<float, float> change)
    {
        var which = drone < 0 ? Patch.More : Patch.More.Skip(drone).Take(1).ToList();
        if (which.All(d => MoreDrone.Info(c).Clamp(change(d[c])) == d[c] && !(c == DroneControl.LfoWave && d[DroneControl.LfoShape] > 0))) return;
        long now = Environment.TickCount64;
        if (_lastMore != (drone, c) || now - _lastEditTime > 1000) { PushUndo(); FinishMorph(); }
        (_lastMore, _lastEditTime) = ((drone, c), now);
        foreach (var d in which)
        {
            float before = d[c];
            d[c] = change(before);
            // A free LFO starts out at the speed it had, until it has been given one.
            if (c == DroneControl.LfoTiming && before == 0 && d[c] > 0 && d[DroneControl.LfoRate] == MoreDrone.Info(DroneControl.LfoRate).Default)
                d[DroneControl.LfoRate] = Params.ExpInverse(Params.RateHz(Patch[ParamId.LfoRate]) * MoreDrone.Ratio(d[DroneControl.LfoRatio]), Params.RateMin, Params.RateMax);
            // Choosing one of the LFO's own waves puts a drawn one aside.
            if (c == DroneControl.LfoWave) d[DroneControl.LfoShape] = 0;
        }
        SendMore();
    }

    /// <summary>Sets a pitch or ratio from typed text: a frequency, or a ratio such as 1.5 or 3/2.</summary>
    public void TypeMore(int drone, DroneControl c, string text)
    {
        if (c is DroneControl.Pitch or DroneControl.LfoRate)
        {
            var (min, max) = c == DroneControl.Pitch ? (Params.PitchMin, Params.PitchMax) : (Params.RateMin, Params.RateMax);
            string number = text.ToLowerInvariant().Replace("hz", "").Replace(',', '.').Trim();
            if (float.TryParse(number, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out float hz) && hz >= min && hz <= max)
                SetMore(drone, c, Params.ExpInverse(hz, min, max));
            else Say($"Type a number from {min} to {max} Hz");
        }
        else if (Params.TryRatio(text, out float ratio, MoreDrone.RatioMin, MoreDrone.RatioMax)) SetMore(drone, c, MoreDrone.RatioKnob(ratio));
        else Say("Type a number from 1/64 to 64, such as 1.5 or 3/2");
    }

    /// <summary>Moves every drone to the nearest pitch at which they all share a standing wave.</summary>
    public void TuneToStandingWave()
    {
        float first = Params.PitchHz(Patch[ParamId.Pitch1]);
        bool link = Patch[ParamId.PitchLink] > 0;
        float range = MathF.Log2(Params.PitchMax / Params.PitchMin);
        float second = link ? MathF.Pow(2f, (Patch[ParamId.Pitch2] - 0.5f) * range) : Params.PitchHz(Patch[ParamId.Pitch2]) / first;
        var tuned = StandingWave.Nearest([second, .. Patch.More.Select(d => d[DroneControl.Tuning] > 0 ? MoreDrone.Ratio(d[DroneControl.Ratio]) : Params.PitchHz(d[DroneControl.Pitch]) / first)]);
        PushUndo();
        FinishMorph();
        float two = tuned[0];
        if (!link) while (first * two > Params.PitchMax) two /= 2f;
        if (!link) while (first * two < Params.PitchMin) two *= 2f;
        Quietly(ParamId.Pitch2, link ? 0.5f + MathF.Log2(two) / range : Params.ExpInverse(first * two, Params.PitchMin, Params.PitchMax));
        for (int i = 0; i < Patch.More.Count; i++)
        {
            Patch.More[i][DroneControl.Tuning] = 1;
            Patch.More[i][DroneControl.Ratio] = MoreDrone.RatioKnob(tuned[i + 1]);
        }
        SendMore();
        bool moving = false;
        for (int d = 0; d < 2; d++)
            moving |= Patch[ParamId.OscDest1 + d * (ParamId.XWave2 - ParamId.XWave1)] == 0 && MathF.Abs(Patch[ParamId.OscDepth1 + d * (ParamId.XWave2 - ParamId.XWave1)] - 0.5f) > 0.02f;
        Say(moving ? "Tuned, but an LFO is moving a drone's pitch, so the wave can't hold still. Undo goes back" : "Every drone is tuned to share one standing wave. Undo goes back");
    }

    // ---- Waves ----------------------------------------------------------------------------------------------

    private readonly float?[] _ownWave = new float?[Waves.FirstLfo]; // where the shape knobs were before another wave was chosen
    private int _drawing = -1;
    private long _drewAt;

    private static ParamId ShapeKnob(int part) => part < Waves.FirstLine ? ParamId.XWave1 + part * (ParamId.XWave2 - ParamId.XWave1) : ParamId.LineWave1 + (part - Waves.FirstLine) * Params.LineStride;
    public int WaveOf(int part) => part >= Waves.AllMoreLfos ? (int)GetMore(part - Waves.FirstMoreLfo, DroneControl.LfoShape) : part < Waves.FirstMore ? (int)Patch[ParamId.WaveShape1 + part] : (int)GetMore(part - Waves.FirstMore, DroneControl.Wave);

    /// <summary>One cycle of a wave option as heard from a part.</summary>
    public float[] WavePoints(int part, int option)
    {
        if (option >= Waves.FirstMine) return Patch.Waves[option - Waves.FirstMine] ?? Waves.Sine;
        if (option > 0) return Waves.Shape(option);
        if (part >= Waves.AllMoreLfos) { int own1 = (int)GetMore(part - Waves.FirstMoreLfo, DroneControl.LfoWave); return Waves.Sample(p => LfoWaves.Eval(1, own1, p)); }
        if (part >= Waves.FirstMore) return Waves.Own(_ownMore is { } own && own.Part == part && WaveOf(part) > 0 ? own.Shape : GetMore(part - Waves.FirstMore, DroneControl.Shape));
        if (part < Waves.FirstLfo) return Waves.Own(Patch[ShapeKnob(part)]);
        int tap = part - Waves.FirstLfo + 1, wave = (int)Patch[ParamId.LfoWave1 + tap - 1];
        return Waves.Sample(p => LfoWaves.Eval(tap, wave, p));
    }

    /// <summary>Gives a drone, line or LFO any wave: 0 is its own.</summary>
    public void ChooseWave(int part, int option)
    {
        if (option == WaveOf(part) && (part != Waves.AllMoreLfos || Patch.More.All(d => d[DroneControl.LfoShape] == option))) return;
        PushUndo();
        PutWave(part, option);
    }

    private (int Part, float Shape)? _ownMore;
    private void PutWave(int part, int option)
    {
        if (part >= Waves.AllMoreLfos)
        {
            foreach (var one in part == Waves.AllMoreLfos ? Patch.More : [Patch.More[part - Waves.FirstMoreLfo]]) one[DroneControl.LfoShape] = option;
            SendMore();
            return;
        }
        if (part >= Waves.FirstMore)
        {
            var d = Patch.More[part - Waves.FirstMore];
            if (d[DroneControl.Wave] == 0) { _ownMore = (part, d[DroneControl.Shape]); d[DroneControl.Shape] = 1f; }
            else if (option == 0) d[DroneControl.Shape] = _ownMore is { } own && own.Part == part ? own.Shape : MoreDrone.Info(DroneControl.Shape).Default;
            d[DroneControl.Wave] = option;
            SendMore();
            return;
        }
        if (part < Waves.FirstLfo)
        {
            // With another wave the knob goes from a sine to the whole shape, so it starts at the whole.
            if (WaveOf(part) == 0) { _ownWave[part] = Patch[ShapeKnob(part)]; Quietly(ShapeKnob(part), 1f); }
            else if (option == 0 && _ownWave[part] is { } own) Quietly(ShapeKnob(part), own);
        }
        Quietly(ParamId.WaveShape1 + part, option);
        _dirty = true;
    }

    /// <summary>
    /// Changes the drawing a part uses. A part without one gets the first free place, starting from the wave it has now.
    /// False when all places are taken. With <paramref name="start"/> it is a new step to undo.
    /// </summary>
    public bool EditWave(int part, Func<float[], float[]> change, bool start = true)
    {
        int option = WaveOf(part), slot = option - Waves.FirstMine;
        if (slot < 0)
        {
            slot = Enumerable.Range(0, Waves.Mine).Where(i => Patch.Waves[i] is null && Enumerable.Range(0, Waves.Parts.Length).All(p => WaveOf(p) != Waves.FirstMine + i) && Patch.More.All(d => d[DroneControl.Wave] != Waves.FirstMine + i && d[DroneControl.LfoShape] != Waves.FirstMine + i)).DefaultIfEmpty(-1).First();
            if (slot < 0) { Say("All eight of your waves are in use. Pick one of them to draw over it"); return false; }
        }
        var from = WavePoints(part, option);
        if (start) PushUndo();
        FinishMorph();
        Patch.Waves[slot] = change(from);
        if (option < Waves.FirstMine) { SendDrawing(slot); PutWave(part, Waves.FirstMine + slot); }
        else if (_drawing >= 0 && _drawing != slot) SendDrawing(_drawing);
        _drawing = slot;
        _dirty = true;
        return true;
    }

    /// <summary>Lets the engine have the drawing, a few times a second while it goes on changing.</summary>
    private void PlayDrawing()
    {
        if (_drawing < 0 || Environment.TickCount64 - _drewAt < 80) return;
        SendDrawing(_drawing);
        _drawing = -1;
    }
    private void SendDrawing(int slot) { Engine.SetWave(slot, Patch.Waves[slot]); _drewAt = Environment.TickCount64; }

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
        _lastMore = (-2, 0);
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var p)) { Say("Nothing to undo"); return; }
        _morphFrom = _morphTo = null;
        p[ParamId.Sleep] = Patch[ParamId.Sleep]; // the timer keeps running
        Patch = p;
        _lastEdit = null;
        _dirty = true;
        Engine.Load(Patch);
        SyncSamples();
        Say("Undone");
    }

    /// <summary>Switches to another sound but keeps the listening volume and key routing as they are.</summary>
    public void Load(Patch p) => Load(p, false);

    /// <summary>Starts over with one steady tone and nothing else running. Undo brings the old sound back.</summary>
    /// <param name="wave">One of <see cref="Waves.Names"/>.</param>
    public void StartBlank(int wave)
    {
        ReleaseNotes();
        lock (_noteLock) { _note = 60; UpdatePitch(); }
        Load(Patch.Blank(wave), true);
        Say($"One {Waves.Names[wave].ToLowerInvariant()} tone. Undo goes back");
    }

    private void Load(Patch p, bool alone)
    {
        PushUndo();
        _morphFrom = _morphTo = null;
        var next = KeepListening(p);
        if (alone) next[ParamId.Endless] = next[ParamId.Play] = next[ParamId.LiveRecord] = 0;
        Patch = next;
        Engine.Load(next);
        SyncSamples();
        _dirty = true;
    }

    private Patch KeepListening(Patch p)
    {
        var next = p.Clone();
        foreach (var id in Params.KeptOnLoad) next[id] = Patch[id];
        for (int i = 0; i < Waves.Mine; i++) next.Waves[i] ??= Patch.Waves[i]; // drawings stay at hand for every sound
        if (next[ParamId.Endless] > 0) next[ParamId.Play] = 1; // it goes on over the new sound
        return next;
    }

    /// <summary>How far a morph has got, 0..1, or null when none is running.</summary>
    public float? MorphProgress => _morphFrom is null ? null
        : Math.Clamp((Environment.TickCount64 - _morphStart) / 1000f / Params.MorphSeconds(Patch[ParamId.MorphTime]), 0f, 1f);

    /// <summary>Slowly turns the current sound into another one.</summary>
    public void Morph(Patch target)
    {
        PushUndo();
        _morphFrom = Patch.Clone();
        _morphTo = KeepListening(target);
        _morphStart = Environment.TickCount64;
        Say($"Morphing to {target.Name}");
    }

    private void UpdateMorph()
    {
        if (MorphProgress is not { } t) return;
        Patch = Blend(_morphFrom!, _morphTo!, t);
        if (t >= 1f) _morphFrom = _morphTo = null;
        Engine.Load(Patch);
        SyncSamples();
        _dirty = true;
    }

    /// <summary>
    /// The sound part way between two patches. Knobs slide; switches and patterns change half way; the first patch's cables fade
    /// out over the first half and the second's fade in over the rest.
    /// </summary>
    public static Patch Blend(Patch a, Patch b, float t)
    {
        if (t >= 1f) return b.Clone();
        var p = (t < 0.5f ? a : b).Clone();
        float s = t * t * (3f - 2f * t), cable = MathF.Abs(1f - 2f * t);
        foreach (var info in Params.All)
            if (info.Options is null || info.Id is >= ParamId.Step1 and <= ParamId.Step8 or ParamId.Tempo)
                p[info.Id] = a[info.Id] + (b[info.Id] - a[info.Id]) * s;
        p.More.Clear();
        p.More.AddRange(MoreDrone.Blend(a.More, b.More, s, t >= 0.5f));
        for (int i = 0; i < p.Cables.Count; i++) p.Cables[i] = p.Cables[i] with { Level = p.Cables[i].Level * cable };
        return p;
    }

    private void SleepChanged(float option)
    {
        float seconds = Params.SleepSeconds(option);
        Engine.SetSleep(seconds);
        _sleeping = seconds > 0;
        Say(_sleeping ? $"Fading out and muting in {seconds / 60:0} minutes" : "Sleep timer off");
    }

    public void ToggleMute() => Engine.Muted = !Engine.Muted;

    public void Randomize()
    {
        Load(Randomizer.Create(_random, Patch));
        Say("New random sound. Undo goes back");
    }

    // ---- Patch cables ---------------------------------------------------------------------------------------

    public void Connect(Jack a, Jack b)
    {
        if (a == b) return;
        if (Jacks.IsOutput(a) == Jacks.IsOutput(b)) { Say("A cable needs one output and one input"); return; }
        PushUndo();
        FinishMorph();
        Patch.Connect(a, b);
        CablesChanged();
        Say("Connected. Select the input to set the cable's level");
    }

    public void Disconnect(Jack j)
    {
        if (!Patch.Cables.Any(c => c.From == j || c.To == j)) return;
        PushUndo();
        FinishMorph();
        Patch.Disconnect(j);
        CablesChanged();
        Say("Unplugged");
    }

    public void NudgeCable(Jack input, float amount)
    {
        int i = Patch.Cables.FindIndex(c => c.To == input);
        if (i < 0) return;
        FinishMorph();
        var c = Patch.Cables[i];
        Patch.Cables[i] = c with { Level = MathF.Round(Math.Clamp(c.Level + amount, -1f, 1f), 3) };
        CablesChanged();
    }

    /// <summary>Stops a morph where it is, so cable edits aren't overwritten.</summary>
    private void FinishMorph() => _morphFrom = _morphTo = null;

    private void CablesChanged() { Engine.SetCables(Patch.Cables); _dirty = true; }

    // ---- Groove ---------------------------------------------------------------------------------------------

    /// <summary>The pattern on screen.</summary>
    public Pattern EditPattern => Patch.Groove[(int)Patch[ParamId.Pattern]];
    private static string PatternName(float i) => ((char)('A' + (int)i)).ToString();
    private Pattern? _copied;
    private readonly byte[] _lastNote = [.. Groove.HomeNotes];

    public void SetSong(int slot, SongSlot value)
    {
        if (Patch.Groove.Song[slot] == value) return;
        Edit(_ => Patch.Groove.Song[slot] = value);
        if (Get(ParamId.Chain) != 4) Say("Set LOOP to SONG to hear the song");
    }

    private long _lastRecorded;
    private (int Pattern, int Line, int Tick) _recordedAt;
    /// <summary>Writes notes played with REC on into their pattern.</summary>
    private void TakeRecordedNotes()
    {
        while (Engine.Groove.Recorded.TryDequeue(out var n))
        {
            long now = Environment.TickCount64;
            if (n.Row >= 0)
            {
                Edit(_ => Patch.Groove[n.Pattern].Hits[n.Row, n.Tick] = n.Hard ? Hit.Accent : Hit.On, now - _lastRecorded > 3000);
                _lastRecorded = now;
                continue;
            }
            byte note = (byte)Math.Clamp(n.Note, NoteStep.Lowest, NoteStep.Highest);
            var ticks = Patch.Groove[n.Pattern].Ticks;
            var at = (n.Pattern, n.Line, n.Tick);
            if (n.Length == 0)
            {
                // Keys pressed together on the chord line are one chord.
                bool together = n.Line == 2 && at == _recordedAt && now - _lastRecorded < 400;
                Edit(_ => ticks[n.Line, n.Tick] = together ? ticks[n.Line, n.Tick].With(note) : new(note, n.Hard), now - _lastRecorded > 3000);
                _recordedAt = at;
            }
            else if (ticks[n.Line, n.Tick].Has(note)) Edit(_ => ticks[n.Line, n.Tick] = ticks[n.Line, n.Tick] with { Length = (short)n.Length }, false);
            _lastRecorded = now;
        }
    }

    /// <summary>Renames a mixer group.</summary>
    public void NameGroup(int group, string name)
    {
        if (Mix.CleanName(name) is not { } clean) { Say("Type a name first"); return; }
        if (clean == Patch.GroupNames[group]) return;
        PushUndo();
        FinishMorph();
        Patch.GroupNames[group] = clean;
        _dirty = true;
    }

    // ---- Sampler --------------------------------------------------------------------------------------------

    private readonly string?[] _loaded = new string?[Groove.SampleCount];

    /// <summary>Gives the engine the sounds this patch names, reading only what changed.</summary>
    private void SyncSamples()
    {
        for (int i = 0; i < _loaded.Length; i++)
        {
            string? name = Patch.Samples[i];
            if (name == _loaded[i]) continue;
            _loaded[i] = name;
            Sample? sound = null;
            if (name is not null) Try($"load sample {name}", () => sound = Store.LoadSample(name));
            Engine.Groove.SetSample(i, sound);
        }
    }

    public void SetSample(int slot, string? name)
    {
        PushUndo();
        FinishMorph();
        Patch.Samples[slot] = name;
        _loaded[slot] = null; // read it again even if the name is the same
        if (name is null) Engine.Groove.SetSample(slot, null);
        SyncSamples();
        _dirty = true;
    }

    /// <summary>Turns the bar just heard into a sample and puts it in a slot.</summary>
    public void Grab(int slot)
    {
        string name = $"{DateTime.Now:HHmmss} grab {DateTime.Now:MMdd}";
        if (Engine.Grabber.Take(name) is not { } sound) { Say("Nothing to grab yet: let it play for a moment"); return; }
        if (!Try("save the sample", () => Store.SaveSample(sound))) return;
        SetSample(slot, name);
        Say($"Grabbed {sound.Frames / (float)sound.Rate:0.0} s into sample {slot + 1}. Put a hit on its row to play it");
    }

    /// <summary>Runs an edit on the shown pattern. Pass false to join it to the previous undo step.</summary>
    private void Edit(Action<Pattern> edit, bool newUndo = true)
    {
        if (newUndo) PushUndo();
        FinishMorph();
        edit(EditPattern);
        _dirty = true;
    }

    /// <summary>Sets a drum on a sixteenth. Switching it off also takes away a roll there.</summary>
    public void SetDrum(int drum, int step, Hit hit, bool newUndo = true)
    {
        int tick = step * Groove.TicksPerStep;
        if (hit == Hit.Off ? HitsIn(drum, tick) > 0 : EditPattern.Hits[drum, tick] != hit) Edit(p =>
        {
            for (int t = 1; t < Groove.TicksPerStep && hit == Hit.Off; t++) p.Hits[drum, tick + t] = Hit.Off;
            p.Hits[drum, tick] = hit;
        }, newUndo);
    }
    /// <summary>Sets a drum on a 64th.</summary>
    public void SetHit(int drum, int tick, Hit hit, bool newUndo = true)
    {
        if (EditPattern.Hits[drum, tick] != hit) Edit(p => p.Hits[drum, tick] = hit, newUndo);
    }
    /// <summary>How many times a drum plays in a sixteenth.</summary>
    public int HitsIn(int drum, int tick) => Enumerable.Range(tick - tick % Groove.TicksPerStep, Groove.TicksPerStep).Count(t => EditPattern.Hits[drum, t] != Hit.Off);
    /// <summary>Splits a sixteenth into two hits, then four, then back to one.</summary>
    public void RollDrum(int drum, int tick)
    {
        tick -= tick % Groove.TicksPerStep;
        int now = HitsIn(drum, tick), next = now switch { 0 or 1 => 2, 2 or 3 => 4, _ => 1 };
        var first = EditPattern.Hits[drum, tick] is Hit.Off ? Hit.On : EditPattern.Hits[drum, tick];
        Edit(p => { for (int t = 0; t < Groove.TicksPerStep; t++) p.Hits[drum, tick + t] = t % (Groove.TicksPerStep / next) > 0 ? Hit.Off : t == 0 ? first : first == Hit.Maybe ? Hit.Maybe : Hit.On; });
    }

    /// <summary>Changes the shown pattern in any way. Pass false to join it to the previous undo step.</summary>
    public void Change(Action<Pattern> edit, bool newUndo = true) => Edit(edit, newUndo);

    /// <summary>Makes the shown pattern one, two or four bars long.</summary>
    public void SetBars(int bars)
    {
        if (bars == EditPattern.Bars) return;
        Edit(p => p.SetBars(bars));
        Say($"Pattern {PatternName(Get(ParamId.Pattern))} is now {bars} bar{(bars > 1 ? "s" : "")} long");
    }

    private (int Track, Patch From, string Left)? _meterFrom;
    /// <summary>
    /// Gives a drum row or synth line its own time signature in every pattern, or with 0 the shared bar. Trying several in a row starts from
    /// the music as it was each time, so passing through a short one loses nothing.
    /// </summary>
    public void SetMeter(int track, int meter)
    {
        var groove = Patch.Groove;
        if (groove.MeterOf(track) == meter) return;
        string Music(Groove g) => string.Join('|', Enumerable.Range(0, Groove.PatternCount).Select(i => $"{g[i].Bars} {(track < Groove.RowCount ? g[i].DrumText(track) : g[i].LineText(track - Groove.RowCount))}")) + g.MeterOf(track);
        var from = _meterFrom is { } m && m.Track == track && m.Left == Music(groove) ? m.From : Patch.Clone();
        Edit(_ =>
        {
            groove.SetMeter(track, from.Groove.MeterOf(track), false);
            for (int i = 0; i < Groove.PatternCount; i++)
                for (int t = 0; t < Groove.MaxTicks; t++)
                    if (track < Groove.RowCount) groove[i].Hits[track, t] = from.Groove[i].Hits[track, t];
                    else groove[i].Ticks[track - Groove.RowCount, t] = from.Groove[i].Ticks[track - Groove.RowCount, t];
            groove.SetMeter(track, meter);
        });
        _meterFrom = (track, from, Music(groove));
    }

    /// <summary>A ready-made clip in the chosen key.</summary>
    public Clip LibraryClip(int index, int line) => ClipLibrary.Make(index, line, (int)Get(ParamId.Scale), (int)Get(ParamId.ScaleRoot));

    /// <summary>Puts a clip into the shown pattern. The line is where its notes go.</summary>
    public void Drop(Clip clip, int line, int at, bool fill)
    {
        if (!clip.IsDrums && line < 0) { Say("These are notes: choose Bass, Lead or Chords first"); return; }
        Edit(p => clip.PutInto(p, line, Math.Clamp(at, 0, Groove.MaxTicks - 1), fill));
        PlayIfStopped($"{clip.Name} is");
    }

    public bool SaveClip(string name, Clip clip)
    {
        name = PresetStore.CleanName(name);
        if (name.Length == 0) { Say("Type a name using letters or numbers"); return false; }
        bool existed = Store.ClipExists(name);
        return Try("save the clip", () => { Store.SaveClip(name, clip); Say($"{(existed ? "Replaced" : "Saved")} {name}. Find it under Drop in, Mine"); });
    }

    /// <summary>Gives an instrument a ready-made sound, as one undo step.</summary>
    public void Use(Tone tone)
    {
        PushUndo();
        FinishMorph();
        foreach (var (id, value) in tone.Values) Quietly(id, value);
        _dirty = true;
        Say($"{tone.Name}. Undo goes back");
    }

    /// <summary>Changes the note on a sixteenth.</summary>
    public void SetNote(int line, int step, NoteStep note, bool newUndo = true) => SetTick(line, step * Groove.TicksPerStep, note, newUndo);

    /// <summary>Changes the note on a 64th.</summary>
    public void SetTick(int line, int tick, NoteStep note, bool newUndo = true)
    {
        if (!note.IsRest) _lastNote[line] = note.Note;
        if (EditPattern.Ticks[line, tick] != note) Edit(p => p.Ticks[line, tick] = note, newUndo);
    }

    /// <summary>Removes every note that starts in a sixteenth.</summary>
    public void ClearNotes(int line, int step)
    {
        if (Enumerable.Range(step * Groove.TicksPerStep, Groove.TicksPerStep).Any(t => !EditPattern.Ticks[line, t].IsRest))
            Edit(p => { for (int t = 0; t < Groove.TicksPerStep; t++) p.Ticks[line, step * Groove.TicksPerStep + t] = default; });
    }

    /// <summary>Switches a step on, with the note last used in that line, or off.</summary>
    public void ToggleNote(int line, int step) => ToggleTick(line, step * Groove.TicksPerStep);
    public void ToggleTick(int line, int tick) =>
        SetTick(line, tick, EditPattern.Ticks[line, tick].IsRest ? new(_lastNote[line]) : default);

    /// <summary>The step's note moved by a number of scale notes (semitones with scale lock off). A rest is switched on first.</summary>
    public NoteStep Moved(int line, NoteStep note, int by)
    {
        if (note.IsRest) note = new(_lastNote[line], note.Accent, note.Slide, note.Length);
        return by == 0 ? note.Map(InKey) : note.Map(n => Step(n, by));
    }

    /// <summary>A note moved by scale notes, staying in range.</summary>
    public int Step(int n, int by)
    {
        n = InKey(n);
        for (int left = Math.Abs(by); left > 0; left--)
        {
            int next = n;
            do next += Math.Sign(by); while (InKey(next) != next);
            if (next is < NoteStep.Lowest or > NoteStep.Highest) break;
            n = next;
        }
        return n;
    }

    /// <summary>A new random part for one drum or sample; the others stay.</summary>
    public void NewDrum(int row)
    {
        Edit(p => GrooveMaker.Drum(_random, p, row));
        PlayIfStopped($"New {Groove.DrumNames[row].ToLowerInvariant()} part");
    }
    public void NewBeat() { Edit(p => GrooveMaker.Beat(_random, p)); PlayIfStopped("New beat"); }
    public void NewLines()
    {
        Edit(p => GrooveMaker.Lines(_random, p, (int)Get(ParamId.Scale), (int)Get(ParamId.ScaleRoot), Get(ParamId.KeyLock) > 0));
        PlayIfStopped("New bass, lead and chords");
    }
    /// <summary>A new random part for one synth line, fitted to the others.</summary>
    public void NewLine(int line)
    {
        Edit(p => GrooveMaker.Line(_random, p, line, (int)Get(ParamId.Scale), (int)Get(ParamId.ScaleRoot), Get(ParamId.KeyLock) > 0));
        PlayIfStopped($"New {Groove.LineNames[line].ToLowerInvariant()}");
    }
    /// <summary>New random pitches for the drones to step through.</summary>
    public void NewSteps()
    {
        PushUndo();
        FinishMorph();
        int steps = _random.Next(3, 9), scale = Get(ParamId.Scale) > 1 ? (int)Get(ParamId.Scale) : 3;
        for (int i = 0; i < 8; i++)
        {
            int n = i == 0 ? 0 : Scales.Step(0, scale, _random.Next(-4, 6));
            if (Get(ParamId.KeyLock) > 0 && _random.Next(4) == 0) n += _random.Next(2) * 2 - 1;
            Quietly(ParamId.Step1 + i, Math.Clamp(n, -12, 12) + 12);
        }
        Quietly(ParamId.SeqSteps, steps - 1);
        Quietly(ParamId.SeqOn, 1);
        _dirty = true;
        Say("New steps for the drones. Undo goes back");
    }
    private void PlayIfStopped(string made)
    {
        if (Get(ParamId.Play) < 0.5f) { Patch[ParamId.Play] = 1; Engine.SetParam(ParamId.Play, 1); }
        Say($"{made} in pattern {PatternName(Get(ParamId.Pattern))}. {(Get(ParamId.Endless) > 0 ? "Stop endless music to hear it" : "Undo goes back")}");
    }

    public void CopyPattern()
    {
        _copied = new Pattern();
        _copied.CopyFrom(EditPattern);
        Say($"Copied pattern {PatternName(Get(ParamId.Pattern))}. Choose another and paste");
    }
    public void PastePattern()
    {
        if (_copied is null) { Say("Copy a pattern first"); return; }
        Edit(p => p.CopyFrom(_copied));
        Say($"Pasted into pattern {PatternName(Get(ParamId.Pattern))}");
    }
    public void ClearPattern()
    {
        Edit(p => p.CopyFrom(new Pattern()));
        Say($"Cleared pattern {PatternName(Get(ParamId.Pattern))}. Undo brings it back");
    }

    // ---- Notes ----------------------------------------------------------------------------------------------

    /// <summary>The MIDI note the drones are following (60 leaves the PITCH knobs as set), or the last one played on a synth line.</summary>
    public int Note { get { lock (_noteLock) return KeyLine >= 0 ? _lineNote : _note; } }
    private int _lineNote = -1;
    /// <summary>The synth line played notes go to, or -1 when they move the drones.</summary>
    public int KeyLine => Patch[ParamId.KeyTarget] is >= 3 and < 6 and var t ? (int)t - 3 : -1;
    /// <summary>True when played notes are drums.</summary>
    public bool KeysAreDrums => Patch[ParamId.KeyTarget] >= 6;

    /// <summary>Drones never stop, so notes only move the pitch: the newest held note wins and the last one stays.</summary>
    public void NoteOn(int note, float velocity = SynthLine.Normal)
    {
        if (KeysAreDrums) { Strike(RowFor(note), velocity); return; }
        if (KeyLine is >= 0 and var line)
        {
            lock (_noteLock) _lineNote = note;
            Engine.Groove.Key(line, note, true, velocity);
            return;
        }
        lock (_noteLock) { _held.Remove(note); _held.Add(note); _note = note; UpdatePitch(); }
    }

    public void NoteOff(int note)
    {
        if (KeyLine is >= 0 and var line)
        {
            lock (_noteLock) if (_lineNote == note && Patch[ParamId.Hold] < 0.5f) _lineNote = -1;
            Engine.Groove.Key(line, note, false);
            return;
        }
        lock (_noteLock)
        {
            if (!_held.Remove(note) || _held.Count == 0) return;
            _note = _held[^1];
            UpdatePitch();
        }
    }

    /// <summary>Plays a drum or sample row by hand.</summary>
    public void Strike(int row, float velocity = SynthLine.Normal) => Engine.Groove.Strike(row, velocity);

    /// <summary>The drum a MIDI note plays: the usual places of drum pads, with samples from middle C.</summary>
    public static int RowFor(int note) => note switch
    {
        35 or 36 => Groove.Kick, 37 => Groove.Rim, 38 or 40 => Groove.Snare, 39 => Groove.Clap, 42 or 44 => Groove.Hat, 46 => Groove.OpenHat,
        41 or 43 => Groove.LowTom, 45 or 47 => Groove.Tom, 48 or 50 => Groove.HighTom, 49 or 52 or 55 or 57 => Groove.Crash, 51 or 53 or 59 => Groove.Ride,
        >= 60 and < 60 + Groove.SampleCount => Groove.DrumCount + note - 60,
        54 or 56 or 58 => Groove.Bell,
        _ => Groove.RowOrder[note % Groove.RowCount],
    };

    /// <summary>Back to middle C, where the PITCH knobs are heard as set.</summary>
    public void NeutralNote() { if (KeyLine >= 0) { ReleaseNotes(); return; } lock (_noteLock) { _held.Clear(); _note = 60; UpdatePitch(); } }

    public void ReleaseNotes() { Engine.Groove.AllKeysUp(); lock (_noteLock) { _held.Clear(); _pedalled.Clear(); _lineNote = -1; } }

    private void UpdatePitch() => Engine.KeyVolts = (_note - 60 + _bend * 2f) / 12f;

    // ---- MIDI -----------------------------------------------------------------------------------------------

    private void OnMidi(MidiMessage m)
    {
        LastMidi = Environment.TickCount64;
        if (m.IsNoteOn)
        {
            // Firmness, bent so that ordinary playing is as loud as an ordinary step.
            float velocity = 0.15f + 0.85f * MathF.Pow(m.Data2 / 127f, 1.5f);
            if ((m.Status & 0x0F) == 9) { Strike(RowFor(m.Data1), velocity); return; } // channel 10 is always drums
            lock (_noteLock) _pedalled.Remove(m.Data1);
            NoteOn(m.Data1, velocity);
        }
        else if (m.IsNoteOff)
        {
            if ((m.Status & 0x0F) == 9) return;
            lock (_noteLock) if (_pedal && KeyLine >= 0) { if (!_pedalled.Contains(m.Data1)) _pedalled.Add(m.Data1); return; }
            NoteOff(m.Data1);
        }
        else if (m.IsControlChange && m.Data1 == 64 && Learning is null && !Settings.MidiMap.ContainsKey(64)) Pedal(m.Data2 >= 64);
        else if (m.IsControlChange && m.Data1 is 120 or 123) ReleaseNotes();
        else if (m.IsPitchBend) lock (_noteLock) { _bend = ((m.Data2 << 7 | m.Data1) - 8192) / 8192f; UpdatePitch(); }
        else if (m.IsControlChange) _controls.Enqueue(m);
    }

    private bool _pedal;
    private readonly List<int> _pedalled = []; // let go while the pedal was down
    /// <summary>When MIDI last arrived, in Environment.TickCount64 time; 0 for never.</summary>
    public long LastMidi { get; private set; }

    private void Pedal(bool down)
    {
        int[] lift;
        lock (_noteLock)
        {
            _pedal = down;
            lift = down ? [] : [.. _pedalled];
            if (!down) _pedalled.Clear();
        }
        foreach (int n in lift) NoteOff(n);
    }

    public void Learn(ParamId? id)
    {
        Learning = Learning is null ? id : null;
        if (Learning is { } p) Say($"Move a MIDI knob to control {Params.Get(p).Name}", 30);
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
        if (r.Error is null) RecordingSaved?.Invoke(r.FilePath);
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or InvalidDataException)
        {
            Say($"Couldn't {what}: {e.Message}", 10);
            return false;
        }
    }

    /// <summary>The notes heard for a step of a line, with the ones its chord setting adds.</summary>
    public int[] Sounding(int line, NoteStep note)
    {
        if (note.IsRest) return [];
        if (note.IsChord) return [.. note.All().Select(n => InKey(n))];
        var notes = new int[4];
        return notes[..SynthLine.Chord(note.Note, (int)Get(ParamId.LineChord1 + line * Params.LineStride), ActiveScale, (int)Get(ParamId.ScaleRoot), notes)];
    }

    private (int Line, int Note, long Until) _preview = (-1, 0, 0);
    /// <summary>Plays a drum (line -1), or a short note on a line.</summary>
    public void Preview(int line, int row)
    {
        EndPreview();
        if (line < 0) { Engine.Groove.Audition(row); return; }
        Engine.Groove.Key(line, row, true);
        _preview = (line, row, Environment.TickCount64 + 250);
    }
    private void EndPreview()
    {
        if (_preview.Line >= 0) Engine.Groove.Key(_preview.Line, _preview.Note, false);
        _preview.Line = -1;
    }

    /// <summary>Called every frame.</summary>
    public void Update()
    {
        if (_preview.Line >= 0 && Environment.TickCount64 >= _preview.Until) EndPreview();
        while (_controls.TryDequeue(out var m)) HandleControl(m);
        UpdateMorph();
        PlayDrawing();
        TakeRecordedNotes();
        if (Engine.Groove.Finished && Patch[ParamId.Play] >= 0.5f)
        {
            Patch[ParamId.Play] = 0;
            Engine.SetParam(ParamId.Play, 0);
            Say("The song has ended");
        }
        if (_sleeping && Engine.SleepRemaining == TimeSpan.Zero)
        {
            _sleeping = false;
            Patch[ParamId.Sleep] = 0;
            Engine.SetParam(ParamId.Sleep, 0);
            Say("Sleep timer finished. Press MUTE to hear the drones again", 3600);
        }
        if (Engine.Recorder is { Error: not null } r) StopRecording(r);
        if (_dirty && Environment.TickCount64 - _lastSave > 5000) SaveSession();
    }

    /// <summary>Writes the current sound to disk now.</summary>
    public void SaveSession()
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
