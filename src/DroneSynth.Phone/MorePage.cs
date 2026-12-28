using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>As many drones as wanted: how many, how they are tuned together, and every control of one or of all at once.</summary>
public sealed partial class PhoneApp
{
    private int _more = -1; // the drone being changed, or -1 for all
    private bool _moreMotion;
    private float _moreScroll, _moreSpeed;

    private static SKColor MoreColour(int i) => i < 0 ? Theme.Text : SKColor.FromHsl(165 + i * 47 % 360, 62, 64);
    private string WavePartName => _wavePart < Waves.FirstMore ? Waves.Parts[_wavePart] : _wavePart < Waves.AllMoreLfos ? $"Drone {_wavePart - Waves.FirstMore + 3}"
        : _wavePart == Waves.AllMoreLfos ? "Every added LFO" : $"Drone {_wavePart - Waves.FirstMoreLfo + 3} LFO";
    private float More(DroneControl c) => _app.GetMore(_more, c);

    private void MorePage(SKRect r)
    {
        int count = _app.Patch.More.Count;
        _more = Math.Min(_more, count - 1);
        var top = r.CutTop(40);
        r.Top += 6;
        CountStepper(top.CutLeft(top.Width * (_wide ? 0.4f : 0.5f)));
        top.Left += 6;
        _kit.Button(top.Cell(0, 2), "arrange", "Arrange", () => Open(Sheet.Arrange), Theme.Drone1);
        _kit.Button(top.Cell(1, 2), "standing", _wide ? "Standing wave" : "Standing", () => { _display.Mode = DisplayMode.Standing; SaveVisual(); OpenDisplay(); });
        if (count == 0)
        {
            var card = _kit.Card(r, "More drones", Theme.Drone1);
            card.Top += _kit.Paragraph(Word("Add as many drones as you like. Each has its own wave, filter and LFO, and can follow drone I at any ratio. Tap a number to start, then Arrange to tune them together."), card, 15, Theme.Muted) + 12;
            var row = card.CutTop(Math.Min(56, card.Height));
            int[] starts = [4, 8, 16, 32, 64];
            for (int i = 0; i < starts.Length; i++) { int n = starts[i]; _kit.Button(row.Cell(i, starts.Length, gap: 6), $"start:{n}", n.ToString(), () => _app.SetDroneCount(n), size: 18); }
            return;
        }
        PickDrone(r.CutTop(40), count);
        r.Top += 6;
        int sounding = _app.Engine.MoreSounding;
        if (sounding < count)
        {
            _kit.Text($"{sounding + 2} of {count + 2} are playing: more is too much for this {(Computer ? "computer" : "phone")} right now", r.CutTop(18), 12, Theme.Motion);
            r.Top += 4;
        }
        if (_wide)
        {
            var cards = r.Share(true, 8, 1.35f, 1);
            MoreSound(cards[0]);
            MoreMotion(cards[1]);
            return;
        }
        var halves = r.CutTop(34);
        r.Top += 6;
        Half(0, "more-sound", "Sound", false);
        Half(1, "more-motion", "Motion", true);
        if (_moreMotion) MoreMotion(r); else MoreSound(r);
        void Half(int i, string id, string text, bool motion) => _kit.Button(halves.Cell(i, 2), id, text, () => _moreMotion = motion, _moreMotion == motion ? MoreColour(_more) : null);
    }

    private void CountStepper(SKRect r)
    {
        _kit.Box(r, Theme.Raised);
        _kit.Text($"{_app.DroneCount} drones", r.Inset(38, 0), 16, Theme.Text, true);
        void Travel(float d, Finger f)
        {
            float left = (f.Memory as float? ?? 0f) + d;
            int whole = (int)(left / 9);
            f.Memory = left - whole * 9;
            if (whole != 0) _app.SetDroneCount(_app.DroneCount + whole);
        }
        _kit.Zone(new("drone-count", r)
        {
            Slop = 5, Move = f => Travel(f.Step.X - f.Step.Y, f), Turn = t => _app.SetDroneCount(_app.DroneCount + Math.Sign(t) * (MathF.Abs(t) > 0.05f ? 10 : 1)),
            Tap = _ => _host.AskText($"How many drones, 2 to {MoreDrone.MostDrones}", _app.DroneCount.ToString(), text =>
            {
                if (int.TryParse(text.Trim(), out int n) && n is >= 2 and <= MoreDrone.MostDrones) _app.SetDroneCount(n);
                else _app.Say($"Type a number from 2 to {MoreDrone.MostDrones}");
            }),
        });
        var (minus, plus) = (r.CutLeft(40), r.CutRight(40));
        _kit.Text("−", minus, 22, Theme.Drone1, true);
        _kit.Text("+", plus, 22, Theme.Drone1, true);
        _kit.Zone(new("drone-count-", minus) { Tap = _ => _app.SetDroneCount(_app.DroneCount - 1) });
        _kit.Zone(new("drone-count+", plus) { Tap = _ => _app.SetDroneCount(_app.DroneCount + 1) });
    }

    /// <summary>A strip with every drone in it, which slides sideways. The bars show how loud each is set.</summary>
    private void PickDrone(SKRect r, int count)
    {
        var all = r.CutLeft(52);
        r.Left += 6;
        _kit.Button(all, "more:all", "All", () => _more = -1, _more < 0 ? MoreColour(-1) : null);
        const float w = 46;
        float most = Math.Max(0, count * w - 4 - r.Width);
        if (!Touch.IsHeld("more-strip")) { _moreScroll += _moreSpeed; _moreSpeed *= 0.92f; }
        _moreScroll = Math.Clamp(_moreScroll, 0, most);
        int playing = _app.Engine.MoreSounding;
        _kit.Canvas.Save();
        _kit.Canvas.ClipRect(r);
        for (int i = Math.Max(0, (int)(_moreScroll / w)); i < count && i * w - _moreScroll < r.Width; i++)
        {
            var cell = new SKRect(r.Left + i * w - _moreScroll, r.Top, r.Left + (i + 1) * w - 4 - _moreScroll, r.Bottom);
            bool here = i == _more;
            var c = MoreColour(i);
            _kit.Box(cell, here ? c : Theme.Raised);
            float level = _app.GetMore(i, DroneControl.Volume);
            _kit.Box(new(cell.Left + 7, cell.Bottom - 7, cell.Left + 7 + (cell.Width - 14) * level, cell.Bottom - 4), here ? Theme.Ink : i < playing ? c : Theme.Line, 1.5f);
            _kit.Text($"{i + 3}", new(cell.Left, cell.Top, cell.Right, cell.Bottom - 6), 14, here ? Theme.Ink : i < playing ? Theme.Text : Theme.Muted, true);
        }
        _kit.Canvas.Restore();
        void Slide(float by) { _moreScroll += by; _moreSpeed = by; }
        _kit.Zone(new("more-strip", r)
        {
            Move = f => Slide(-f.Step.X), Turn = t => PickNext(Math.Sign(t)),
            Tap = f => _more = Math.Clamp((int)((f.At.X - r.Left + _moreScroll) / w), 0, count - 1),
        });
        void PickNext(int by)
        {
            _more = Math.Clamp(_more + by, -1, count - 1);
            _moreSpeed = 0;
            _moreScroll = Math.Clamp(_moreScroll, (_more + 1) * w - r.Width, Math.Max(0, _more * w));
        }
    }

    private void MoreSound(SKRect card)
    {
        var c = MoreColour(_more);
        bool one = _more >= 0, follow = More(DroneControl.Tuning) > 0;
        var r = _kit.Card(card, one ? $"Drone {_more + 3}" : "All added drones", c);
        if (one)
        {
            TitleButton(card, "more-remove", "Remove", () => _app.RemoveDrone(_more));
            TitleButton(card, "more-copy", "Copy", () => { _app.CopyDrone(_more); _more = Math.Min(_more + 1, _app.Patch.More.Count - 1); }, 1);
            TitleButton(card, "more-wave", WaveLabel(Waves.FirstMore + _more), () => OpenWave(Waves.FirstMore + _more), 2, More(DroneControl.Wave) > 0 ? c : null);
        }
        r.Top += 4;
        var choices = r.CutBottom(36);
        r.Bottom -= 4;
        MoreChoice(choices.Cell(0, 3), DroneControl.Tuning, c, ["Free", "Ratio"]);
        MoreChoice(choices.Cell(1, 3), DroneControl.SubOctave, c, ["Sub -1", "-2"]);
        MoreChoice(choices.Cell(2, 3), DroneControl.Filter, c, ["Lows", "Highs"]);
        MoreKnobs(r, 4, c, follow ? DroneControl.Ratio : DroneControl.Pitch, DroneControl.Shape, DroneControl.SubMix, DroneControl.Volume, DroneControl.Cutoff, DroneControl.Resonance, DroneControl.Pan);
    }

    private void MoreMotion(SKRect card)
    {
        var c = MoreColour(_more);
        var r = _kit.Card(card, _more < 0 ? "Their own LFOs" : "Its own LFO", c);
        var target = r.CutBottom(36);
        r.Bottom -= 4;
        var waves = r.CutBottom(r.Height > 260 ? 72 : 36);
        r.Bottom -= 6;
        MoreChoice(target.Cell(0, 2), DroneControl.LfoTiming, c, ["Ratio", "Free"]);
        MoreChoice(target.Cell(1, 2), DroneControl.ToneTarget, c, ["Pitch", "Shape"]);
        int part = Waves.FirstMoreLfo + _more, shape = _app.WaveOf(part);
        TitleButton(card, "more-lfo-draw", shape > 0 ? WaveLabel(part) : "Draw", () => OpenWave(part), 0, shape > 0 ? c : null);
        // Steps through the shapes, with a picture of the one it has
        int wave = (int)More(DroneControl.LfoWave), options = MoreDrone.Info(DroneControl.LfoWave).Options!.Length;
        _kit.Box(waves, Theme.Raised);
        void Next(int by) => _app.SetMore(_more, DroneControl.LfoWave, (wave + by + options) % options);
        var (back, on) = (waves.CutLeft(40), waves.CutRight(40));
        _kit.Zone(new("more:LfoWave", waves) { Tap = _ => Next(1), Turn = t => Next(Math.Sign(t)) });
        _kit.Zone(new("more-lfo-", back) { Tap = _ => Next(-1) });
        _kit.Zone(new("more-lfo+", on) { Tap = _ => Next(1) });
        _kit.Text("‹", back, 22, c, true);
        _kit.Text("›", on, 22, c, true);
        _kit.Text(Kit.Nice(shape > 0 ? Waves.Names[shape] : MoreDrone.Info(DroneControl.LfoWave).Format(wave)), waves.CutLeft(waves.Width * 0.5f), 14, Theme.Text, true);
        using (var path = WavePath(_app.WavePoints(part, shape), waves.Inset(6, 8), 4)) _kit.Canvas.DrawPath(path, _kit.Stroke(c, 2));
        MoreKnobs(r, r.Width > 2.6f * r.Height ? 4 : 2, c, More(DroneControl.LfoTiming) > 0 ? DroneControl.LfoRate : DroneControl.LfoRatio, DroneControl.VolumeDepth, DroneControl.CutoffDepth, DroneControl.ToneDepth);
    }

    private void MoreKnobs(SKRect r, int columns, SKColor c, params DroneControl[] items)
    {
        int rows = (items.Length + columns - 1) / columns;
        for (int i = 0; i < items.Length; i++)
        {
            var id = items[i];
            var info = MoreDrone.Info(id);
            bool typed = id is DroneControl.Pitch or DroneControl.Ratio or DroneControl.LfoRatio or DroneControl.LfoRate;
            string reading = id == DroneControl.Shape && More(DroneControl.Wave) > 0 ? $"{More(id) * 100:0}%" : info.Format(More(id));
            _kit.Dial(r.Cell(i % columns, columns, i / columns, rows, 4), $"more:{id}", id == DroneControl.ToneDepth ? More(DroneControl.ToneTarget) > 0 ? "LFO to shape" : "LFO to pitch" : info.Name, c, More(id), info.Bipolar || id is DroneControl.Ratio or DroneControl.LfoRatio ? 0.5f : 0f, reading, null,
                // Where the drones differ, turning All moves them together.
                travel => _app.TurnMore(_more, id, travel), () => _app.SetMore(_more, id, info.Default),
                () => { if (typed) _host.AskText(id == DroneControl.Pitch ? "Pitch in Hz" : id == DroneControl.LfoRate ? "LFO speed in Hz" : id == DroneControl.Ratio ? "Times drone I, such as 3/2" : "Times LFO I, such as 1.5", reading.TrimEnd('×').Replace(" Hz", ""), t => _app.TypeMore(_more, id, t)); else _app.Say(info.Help); });
        }
    }

    private void MoreChoice(SKRect r, DroneControl id, SKColor c, string[] names)
    {
        int chosen = (int)More(id);
        _kit.Box(r, Theme.Raised);
        for (int i = 0; i < names.Length; i++)
        {
            int pick = i;
            var cell = r.Cell(i, names.Length, gap: 0);
            if (i == chosen) _kit.Box(cell.Inset(2), c, 8);
            _kit.Text(names[i], cell.Inset(3, 0), 13, i == chosen ? Theme.Ink : Theme.Text, i == chosen);
            _kit.Zone(new($"more:{id}:{i}", cell) { Tap = _ => _app.SetMore(_more, id, pick), Long = () => _app.Say(MoreDrone.Info(id).Help) });
        }
    }

    private void ArrangeSheet(SKRect r) => List(r, DroneLayout.All.Length, (i, whole, seen) =>
        Row(whole, seen, $"layout:{i}", DroneLayout.All[i].Name, DroneLayout.All[i].About, false, () => { _app.ArrangeDrones(i); _app.Say($"{DroneLayout.All[i].Name}: {_app.DroneCount} drones. Undo goes back"); }));
}
