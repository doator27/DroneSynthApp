using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

public sealed partial class PhoneApp
{
    private void Page(SKRect r)
    {
        int tab = _tab[_section];
        switch (_section)
        {
            case 0 when tab < 2: DronePage(r, tab); break;
            case 0 when tab == 2: MainPage(r); break;
            case 0: SpacePage(r); break;
            case 1 when tab == 0: LfoPage(r); break;
            case 1 when tab == 1: StepsPage(r); break;
            case 1 when tab == 2: CablesPage(r); break;
            case 1: EvolvePage(r); break;
            case 2 when tab < 2: DrumPage(r, tab == 1); break;
            case 2: ClockPage(r); break;
            case 3: LinePage(r, tab); break;
            case RollSection: RollPage(r, tab); break;
            case 5 when tab == 0: SongPage(r); break;
            case 5: EndlessPage(r); break;
            case 6 when tab == 0: KeysPage(r); break;
            case 6: ArpPage(r); break;
            case 7 when tab == 0: FadersPage(r); break;
            case 7 when tab == 1: GroupPage(r); break;
            default: MembersPage(r); break;
        }
    }

    /// <summary>A small button at the right end of a card's heading.</summary>
    private void TitleButton(SKRect card, string id, string text, Action tap, int fromRight = 0, SKColor? on = null)
    {
        float right = card.Right - 8 - fromRight * 78;
        _kit.Button(new(right - 74, card.Top + 4, right, card.Top + 28), id, text, tap, on, 12);
    }

    private static string? Named(string? sample) => sample is null ? null : SampleName.Short(sample);
    /// <summary>Lights the Sounds button of an instrument that plays one of the user's samples.</summary>
    private SKColor? Sampled(int track, SKColor c) => _app.Patch.SoundOf(track) is null ? null : c;

    // ---- Drones ---------------------------------------------------------------------------------------------

    private static readonly string[] LfoNames = ["LFO I", "LFO II"];

    private void DronePage(SKRect r, int d)
    {
        var c = d == 0 ? Theme.Drone1 : Theme.Drone2;
        ParamId P(ParamId first) => first + d * (ParamId.XWave2 - ParamId.XWave1);
        var cards = r.Share(_wide, 8, 1, d == 1 && !_wide ? 1.25f : 1);

        var a = _kit.Card(cards[0], cards[0].Width < 310 ? "" : "Oscillator", c);
        bool on = _app.Get(ParamId.DroneOn1 + d) == 0;
        TitleButton(cards[0], "drone-on", on ? "On" : "Off", () => _app.Cycle(ParamId.DroneOn1 + d), 2, on ? Theme.Go : Theme.Danger);
        TitleButton(cards[0], "sounds", "Sounds", () => OpenTones(d == 0 ? "Drone I sounds" : "Drone II sounds", Tones.ForDrone(d), Core.Mix.Drones + d), on: Sampled(Core.Mix.Drones + d, c));
        TitleButton(cards[0], "wave", WaveLabel(d), () => OpenWave(d), 1, _app.WaveOf(d) > 0 ? c : null);
        var choices = a.CutBottom(54);
        a.Bottom -= 6;
        int across = _wide && a.Height > 300 ? 2 : 4; // larger ones where there is room
        _kit.Knobs(a, across, c, (P(ParamId.Pitch1), "Pitch"), (P(ParamId.XWave1), "Shape"), (P(ParamId.OscMix1), "Sub mix"), (P(ParamId.OscDepth1), "LFO amount"));
        _kit.Choice(choices.Cell(0, 3), P(ParamId.SubOct1), "Sub octave", c);
        _kit.Choice(choices.Cell(1, 3), P(ParamId.OscDest1), "LFO moves", c, ["Pitch", "Shape"]);
        _kit.Choice(choices.Cell(2, 3), ParamId.DestOsc1 + d, "Moved by", c, LfoNames);

        var f = _kit.Card(cards[1], "Filter", c);
        choices = f.CutBottom(54);
        f.Bottom -= 6;
        if (d == 1 && !_wide)
        {
            var link = f.CutBottom(40);
            f.Bottom -= 6;
            _kit.Switch(link.Cell(0, 2), ParamId.HardSync, "Hard sync to drone I", c);
            _kit.Switch(link.Cell(1, 2), ParamId.PitchLink, "Follow drone I's pitch", c);
        }
        _kit.Knobs(f, across, c, (P(ParamId.Cutoff1), "Cutoff"), (P(ParamId.Reso1), "Resonance"), (P(ParamId.CutDepth1), "LFO amount"), (P(ParamId.Volume1), "Volume"));
        int n = d == 1 && _wide ? 4 : 2;
        _kit.Choice(choices.Cell(0, n), P(ParamId.Mode1), "Lets through", c, ["Lows", "Highs"]);
        _kit.Choice(choices.Cell(1, n), ParamId.DestFilter1 + d, "Moved by", c, LfoNames);
        if (n == 4)
        {
            choices.Top += 17;
            _kit.Switch(choices.Cell(2, 4), ParamId.HardSync, "Hard sync", c);
            _kit.Switch(choices.Cell(3, 4), ParamId.PitchLink, "Pitch link", c);
        }
    }

    private void MainPage(SKRect r)
    {
        var c = Theme.Drone1;
        var cards = r.Share(_wide, 8, 1, 1);
        var levels = _kit.Card(cards[0], "Levels", c);
        var switches = levels.CutBottom(36);
        levels.Bottom -= 6;
        for (int d = 0; d < 2; d++)
        {
            var id = ParamId.DroneOn1 + d;
            bool on = _app.Get(id) == 0;
            _kit.Button(switches.Cell(d, 2), id.ToString(), $"Drone {(d == 0 ? "I" : "II")} is {(on ? "on" : "off")}", () => _app.Cycle(id), on ? d == 0 ? Theme.Drone1 : Theme.Drone2 : null);
        }
        _kit.Knobs(levels, 3, c, (ParamId.PhonesVolume, "Volume"), (ParamId.MainOut, "Main level"), (ParamId.AuxLevel, "Live input"),
            (ParamId.Volume1, "Drone I"), (ParamId.Volume2, "Drone II"), (ParamId.DrumLevel, "Drums"));
        var b = _kit.Card(cards[1], "Effects and character", c);
        _kit.Choice(b.CutBottom(54), ParamId.Analog, "Sound", c);
        b.Bottom -= 6;
        _kit.Knobs(b, 3, c, (ParamId.DelayMix, "Delay"), (ParamId.ReverbMix, "Reverb"), (ParamId.Glide, "Glide"));
    }

    private void SpacePage(SKRect r)
    {
        var c = Theme.Drone1;
        var cards = r.Share(_wide, 8, 1, 1);
        var a = _kit.Card(cards[0], "Delay", c);
        _kit.Choice(a.CutBottom(54), ParamId.DelayWave, "Time moved by", c, LfoNames);
        a.Bottom -= 6;
        _kit.Knobs(a, 4, c, (ParamId.DelayMix, "Amount"), (ParamId.DelayTime, "Time"), (ParamId.DelayRepeats, "Repeats"), (ParamId.DelayDepth, "LFO amount"));
        var b = _kit.Card(cards[1], "Reverb", c);
        var k = b.CutLeft(b.Width * 0.27f);
        _kit.Knob(k, ParamId.ReverbMix, "Amount", c);
        b.Left += 8;
        _kit.Choice(b.CutBottom(54), ParamId.ReverbStereo, "Output", c);
        b.Bottom -= 6;
        _kit.Choice(b, ParamId.ReverbAlgo, "Room", c, rows: b.Height > 150 ? 4 : 2);
    }

    // ---- Motion ---------------------------------------------------------------------------------------------

    private void LfoPage(SKRect r)
    {
        var c = Theme.Motion;
        var parts = r.Share(_wide, 8, _wide ? 1 : 0.75f, 1, 1);
        var speed = _kit.Card(parts[0], "Speed", c);
        int tie = (int)_app.Get(ParamId.LfoSync);
        // Shown in the order same, ratio, free.
        (int Option, string Name)[] ties = [(0, "Same"), (2, "Ratio"), (1, "Free")];
        var row = _wide ? speed.CutTop(34) : default;
        if (_wide) speed.Top += 6;
        for (int i = 0; i < ties.Length; i++)
        {
            var (option, name) = ties[i];
            void Pick() => _app.Set(ParamId.LfoSync, option);
            SKColor? on = tie == option ? c : null;
            if (_wide) _kit.Button(row.Cell(i, 3, gap: 4), $"LfoSync:{option}", name, Pick, on, 12);
            else TitleButton(parts[0], $"LfoSync:{option}", name, Pick, 2 - i, on);
        }
        if (tie == 0) _kit.Knob(speed, ParamId.LfoRate, "Both LFOs", c);
        else if (tie == 1) _kit.Knobs(speed, 2, c, (ParamId.LfoRate, "LFO I"), (ParamId.LfoRate2, "LFO II"));
        else
        {
            var quick = _wide ? speed.CutBottom(80) : speed.CutRight(speed.Width * 0.46f);
            if (_wide) speed.Bottom -= 6; else { speed.Right -= 6; quick = quick.Inset(0, Math.Max(0, (quick.Height - 90) / 2)); }
            float ratio = Params.Ratio(_app.Get(ParamId.LfoRatio)), hz = Math.Min(140f, ratio * Params.RateHz(_app.Get(ParamId.LfoRate)));
            _kit.Knobs(speed, 2, c, (ParamId.LfoRate, "LFO I"), (ParamId.LfoRatio, $"II: {Params.Hz(hz)} Hz"));
            (string Name, float Ratio)[] common = [("1/2", 0.5f), ("3/4", 0.75f), ("1.5", 1.5f), ("2", 2f), ("3", 3f)];
            for (int i = 0; i < 6; i++)
            {
                var cell = quick.Cell(i % 3, 3, i / 3, 2, 4);
                if (i == 5) { _kit.Button(cell, "ratio-type", "Type", () => _host.AskText("LFO II speed: times LFO I (1.5 or 3/2)", $"{ratio:0.###}", _app.TypeRatio, TypedText.Ratio), null, 13); break; }
                var (name, pick) = common[i];
                _kit.Button(cell, $"ratio:{name}", name, () => _app.Set(ParamId.LfoRatio, Params.RatioKnob(pick)), MathF.Abs(ratio - pick) < 0.0005f * pick ? c : null, 13);
            }
        }
        for (int tap = 1; tap <= 2; tap++)
        {
            var id = tap == 1 ? ParamId.LfoWave1 : ParamId.LfoWave2;
            var a = _kit.Card(parts[tap], $"LFO {(tap == 1 ? "I" : "II")}", c);
            int part = Waves.FirstLfo + tap - 1;
            TitleButton(parts[tap], $"wave-lfo{tap}", WaveLabel(part), () => OpenWave(part), on: _app.WaveOf(part) > 0 ? c : null);
            int columns = _wide ? 2 : 4, rows = 8 / columns;
            for (int w = 0; w < 8; w++)
            {
                var cell = a.Cell(w % columns, columns, w / columns, rows);
                bool on = (int)_app.Get(id) == w && _app.WaveOf(part) == 0;
                int pick = w;
                _kit.Box(cell, on ? c : Theme.Raised);
                var picture = cell.Inset(10, 6);
                _kit.Text(Kit.Nice(Params.Get(id).Options![w]), picture.CutBottom(15), 12, on ? Theme.Ink : Theme.Muted);
                picture.Bottom -= 3;
                using var path = new SKPath();
                for (int i = 0; i <= 48; i++)
                {
                    var p = new SKPoint(picture.Left + picture.Width * i / 48, picture.MidY - LfoWaves.Eval(tap, w, Math.Min(i / 48f, 0.999f)) * picture.Height * 0.46f);
                    if (i == 0) path.MoveTo(p); else path.LineTo(p);
                }
                _kit.Canvas.DrawPath(path, _kit.Stroke(on ? Theme.Ink : Theme.Text, 2));
                if (on)
                {
                    float phase = (tap == 1 ? _app.Engine.LfoPhase : _app.Engine.LfoPhase2) % 1f;
                    _kit.Canvas.DrawCircle(picture.Left + picture.Width * phase, picture.MidY - LfoWaves.Eval(tap, w, phase) * picture.Height * 0.46f, 4, _kit.Fill(Theme.Ink));
                }
                _kit.Zone(new($"{id}:{w}", cell) { Tap = _ => { _app.ChooseWave(part, 0); _app.Set(id, pick); } });
            }
        }
    }

    private void StepsPage(SKRect r)
    {
        var c = Theme.Motion;
        var parts = r.Share(_wide, 8, 1.3f, 1);
        var a = _kit.Card(parts[0], "The drones step through these pitches", c);
        int steps = (int)_app.Get(ParamId.SeqSteps) + 1, now = _app.Engine.CurrentStep;
        for (int i = 0; i < 8; i++)
        {
            var id = ParamId.Step1 + i;
            var cell = a.Cell(i, 8, gap: 5);
            float v = _app.Get(id);
            bool used = i < steps;
            _kit.Text(Params.Get(id).Format(v), cell.CutBottom(20), 13, used ? Theme.Text : Theme.Muted, true);
            _kit.Box(cell, i == now ? Theme.Line : Theme.Raised);
            float y = cell.Bottom - 10 - (cell.Height - 20) * v / 24, mid = cell.MidY;
            _kit.Canvas.DrawLine(cell.Left + 4, mid, cell.Right - 4, mid, _kit.Stroke(Theme.Line, 1));
            _kit.Box(new(cell.Left + 4, Math.Min(y, mid) - 3, cell.Right - 4, Math.Max(y, mid) + 3), used ? c.WithAlpha(110) : Theme.Line, 4);
            _kit.Box(new(cell.Left + 4, y - 5, cell.Right - 4, y + 5), used ? c : Theme.Muted, 5);
            void Put(Finger f) => _app.Set(id, MathF.Round((cell.Bottom - 10 - f.At.Y) / (cell.Height - 20) * 24));
            _kit.Zone(new(id.ToString(), cell) { Slop = 4, Move = Put, Tap = Put, DoubleTap = () => _app.Reset(id) });
        }
        var b = _kit.Card(parts[1], "Steps", c);
        var tools = b.CutTop(42);
        _kit.Switch(tools.Cell(0, 2), ParamId.SeqOn, _app.Get(ParamId.SeqOn) > 0 ? "Stepping: on" : "Stepping: off", c);
        _kit.Button(tools.Cell(1, 2), "random-steps", "Random steps", _app.NewSteps);
        b.Top += 6;
        _kit.Choice(b.CutBottom(54), ParamId.DroneSync, "Follow the groove", c);
        b.Bottom -= 6;
        _kit.Knob(b.CutLeft(b.Width / 2), ParamId.SeqRate, "Step time", c);
        b.Left += 8;
        _kit.Stepper(new(b.Left, b.MidY - 30, b.Right, b.MidY + 30), ParamId.SeqSteps, "How many", c);
    }

    private static (Jack Jack, string Name, SKColor Color)[] Sources =>
    [
        (Jack.Wave1Out, "LFO I", Theme.Motion), (Jack.Wave2Out, "LFO II", Theme.Motion), (Jack.RandomOut, "Random", Theme.Motion), (Jack.DriftOut, "Slow drift", Theme.Motion),
        (Jack.Drone1Out, "Drone I", Theme.Drone1), (Jack.Drone2Out, "Drone II", Theme.Drone2), (Jack.ClockOut, "Clock", Theme.Beat), (Jack.KickOut, "Kick", Theme.Beat),
        (Jack.BassOut, "Bass notes", Theme.Lines[0]), (Jack.MainOut, "Main out", Theme.Muted), (Jack.PhonesOut, "Headphones", Theme.Muted),
    ];
    private static readonly (Jack Jack, string Name)[] Targets =
    [
        (Jack.Pitch1In, "I  Pitch"), (Jack.Pwm1In, "I  Shape"), (Jack.Cutoff1In, "I  Cutoff"), (Jack.Pitch2In, "II  Pitch"), (Jack.Pwm2In, "II  Shape"),
        (Jack.Cutoff2In, "II  Cutoff"), (Jack.LfoRateIn, "LFO speed"), (Jack.LfoResetIn, "LFO restart"), (Jack.AuxIn, "Audio in"),
    ];
    private Jack? _cableFrom, _cableTo;

    private void CablesPage(SKRect r)
    {
        var side = _wide ? r.CutRight(r.Width * 0.36f) : r.CutBottom(150);
        if (_wide) r.Right -= 8; else r.Bottom -= 8;
        var a = _kit.Card(r, "Drag from the left to the right to connect", Theme.Motion);
        var from = a.CutLeft(Math.Min(130, a.Width * 0.36f));
        var to = a.CutRight(Math.Min(130, a.Width * 0.36f));
        SKRect Out(int i) => from.Cell(0, 1, i, Sources.Length, 4);
        SKRect In(int i) => to.Cell(0, 1, i, Targets.Length, 4);
        void Wire(SKPoint p, SKPoint q, SKColor c, float width)
        {
            using var path = new SKPath();
            float bend = Math.Max(30, (q.X - p.X) * 0.5f);
            path.MoveTo(p);
            path.CubicTo(p.X + bend, p.Y, q.X - bend, q.Y, q.X, q.Y);
            _kit.Canvas.DrawPath(path, _kit.Stroke(c, width));
        }
        foreach (var cable in _app.Patch.Cables)
        {
            int s = Array.FindIndex(Sources, x => x.Jack == cable.From), t = Array.FindIndex(Targets, x => x.Jack == cable.To);
            var c = Sources[s].Color;
            Wire(new(Out(s).Right, Out(s).MidY), new(In(t).Left, In(t).MidY), cable.To == _cableTo ? c : c.WithAlpha((byte)(70 + 110 * MathF.Abs(cable.Level))), cable.To == _cableTo ? 5 : 3);
        }
        for (int i = 0; i < Sources.Length; i++)
        {
            var (jack, name, c) = Sources[i];
            var cell = Out(i);
            bool on = _cableFrom == jack;
            _kit.Box(cell, on ? c : Theme.Raised, 8);
            _kit.Canvas.DrawCircle(cell.Right - 9, cell.MidY, 4, _kit.Fill(on ? Theme.Ink : c));
            var words = cell.Inset(8, 0);
            words.Right -= 10;
            _kit.Text(name, words, 13, on ? Theme.Ink : Theme.Text, align: -1);
            if (Touch.HeldBy($"out:{jack}") is { Dragging: true } finger)
            {
                Wire(new(cell.Right, cell.MidY), finger.At, c, 4);
            }
            _kit.Zone(new($"out:{jack}", cell)
            {
                Tap = _ => _cableFrom = on ? null : jack,
                Move = _ => _cableFrom = jack,
                Up = f =>
                {
                    if (!f.Dragging) return;
                    // Near enough counts: any height, as long as the finger reached the right-hand side
                    if (f.At.X > to.Left - 12)
                        for (int t = 0; t < Targets.Length; t++)
                            if (f.At.Y >= In(t).Top - 2 && f.At.Y <= In(t).Bottom + 2) Plug(jack, Targets[t].Jack);
                    _cableFrom = null;
                },
            });
        }
        for (int i = 0; i < Targets.Length; i++)
        {
            var (jack, name) = Targets[i];
            var cell = In(i);
            var cable = _app.Patch.Cables.Find(x => x.To == jack);
            _kit.Box(cell, _cableTo == jack ? Theme.Line : Theme.Raised, 8);
            _kit.Canvas.DrawCircle(cell.Left + 9, cell.MidY, 4, _kit.Fill(cable is null ? Theme.Line : Sources.First(s => s.Jack == cable.From).Color));
            var words = cell.Inset(8, 0);
            words.Left += 10;
            _kit.Text(name, words, 13, Theme.Text, align: -1);
            _kit.Zone(new($"in:{jack}", cell) { Tap = _ => { if (_cableFrom is { } f) { Plug(f, jack); _cableFrom = null; } else _cableTo = jack; } });
        }

        var b = _kit.Card(side, _cableTo is { } sel ? $"Cable to {Targets.First(t => t.Jack == sel).Name}" : "Cable", Theme.Motion);
        if (_app.Patch.Cables.Find(x => x.To == _cableTo) is not { } picked)
        {
            _kit.Paragraph(_cableTo is null ? Word("Tap a control on the right to set its cable's strength or unplug it.") : "Nothing is plugged in here yet. Drag a source to it.", b, 14, Theme.Muted);
            return;
        }
        _kit.Text($"{Sources.First(s => s.Jack == picked.From).Name}  →  {Targets.First(t => t.Jack == picked.To).Name}", b.CutTop(22), 15, Theme.Text, true, -1);
        b.Top += 4;
        var bar = b.CutTop(Math.Min(40, b.Height * 0.45f));
        Slider(bar, "cable", (picked.Level + 1) / 2, 0.5f, $"Strength {picked.Level * 100:+0;-0;0}%", Theme.Motion, v => _app.NudgeCable(picked.To, MathF.Round((v * 2 - 1) * 20) / 20 - picked.Level));
        b.Top += 6;
        _kit.Button(b.CutTop(Math.Min(38, b.Height)), "unplug", "Unplug", () => _app.Disconnect(picked.To), Theme.Danger);
    }

    private void Plug(Jack from, Jack to) { _app.Connect(from, to); _cableTo = to; _app.Say("Connected"); }

    private void Slider(SKRect r, string id, float v, float zero, string text, SKColor c, Action<float> set)
    {
        _kit.Box(r, Theme.Raised);
        float x = r.Left + r.Width * v, o = r.Left + r.Width * zero;
        _kit.Box(new(Math.Min(x, o), r.Top, Math.Max(x, o), r.Bottom), c.WithAlpha(120), 6);
        _kit.Box(new(Math.Clamp(x - 3, r.Left, r.Right - 6), r.Top, Math.Clamp(x + 3, r.Left + 6, r.Right), r.Bottom), c, 3);
        _kit.Text(text, r, 14, Theme.Text, true);
        void Put(Finger f) => set(Math.Clamp((f.At.X - r.Left) / r.Width, 0, 1));
        _kit.Zone(new(id, r) { Slop = 3, Move = Put, Tap = Put });
    }

    private void EvolvePage(SKRect r)
    {
        var c = Theme.Motion;
        var parts = r.Share(_wide, 8, 1, 1);
        var a = _kit.Card(parts[0], "Evolve moves the controls for you", c);
        _kit.Knobs(a, 2, c, (ParamId.Evolve, "How far"), (ParamId.EvolveSpeed, "How slowly"));
        var b = _kit.Card(parts[1], "Tuning and timers", c);
        _kit.Choice(b.CutBottom(54), ParamId.Sleep, "Sleep timer, minutes", c);
        b.Bottom -= 6;
        var scale = b.CutBottom(58);
        KeyBar(scale, c);
        b.Bottom -= 6;
        _kit.Knobs(b, 2, c, (ParamId.MorphTime, "Morph time"), (ParamId.Glide, "Glide"));
    }

    // ---- Beat -----------------------------------------------------------------------------------------------

    private int _drum, _sample, _drumBar, _beatAt, _beatLast; // the last two, in 64ths: where in the bar a finer grid starts, and the place last touched
    private (int Step, Hit Hit) _paint;

    /// <summary>Choosing, filling and copying patterns.</summary>
    private void PatternBar(SKRect r, SKColor c, Action make, string id = "make", string word = "Random")
    {
        bool longer = word.Length > 6, room = !longer || r.Width > 300; // on a small phone on its side it is with the styles instead
        var tools = r.CutRight(r.Width * (!room ? 0.54f : longer ? 0.66f : 0.6f));
        r.Right -= 6;
        for (int i = 0; i < 4; i++)
        {
            var cell = r.Cell(i, 4, gap: 4);
            int pick = i;
            bool here = (int)_app.Get(ParamId.Pattern) == i, playing = _app.Engine.Groove.Step >= 0 && _app.Engine.Groove.PlayingPattern == i;
            _kit.Button(cell, $"pattern:{i}", ((char)('A' + i)).ToString(), () => _app.Set(ParamId.Pattern, pick), here ? c : null, 15);
            if (playing) _kit.Canvas.DrawCircle(cell.Right - 7, cell.Top + 7, 3, _kit.Fill(here ? Theme.Ink : Theme.Go));
        }
        if (room)
        {
            _kit.Button(tools.CutLeft(tools.Width * (longer ? 0.37f : 0.31f)), id, word, make);
            tools.Left += 4;
        }
        _kit.Button(tools.Cell(0, 3, gap: 4), "copy", "Copy", _app.CopyPattern);
        _kit.Button(tools.Cell(1, 3, gap: 4), "paste", "Paste", _app.PastePattern);
        _kit.Button(tools.Cell(2, 3, gap: 4), "clear", "Clear", _app.ClearPattern);
    }

    private void DrumPage(SKRect r, bool samples)
    {
        var c = Theme.Beat;
        int first = samples ? Groove.DrumCount : 0, count = samples ? Groove.SampleCount : Groove.DrumCount, row = samples ? first + _sample : _drum;
        var p = _app.EditPattern;
        // Bars and steps are each drum's own when it has its own time signature.
        int StepsOf(int d) => p.MeterOf(d).Bar / Groove.TicksPerStep;
        int BarsOf(int d) => p.EndOf(d) / p.MeterOf(d).Bar;
        int UsedOf(int d) => p.IsOwn(d) ? StepsOf(d) : (int)_app.Get(ParamId.GrooveLength) + 1;
        int FromOf(int d) => Math.Min(_drumBar, BarsOf(d) - 1) * StepsOf(d);
        bool showing = _app.Engine.Groove.PlayingPattern == (int)_app.Get(ParamId.Pattern) && _app.Engine.Groove.Step >= 0;
        int NowOf(int d) => showing ? _app.Engine.Groove.TickOf(d) / Groove.TicksPerStep - FromOf(d) : -1; // outside the bar when another one plays
        _drumBar = Math.Min(_drumBar, BarsOf(row) - 1);
        int from = FromOf(row), steps = StepsOf(row), length = UsedOf(row), now = NowOf(row), beat = p.MeterOf(row).Beat / Groove.TicksPerStep;
        Hit At(int d, int s) => p.Drums[d, FromOf(d) + s];
        int Rolls(int d, int s) => _app.HitsIn(d, (FromOf(d) + s) * Groove.TicksPerStep);

        SKRect list, edit;
        void Head(ref SKRect r)
        {
            PatternBar(r.CutTop(38), c, _app.NewBeat);
            r.Top += 5;
            var row = r.CutTop(32);
            r.Top += 5;
            if (!samples)
            {
                _kit.Button(row.CutRight(54), "kits", "Kits", () => OpenKits(), c);
                row.Right -= 5;
                _kit.Button(row.CutRight(row.Width > 300 ? 104 : 66), "style", _app.StyleOf(-1) == 0 ? "Style" : StyleName(-1), () => OpenStyles(-1), _app.StyleOf(-1) > 0 ? c : null, 12);
                row.Right -= 5;
            }
            int bars = BarsOf(samples ? first + _sample : _drum);
            BarsChoice(row.CutLeft(bars > 1 ? row.Width * 0.45f : row.Width), c);
            if (bars == 1) return;
            row.Left += 5;
            if (bars > 4 || row.Width / bars < 30)
            {
                int playing = showing ? (now + from) / steps : -1;
                Places(row, "bar", $"{_drumBar + 1}/{bars}", _drumBar, bars, playing == _drumBar ? c : null, to => _drumBar = to);
                return;
            }
            for (int i = 0; i < bars; i++)
            {
                int bar = i;
                var cell = row.Cell(i, bars, gap: 3);
                _kit.Button(cell, $"bar:{i}", $"{i + 1}", () => _drumBar = bar, i == _drumBar ? c : null);
                if (now + from >= i * steps && now + from < (i + 1) * steps && showing) _kit.Outline(cell, Theme.Text, 9);
            }
        }
        if (_wide) { list = r.CutLeft(r.Width * 0.44f); r.Left += 8; Head(ref r); edit = r; }
        else { Head(ref r); var s = r.Share(false, 8, samples ? r.Height < 420 ? 0.45f : 0.6f : r.Height < 420 ? 0.72f : 0.95f, 1); (list, edit) = (s[0], s[1]); }

        var tools = samples && _wide ? list.CutBottom(40) : default; // beside the squares, which need the height
        if (samples && _wide) list.Bottom -= 6;

        // Every row at a glance: tap one to edit it below.
        var a = _kit.Card(list);
        for (int i = 0; i < count; i++)
        {
            int d = samples ? first + i : Groove.RowOrder[i], pick = samples ? i : d, columns = samples || _wide ? 1 : 2, rows = (count + columns - 1) / columns;
            var cell = a.Cell(i / rows, columns, i % rows, rows, columns > 1 ? 4 : 3);
            float left = cell.Left;
            bool here = d == row, off = _app.Get(Params.RowOn(d)) > 0;
            if (here) _kit.Box(cell, Theme.Raised, 8);
            var mute = cell.CutRight(columns > 1 ? 28 : 40);
            string name = samples ? Named(_app.Patch.Samples[i]) ?? $"Sample {i + 1}" : Kit.Nice(Groove.DrumNames[d]);
            if (!samples) name = RowNames[d];
            var words = cell.CutLeft(columns > 1 ? 56 : 72).Inset(columns > 1 ? 5 : 8, 0);
            words.Right += 5;
            _kit.Text(name, words, 13, off ? Theme.Muted : here ? c : Theme.Text, here, -1);
            int many = StepsOf(d), played = UsedOf(d), nowHere = NowOf(d);
            for (int s = 0; s < many; s++)
            {
                var dot = cell.Cell(s, many, gap: many > 32 ? 0.4f : columns > 1 ? 1 : 2);
                var hit = At(d, s);
                if (hit == Hit.Off && Rolls(d, s) > 0) hit = Hit.On;
                float h = Math.Min(dot.Height - 6, hit == Hit.Off ? 5 : hit == Hit.On ? 14 : hit == Hit.Accent ? 20 : 9);
                var colour = s >= played ? Theme.Card : hit == Hit.Off ? (s == nowHere ? Theme.Muted : Theme.Line) : s == nowHere ? Theme.Text : off ? Theme.Muted : c;
                _kit.Box(new(dot.Left, dot.MidY - h / 2, dot.Right, dot.MidY + h / 2), colour, 2.5f);
            }
            _kit.Zone(new($"row:{d}", new(left, cell.Top, cell.Right, cell.Bottom)) { Tap = _ => { if (samples) _sample = pick; else _drum = pick; } });
            _kit.Draw(off ? Icon.Mute : Icon.Sound, new(mute.MidX, mute.MidY), 7, off ? Theme.Danger : Theme.Muted);
            _kit.Zone(new($"mute:{d}", mute) { Tap = _ => _app.Cycle(Params.RowOn(d)) });
        }

        var b = _kit.Card(edit, samples ? $"Sample {_sample + 1}: {Named(_app.Patch.Samples[_sample]) ?? "empty"}" : RowNames[row], c);
        TitleButton(edit, "random-one", "Random", () => _app.NewDrum(row));
        if (!samples) TitleButton(edit, "sounds", "Sounds", () => OpenTones($"{RowNames[row]} sounds", Tones.ForDrum(row), row), 1, Sampled(row, c));
        TitleButton(edit, "meter", MeterName(row), () => OpenMeter(row), samples ? 1 : 2, p.IsOwn(row) ? c : null);
        if (samples)
        {
            if (!_wide) { tools = b.CutTop(34); b.Top += 6; }
            _kit.Button(tools.Cell(0, 4), "grab", "Grab", () => _app.Grab(_sample), c);
            _kit.Button(tools.Cell(1, 4), "load", "Load", () => OpenSamples(Groove.DrumCount + _sample));
            _kit.Button(tools.Cell(2, 4), "try", "Try it", () => _app.Engine.Groove.Audition(Groove.DrumCount + _sample));
            _kit.Button(tools.Cell(3, 4), "empty", "Empty", () => _app.SetSample(_sample, null));
        }
        // On a finer grid there are as many squares, each a 32nd or 64th, and the bar is shown a half or a quarter at a time.
        int grid = Grid, room = SquaresOf(steps, grid), wide = room * grid, views = (steps * Groove.TicksPerStep + wide - 1) / wide, start = from * Groove.TicksPerStep;
        int view = Math.Min(_beatAt / wide, views - 1), shown = start + view * wide, squares = Math.Min(room, (start + steps * Groove.TicksPerStep - shown) / grid), tickNow = showing ? _app.Engine.Groove.TickOf(row) : -1;
        var choose = b.CutTop(30);
        b.Top += 6;
        _kit.Button(choose.CutRight(56), "triplet", "Triplet", () => OpenTriplet(row, _beatLast >= shown && _beatLast < shown + wide ? _beatLast : shown), size: 12);
        choose.Right -= 5;
        if (views > 1)
        {
            var halves = choose.CutRight(choose.Width * 0.52f);
            choose.Right -= 5;
            if (views > 4) Places(halves, "beat-part", $"{view + 1}/{views}", view, views, tickNow >= shown && tickNow < shown + wide ? c : null, to => _beatAt = to * wide);
            else for (int i = 0; i < views; i++)
            {
                int at = i * wide;
                var cell = halves.Cell(i, views, gap: 3);
                _kit.Button(cell, $"beat-part:{i}", cell.Width < 40 ? $"{at / Groove.TicksPerStep + 1}" : $"{at / Groove.TicksPerStep + 1}–{Math.Min(steps, (at + wide - 1) / Groove.TicksPerStep + 1)}", () => _beatAt = at, i == view ? c : null, 12);
                if (tickNow >= start + at && tickNow < start + at + wide) _kit.Outline(cell, Theme.Text, 9);
            }
        }
        GridChoice(choose, c);
        var knobs = b.CutBottom(Math.Clamp(b.Height * 0.46f, 70, 120));
        b.Bottom -= 6;
        int TickAt(int s) => shown + s * grid;
        int Many(int s) => _app.HitsIn(row, TickAt(s), grid);
        for (int s = 0; s < squares; s++)
        {
            var cell = StepCell(b, s, room);
            int tick = TickAt(s), hits = Many(s), number = (tick - start) / Groove.TicksPerStep;
            var hit = p.HitAt(row, tick);
            if (hit == Hit.Off && hits > 0) hit = Hit.On;
            bool light = (grid == Groove.TicksPerStep ? number / beat : s / 4) % 2 == 0;
            _kit.Box(cell, hit switch { Hit.On => c.WithAlpha(150), Hit.Accent => c, _ => light ? Theme.Raised : Theme.Mix(Theme.Raised, Theme.Card, 0.45f) }, 9);
            string empty = tick % Groove.TicksPerStep == 0 ? $"{number + 1}" : "·";
            _kit.Text(hit switch { Hit.Accent => "Loud", Hit.Maybe => "Maybe", Hit.On => hits > 1 ? $"×{hits}" : "", _ => empty }, cell, 12, hit == Hit.Accent ? Theme.Ink : hit == Hit.Maybe ? c : number < length ? Theme.Muted : Theme.Line, hit != Hit.Off);
            if (hits > 1) for (int q = 0; q < hits; q++) _kit.Box(new SKRect(cell.Left + 5, cell.Bottom - 8, cell.Right - 5, cell.Bottom - 5).Cell(q, hits, gap: 2), Theme.Text, 1);
            if (hits > 0) for (int t = tick; t < tick + grid; t++) TripletMark(row, t, cell, hit == Hit.Accent ? Theme.Ink : Theme.Text);
            if (tickNow >= tick && tickNow < tick + grid) _kit.Outline(cell, Theme.Text, 9);
        }
        int SquareAt(SKPoint at) => Math.Min(squares - 1, StepAt(b, at, room));
        void Put(int s, Hit hit, bool newUndo = true) => _app.SetDrumOn(row, TickAt(s), grid, hit, newUndo);
        _kit.Zone(new("steps", b)
        {
            Slop = 10,
            Down = f => { int s = SquareAt(f.At); _beatLast = TickAt(s); _paint = (s, Many(s) == 0 ? Hit.On : Hit.Off); f.Memory = f.At; },
            Tap = f => { int s = SquareAt(f.At); var hit = _app.EditPattern.HitAt(row, TickAt(s)); Put(s, hit == Hit.Off && Many(s) > 0 ? Hit.Off : (Hit)(((int)hit + 1) % 4)); },
            Long = () => _app.RollDrum(row, TickAt(_paint.Step), grid),
            Move = f =>
            {
                bool newUndo = _paint.Step >= 0;
                if (newUndo) { Put(_paint.Step, _paint.Hit); _paint.Step = -1; }
                var last = (SKPoint)f.Memory!;
                int n = 1 + (int)(SKPoint.Distance(last, f.At) / 10); // a quick swipe must not skip steps
                for (int i = 1; i <= n; i++) Put(SquareAt(new(last.X + (f.At.X - last.X) * i / n, last.Y + (f.At.Y - last.Y) * i / n)), _paint.Hit, false);
                f.Memory = f.At;
            },
        });
        if (samples) _kit.Knobs(knobs, 3, c, (ParamId.SampleLevel1 + _sample, "Level"), (ParamId.SampleTune1 + _sample, "Tune"), (ParamId.SampleDecay1 + _sample, "Length"));
        else _kit.Knobs(knobs, 3, c, (ParamId.DrumLevel1 + _drum, "Level"), (ParamId.DrumTune1 + _drum, "Tune"), (ParamId.DrumDecay1 + _drum, "Length"));
    }

    /// <summary>How many squares to show at once: as many as the bar has steps, or for a very long one a number that divides it into nearly equal parts.</summary>
    private static int SquaresOf(int steps, int grid)
    {
        int all = steps * Groove.TicksPerStep / grid;
        return steps <= 28 ? steps : Enumerable.Range(16, 13).Reverse().MinBy(n => (n - all % n) % n);
    }
    /// <summary>A bar's steps in two rows, or three for the longest bars, large enough for fingers.</summary>
    private static (int Columns, int Rows) StepGrid(int steps) { int rows = steps > 20 ? 3 : 2; return ((steps + rows - 1) / rows, rows); }
    private static SKRect StepCell(SKRect r, int step, int steps = Groove.Steps)
    {
        var (columns, rows) = StepGrid(steps);
        return r.Cell(step % columns, columns, step / columns, rows, 5);
    }
    private static int StepAt(SKRect r, SKPoint p, int steps)
    {
        var (columns, rows) = StepGrid(steps);
        return Math.Min(steps - 1, Math.Clamp((int)((p.X - r.Left) / r.Width * columns), 0, columns - 1) + columns * Math.Clamp((int)((p.Y - r.Top) / r.Height * rows), 0, rows - 1));
    }

    private void ClockPage(SKRect r)
    {
        var c = Theme.Beat;
        var parts = r.Share(_wide, 8, 1, 1);
        var a = _kit.Card(parts[0], "Time", c);
        _kit.Button(a.CutBottom(40), "meters", "Time signatures", () => OpenMeter(-1), Enumerable.Range(0, Groove.TrackCount).Any(_app.EditPattern.IsOwn) ? c : null, 14);
        a.Bottom -= 6;
        var top = a.CutTop(62);
        a.Top += 6;
        _kit.Stepper(top.Cell(0, 2), ParamId.Tempo, "Tempo", c, " bpm");
        _kit.Stepper(top.Cell(1, 2), ParamId.GrooveLength, "Steps in a bar", c);
        _kit.Knobs(a, 2, c, (ParamId.Swing, "Swing"), (ParamId.Pump, "Kick ducks drones"));
        var b = _kit.Card(parts[1], "Levels and echo", c);
        _kit.Choice(b.CutBottom(54), ParamId.EchoTime, "Echo time of the lines", c);
        b.Bottom -= 6;
        _kit.Knobs(b, 3, c, (ParamId.DrumLevel, "Drum level"), (ParamId.DrumReverb, "Drum room"), (ParamId.EchoRepeats, "Echo repeats"));
    }

    // ---- Lines ----------------------------------------------------------------------------------------------

    /// <summary>The chosen note, counted in 64ths, and the part of the bar on screen when the grid is finer than sixteenths.</summary>
    private int _note, _part;
    private int Grid => Groove.TicksPerStep >> (int)_app.Get(ParamId.NoteGrid);

    private void LinePage(SKRect r, int l)
    {
        var c = Theme.Lines[l];
        ParamId P(ParamId first) => first + l * Params.LineStride;
        SKRect notes, sound;
        if (_wide) { var s = r.Share(true, 8, 1.1f, 1); (notes, sound) = (s[0], s[1]); }
        else { var s = r.Share(false, 8, 1.2f, 1); (notes, sound) = (s[0], s[1]); }

        PatternBar(notes.CutTop(38), c, _app.NewLines, "random-all", "Random all");
        notes.Top += 5;
        var key = notes.CutTop(34);
        _kit.Button(key.CutRight(64), "random-line", "Random", () => _app.NewLine(l));
        key.Right -= 5;
        _kit.Button(key.CutRight(Math.Clamp(key.Width * 0.36f, 64, 104)), "style", StyleName(l), () => OpenStyles(l), c, 12);
        key.Right -= 5;
        KeyBar(key, c, false);
        notes.Top += 5;
        var a = _kit.Card(notes);
        var tools = a.CutBottom(38);
        a.Bottom -= 6;
        if (a.Width < TightLengthBar) { MeterButton(tools.CutRight(38), Groove.LineTrack(l), c); tools.Right -= 5; }
        LengthBar(a.CutTop(32), l, c);
        a.Top += 6;
        NoteCells(a, l, c);
        var chosen = _app.EditPattern.Ticks[l, _note];
        void Change(NoteStep n) { if (!chosen.IsRest) _app.SetTick(l, _note, n); }
        int many = tools.Width < 270 ? 5 : 6; // without room for Remove, tapping the chosen note again or holding it does that
        _kit.Button(tools.Cell(4, many), "triplet", "Triplet", () => OpenTriplet(Groove.LineTrack(l), _note));
        _kit.Button(tools.Cell(0, many), "lower", "Lower", () => Change(_app.Moved(l, chosen, -1)));
        _kit.Button(tools.Cell(1, many), "higher", "Higher", () => Change(_app.Moved(l, chosen, 1)));
        _kit.Button(tools.Cell(2, many), "accent", "Accent", () => Change(chosen with { Accent = !chosen.Accent }), chosen.Accent ? c : null);
        _kit.Button(tools.Cell(3, many), "slide", "Slide", () => Change(chosen with { Slide = !chosen.Slide }), chosen.Slide ? c : null);
        if (many == 6) _kit.Button(tools.Cell(5, many), "remove", "Delete", () => Change(default), size: 12);

        var b = _kit.Card(sound);
        bool on = _app.Get(P(ParamId.LineOn1)) == 0;
        var bottom = b.CutBottom(56);
        b.Bottom -= 4;
        _kit.Stepper(bottom.CutLeft(bottom.Width * (l == 1 ? 0.32f : 0.38f)), P(ParamId.LineChord1), "Notes per step", c);
        bottom.Top += 17;
        bottom.Left += 6;
        var cells = l == 1 ? bottom.Share(true, 5, 1.35f, 1.05f, 0.7f, 1) : [bottom.Cell(0, 3), bottom.Cell(1, 3), bottom.Cell(2, 3)];
        if (l == 1) _kit.Button(cells[3], "poly", _app.Overlaps(l) ? "Poly" : "Mono", () => _app.Cycle(ParamId.LeadPoly), _app.Overlaps(l) ? c : null);
        _kit.Button(cells[1], "wave", WaveLabel(Waves.FirstLine + l), () => OpenWave(Waves.FirstLine + l), _app.WaveOf(Waves.FirstLine + l) > 0 ? c : null);
        _kit.Button(cells[0], "sounds", "Sounds", () => OpenTones($"{Current.Tabs[l]} sounds", Tones.ForLine(l), Core.Mix.Lines + l), Sampled(Core.Mix.Lines + l, c));
        _kit.Button(cells[2], "line-on", l == 1 ? on ? "On" : "Off" : on ? "Line on" : "Line off", () => _app.Cycle(P(ParamId.LineOn1)), on ? c : null);
        _kit.Knobs(b, 5, c, (P(ParamId.LineWave1), "Shape"), (P(ParamId.LineCutoff1), "Cutoff"), (P(ParamId.LineReso1), "Resonance"), (P(ParamId.LineEnv1), "Envelope"), (P(ParamId.LineLevel1), "Level"),
            (P(ParamId.LineAttack1), "Attack"), (P(ParamId.LineDecay1), "Decay"), (P(ParamId.LineEcho1), "Echo"), (P(ParamId.LineReverb1), "Reverb"), (ParamId.EchoRepeats, "Repeats"));
    }

    /// <summary>A length in words: 64ths as the simplest fraction of a bar.</summary>
    public static string LengthName(int length)
    {
        if (length == 0) return "Fade";
        int under = Groove.Ticks;
        while (length % 2 == 0 && under > 1) (length, under) = (length / 2, under / 2);
        return under == 1 ? length == 1 ? "1 bar" : $"{length} bars" : $"{length}/{under}";
    }

    /// <summary>The next length on the grid; below the shortest, the note fades by itself.</summary>
    private static int NextLength(int length, int by, int grid) =>
        Math.Clamp(by > 0 ? (length / grid + 1) * grid : (length + grid - 1) / grid * grid - grid, 0, NoteStep.Longest);

    private const float TightLengthBar = 290; // below this the time signature goes with the tools
    /// <summary>The grid, the part of the bar on screen, and the chosen note's length.</summary>
    private void LengthBar(SKRect r, int l, SKColor c)
    {
        int track = Groove.LineTrack(l), whole = _app.EditPattern.EndOf(track), views = (whole + Groove.Steps * Grid - 1) / (Groove.Steps * Grid);
        if (r.Width >= TightLengthBar) { MeterButton(r.CutLeft(38), track, c); r.Left += 5; }
        var length = r.CutRight(Math.Min(r.Width * 0.34f, 130));
        r.Right -= 5;
        _part = Math.Min(_part, views - 1);
        _note = Math.Min(_note, whole - 1);
        if (views > 1)
        {
            var parts = r.CutRight(r.Width * (views > 4 ? 0.5f : 0.44f));
            r.Right -= 5;
            int at = _app.Engine.Groove.PlayingPattern == (int)_app.Get(ParamId.Pattern) && _app.Engine.Groove.TickOf(track) is >= 0 and var t ? t / (Groove.Steps * Grid) : -1;
            void Go(int part) { _part = Math.Clamp(part, 0, views - 1); _note = _part * Groove.Steps * Grid; }
            if (views <= 4)
                for (int i = 0; i < views; i++)
                {
                    int part = i;
                    var cell = parts.Cell(i, views, gap: 3);
                    _kit.Button(cell, $"part:{i}", $"{i + 1}", () => Go(part), i == _part ? c : null);
                    if (i == at) _kit.Outline(cell, Theme.Text, 9);
                }
            else Places(parts, "part", $"{_part + 1}/{views}", _part, views, _part == at ? c : null, Go); // too many for a button each
        }
        GridChoice(r, c);

        var note = _app.EditPattern.Ticks[l, _note];
        void Change(int by) { if (!note.IsRest) _app.SetTick(l, _note, note with { Length = (short)NextLength(note.Length, by, Grid) }); }
        _kit.Box(length, Theme.Raised);
        var (minus, plus) = (length.CutLeft(length.Width * 0.28f), length.CutRight(length.Width * 0.39f));
        _kit.Text(note.IsRest ? "–" : LengthName(note.Length), length, 13, note.IsRest ? Theme.Muted : Theme.Text, true);
        _kit.Text("−", minus, 20, c, true);
        _kit.Text("+", plus, 20, c, true);
        _kit.Zone(new("shorter", minus) { Tap = _ => Change(-1) });
        _kit.Zone(new("longer", plus) { Tap = _ => Change(1) });
    }

    /// <summary>A finger on the notes: which note it has, how far it has gone, and whether it changes the pitch or the length.</summary>
    private sealed record NoteDrag(int Tick, NoteStep From, float Far, bool? Sideways, bool Changed);

    /// <summary>Sixteen steps of the grid. Notes are drawn where they start and as long as they last.</summary>
    private void NoteCells(SKRect a, int l, SKColor c)
    {
        var ticks = _app.EditPattern.Ticks;
        int grid = Grid, first = _part * Groove.Steps * grid;
        int track = Groove.LineTrack(l), whole = _app.EditPattern.EndOf(track), bar = _app.EditPattern.MeterOf(track).Bar, beat = _app.EditPattern.MeterOf(track).Beat;
        int used = _app.EditPattern.IsOwn(track) ? bar : ((int)_app.Get(ParamId.GrooveLength) + 1) * Groove.TicksPerStep;
        int now = _app.Engine.Groove.PlayingPattern == (int)_app.Get(ParamId.Pattern) ? _app.Engine.Groove.TickOf(track) : -1;
        // The tick of the first note that starts in a cell, or -1.
        int Starts(int tick) { for (int t = tick; t < tick + grid; t++) if (!ticks[l, t].IsRest) return t; return -1; }
        // The held note still sounding on a tick, or -1.
        int held = Math.Min(first, whole) - 1; // the last note before what is on screen
        while (held >= 0 && ticks[l, held].IsRest) held--;
        int Sounding(int tick)
        {
            int t = tick - 1;
            while (t >= first && ticks[l, t].IsRest) t--;
            if (t < first) t = held;
            return t >= 0 && t + ticks[l, t].Length > tick ? t : -1;
        }
        for (int i = 0; i < Groove.Steps; i++)
        {
            int tick = first + i * grid;
            if (tick >= whole) break;
            var cell = StepCell(a, i);
            _kit.Box(cell, (_app.EditPattern.IsOwn(track) ? tick % bar / Math.Max(beat, grid * 2) : i / 4) % 2 == 0 ? Theme.Raised : Theme.Mix(Theme.Raised, Theme.Card, 0.45f), 9);
            if (Starts(tick) < 0 && Sounding(tick) < 0)
                _kit.Text(tick % Groove.TicksPerStep == 0 ? $"{tick % bar / Groove.TicksPerStep + 1}" : "·", cell, 12, tick % bar < used ? Theme.Muted : Theme.Line);
        }
        for (int t = Math.Max(0, held); t < Math.Min(first + Groove.Steps * grid, whole); t++)
        {
            if (ticks[l, t] is not { IsRest: false } note) continue;
            // A fading note has no set end: it fills the rest of its cell. Any note stops where the next one starts.
            float begin = _app.EditPattern.At(track, t), end = Math.Min(whole, note.Length > 0 ? begin + note.Length : t - t % grid + grid);
            for (int n = t + 1; n < end; n++) if (!ticks[l, n].IsRest && !_app.RingsOver(l, note, ticks[l, n])) { end = _app.EditPattern.At(track, n); break; }
            for (int i = Math.Max(0, (t - first) / grid); i < Groove.Steps && first + i * grid < end; i++)
            {
                int from = first + i * grid;
                if (from + grid <= t) continue;
                var cell = StepCell(a, i);
                float X(float at) => cell.Left + cell.Width * Math.Clamp((at - from) / (float)grid, 0, 1);
                // Higher notes sit higher in the cell.
                float high = Math.Clamp((note.Note - Groove.HomeNotes[l] + 12) / 36f, 0, 1), h = Math.Min(24, cell.Height), y = cell.Bottom - h - (cell.Height - h) * high;
                bool starts = t >= from, onward = end > from + grid && i % 8 < 7;
                var block = new SKRect(X(starts ? begin : t), y, onward ? StepCell(a, i + 1).Left : X(end), y + h);
                var colour = note.Accent ? c : Theme.Mix(Theme.Card, c, 0.65f); // solid, so the pieces of a long note join without a seam
                _kit.Box(block, colour, starts && !onward ? Math.Min(8, block.Width / 2) : 2);
                if (starts && block.Width > 24) _kit.Text(NoteNames.Of(_app.InKey(note.Note)) + (note.IsChord ? $"+{note.Count - 1}" : ""), block.Inset(1, 0), 13, note.Accent ? Theme.Ink : Theme.Text, true);
                if (starts) TripletMark(track, t, cell, Theme.Text);
                if (starts && note.Slide) _kit.Box(new(block.Left - 5, y + h / 2 - 2, block.Left + 3, y + h / 2 + 2), Theme.Text, 2);
            }
        }
        for (int i = 0; i < Groove.Steps; i++)
        {
            int tick = first + i * grid;
            if (tick >= whole) break;
            var cell = StepCell(a, i);
            if (now >= tick && now < tick + grid) _kit.Outline(cell, Theme.Text, 9);
            else if (_note >= tick && _note < tick + grid) _kit.Outline(cell, c, 9);
            _kit.Zone(new($"note:{i}", cell)
            {
                Tap = _ =>
                {
                    int at = Starts(tick);
                    if (at < 0 || _note == at) _app.ToggleTick(l, at < 0 ? tick : at);
                    _note = at < 0 ? tick : at;
                },
                Down = f =>
                {
                    int at = Starts(tick) is >= 0 and var s ? s : Sounding(tick) is >= 0 and var h ? h : tick;
                    f.Memory = new NoteDrag(at, ticks[l, at], 0, null, false);
                },
                Move = f =>
                {
                    var d = (NoteDrag)f.Memory!;
                    bool sideways = d.Sideways ?? MathF.Abs(f.At.X - f.Start.X) > MathF.Abs(f.At.Y - f.Start.Y);
                    d = d with { Sideways = sideways, Far = d.Far + (sideways ? f.Step.X : -f.Step.Y) };
                    var to = _app.Moved(l, d.From, sideways ? 0 : (int)(d.Far / 13));
                    if (sideways)
                    {
                        int length = d.From.Length > 0 ? d.From.Length : grid;
                        to = (d.From.IsRest ? to : d.From) with { Length = (short)Math.Clamp(length + (int)MathF.Round(d.Far / (cell.Width + 4)) * grid, Math.Min(grid, length), NoteStep.Longest) };
                    }
                    if (d.From.IsRest || to != _app.EditPattern.Ticks[l, d.Tick]) { _app.SetTick(l, d.Tick, to, !d.Changed); d = d with { Changed = true }; }
                    _note = d.Tick;
                    f.Memory = d;
                },
                Long = () =>
                {
                    if (Starts(tick) is >= 0 and var at) _app.SetTick(l, at, default);
                    _note = tick;
                },
            });
        }
    }

    // ---- Song -----------------------------------------------------------------------------------------------

    private int _slot;

    private void SongPage(SKRect r)
    {
        var c = Theme.Song;
        var parts = r.Share(_wide, 8, 1.3f, 1);
        var groove = _app.Patch.Groove;
        int used = groove.SongUsed, pages = Math.Min(used, Groove.MaxSlots - 1) / Groove.SongLength + 1, bars = groove.Song.Sum(s => s.Pattern > 0 ? s.Bars : 0);
        if (_slot >= Groove.SongLength * pages) _slot = Groove.SongLength * pages - 1; // slots were taken out
        int page = _slot / Groove.SongLength, first = page * Groove.SongLength, heard = _app.Engine.Groove.SongPosition;
        int seconds = (int)(bars * (_app.Get(ParamId.GrooveLength) + 1) * 15 / Params.Bpm(_app.Get(ParamId.Tempo)));
        var a = _kit.Card(parts[0], _app.Get(ParamId.Chain) != 4 ? "Song (choose Song below to hear it)" : bars == 0 ? "Song" : $"Song: {BarsName(bars)}, {seconds / 60}:{seconds % 60:00}", c);
        if (pages > 1)
        {
            var turn = new SKRect(parts[0].Right - 118, parts[0].Top + 4, parts[0].Right - 8, parts[0].Top + 28);
            Places(turn, "page", $"{page + 1}/{pages}", page, pages, heard >= 0 && heard / Groove.SongLength == page ? c : null, to => _slot = to * Groove.SongLength);
        }
        for (int i = first; i < first + Groove.SongLength; i++)
        {
            int slot = i;
            var cell = a.Cell(i % 4, 4, (i - first) / 4, 4);
            var s = groove.SlotAt(i);
            bool playing = heard == i;
            _kit.Box(cell, playing ? c : Theme.Raised);
            if (i == _slot) _kit.Outline(cell, playing ? Theme.Text : c);
            _kit.Zone(new($"slot:{i}", cell) { Tap = _ => _slot = slot });
            if (s.Pattern == 0) { _kit.Text($"{i + 1}", cell, 13, Theme.Muted); continue; }
            var ink = playing ? Theme.Ink : Theme.Text;
            var words = cell.Inset(6, 4);
            if (s.Parts != Parts.All) _kit.Text(s.Parts.ToString(), words.CutBottom(Math.Min(16, words.Height / 2)), 12, playing ? Theme.Ink : c);
            _kit.Text($"{(char)('A' + s.Pattern - 1)} ×{s.Bars}", words, 17, ink, true);
        }
        var b = _kit.Card(parts[1], $"Slot {_slot + 1}", c);
        var at = groove.SlotAt(_slot);
        if (at.Pattern > 0)
        {
            TitleButton(parts[1], "slot-remove", "Delete", () => _app.RemoveSlot(_slot));
            TitleButton(parts[1], "slot-double", "Double", () => { _app.DoubleSlot(_slot); if (_slot < Groove.MaxSlots - 1) _slot++; }, 1);
            TitleButton(parts[1], "slot-play", "Play here", () => { _app.Set(ParamId.Chain, 4); _app.PlayFrom(0, _slot); }, 2, c);
        }
        var rows = b.Share(false, 6, 1, 1, 1, 1.25f);
        void Options(SKRect row, string id, string[] names, int chosen, Action<int> pick)
        {
            _kit.Box(row, Theme.Raised);
            for (int i = 0; i < names.Length; i++)
            {
                var cell = row.Cell(i, names.Length, gap: 0);
                int n = i;
                if (i == chosen) _kit.Box(cell.Inset(2), c, 8);
                _kit.Text(names[i], cell.Inset(3, 0), 14, i == chosen ? Theme.Ink : Theme.Text, i == chosen);
                _kit.Zone(new($"{id}:{i}", cell) { Tap = _ => pick(n) });
            }
        }
        Options(rows[0], "slot-pattern", ["Empty", "A", "B", "C", "D"], at.Pattern, n => _app.SetSong(_slot, n == 0 ? default : at.Pattern == 0 ? new((byte)n, (short)Math.Max(2, _app.Patch.Groove[n - 1].Bars)) : at with { Pattern = (byte)n }));
        int[] lengths = [1, 2, 4, 8, 16];
        int known = Array.IndexOf(lengths, at.Bars);
        Options(rows[1], "slot-bars", [.. lengths.Select(n => n == 1 ? "1 bar" : n.ToString()), known < 0 && at.Pattern > 0 ? $"{at.Bars}" : "Other"], at.Pattern == 0 ? -1 : known < 0 ? lengths.Length : known, n =>
        {
            if (at.Pattern == 0) return;
            if (n < lengths.Length) _app.SetSong(_slot, at with { Bars = (short)lengths[n] });
            else AskBars("Slot length", at.Bars, to => _app.SetSong(_slot, at with { Bars = (short)to }));
        });
        Options(rows[2], "slot-parts", ["All", "Drums", "Lines", "Drones"], at.Pattern == 0 ? -1 : (int)at.Parts, n => { if (at.Pattern > 0) _app.SetSong(_slot, at with { Parts = (Parts)n }); });
        _kit.Choice(rows[3].Cell(0, 3) is var wide ? new(wide.Left, wide.Top, rows[3].Cell(1, 3).Right, wide.Bottom) : default, ParamId.Chain, "What plays", c, ["Single", "A–B", "A–C", "A–D", "Song"]);
        _kit.Choice(rows[3].Cell(2, 3), ParamId.SongEnd, "At the end", c);
    }

    // ---- Play -----------------------------------------------------------------------------------------------

    private int _octave = 4;

    private void KeysPage(SKRect r)
    {
        var c = Theme.Play;
        var a = _kit.Card(_wide ? r.CutTop(76) : r.CutTop(Math.Min(248, r.Height * 0.5f)));
        r.Top += 8;
        if (_wide)
        {
            var s = a.Share(true, 8, 1.9f, 0.5f, 0.55f, 0.85f, 1.6f);
            _kit.Choice(s[0], ParamId.KeyTarget, "The keys play", c, KeyNames, 2);
            foreach (int i in new[] { 1, 2 }) s[i].Top += 17;
            _kit.Switch(s[1], ParamId.Hold, "Hold", c);
            _kit.Switch(s[2], ParamId.LiveRecord, "Record", Theme.Danger);
            Octave(s[3], c);
            KeyBar(s[4], c);
        }
        else
        {
            var s = a.Share(false, 8, 1.7f, 0.8f, 1);
            _kit.Choice(s[0], ParamId.KeyTarget, "The keys play", c, KeyNames, 2);
            _kit.Switch(s[1].Cell(0, 2), ParamId.Hold, "Hold notes", c);
            _kit.Switch(s[1].Cell(1, 2), ParamId.LiveRecord, "Record into pattern", Theme.Danger);
            Octave(s[2].CutLeft(s[2].Width * 0.33f), c);
            s[2].Left += 6;
            KeyBar(s[2], c);
        }
        if (_app.KeysAreDrums) DrumPads(r); else if (PadScale > 0) Pads(r, c); else Keyboard(r, c);
    }

    private static readonly string[] KeyNames = ["Drones", "Drone I", "Drone II", "Bass", "Lead", "Chords", "Drums"];

    private void Octave(SKRect r, SKColor c)
    {
        _kit.Text("Octave", r.CutTop(17).Inset(2, 0), 12, Theme.Muted, align: -1);
        _kit.Box(r, Theme.Raised);
        _kit.Button(r.CutLeft(Math.Min(46, r.Width * 0.33f)), "octave-", "−", () => MoveOctave(-1), size: 20);
        _kit.Button(r.CutRight(Math.Min(46, r.Width * 0.49f)), "octave+", "+", () => MoveOctave(1), size: 20);
        _kit.Text(PadScale > 0 ? $"{_octave}" : $"C{_octave}", r, 16, Theme.Text, true);
    }
    private void MoveOctave(int by) { _app.ReleaseNotes(); _octave = Math.Clamp(_octave + by, 1, 7); }

    private void Keyboard(SKRect r, SKColor c)
    {
        int whites = _wide ? 15 : 8, first = (_octave + 1) * 12;
        int[] white = [0, 2, 4, 5, 7, 9, 11];
        bool HasBlack(int w) => w % 7 is not (2 or 6);
        float w = r.Width / whites;
        int lit = _app.Note;
        SKRect Black(int i) => new(r.Left + (i + 1) * w - w * 0.31f, r.Top, r.Left + (i + 1) * w + w * 0.31f, r.Top + r.Height * 0.58f);
        int At(SKPoint p)
        {
            for (int i = 0; i < whites - 1; i++) if (HasBlack(i) && Black(i).Contains(p)) return first + i / 7 * 12 + white[i % 7] + 1;
            int k = Math.Clamp((int)((p.X - r.Left) / w), 0, whites - 1);
            return first + k / 7 * 12 + white[k % 7];
        }
        for (int i = 0; i < whites; i++)
        {
            int n = first + i / 7 * 12 + white[i % 7];
            var key = new SKRect(r.Left + i * w + 1.5f, r.Top, r.Left + (i + 1) * w - 1.5f, r.Bottom);
            _kit.Box(key, n == lit ? c : Theme.WhiteKey, 8);
            if (i % 7 == 0) _kit.Text(NoteNames.Of(n), new(key.Left, key.Bottom - 26, key.Right, key.Bottom - 6), 13, n == lit ? Theme.Ink : Theme.OnWhiteKey, true);
        }
        for (int i = 0; i < whites - 1; i++)
            if (HasBlack(i)) _kit.Box(Black(i), first + i / 7 * 12 + white[i % 7] + 1 == lit ? c : Theme.BlackKey, 6);
        PlayZone(r, At);
    }

    private void ArpPage(SKRect r)
    {
        var c = Theme.Play;
        var parts = r.Share(_wide, 8, 1.3f, 1);
        var a = _kit.Card(parts[0], "Arpeggiator plays held keys one by one", c);
        var rows = a.Share(false, 8, 1, 1, 1, 1);
        _kit.Choice(rows[0], ParamId.ArpMode, "Order", c);
        _kit.Choice(rows[1], ParamId.ArpLine, "Line", c);
        _kit.Choice(rows[2], ParamId.ArpRate, "Note length", c);
        _kit.Choice(rows[3], ParamId.ArpOctaves, "Octaves", c);
        var b = _kit.Card(parts[1], "Feel", c);
        var scale = b.CutBottom(58);
        b.Bottom -= 6;
        KeyBar(scale, c);
        _kit.Knobs(b, 2, c, (ParamId.ArpGate, "Note hold"), (ParamId.Tempo, "Tempo"));
    }
}
