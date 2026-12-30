using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>The mixer: a fader for each group, a group's effects, and which instruments are in it.</summary>
public sealed partial class PhoneApp
{
    private int _group;
    private readonly float[] _meter = new float[Core.Mix.Groups];
    private long _meterAt;

    private string GroupName(int g) => _app.Patch.GroupNames[g];
    private static string Instrument(int track) => track == Core.Mix.Drones ? "Drone I" : track == Core.Mix.Drones + 1 ? "Drone II" : Kit.Nice(Core.Mix.TrackName(track));
    private string TrackLabel(int track) => track is >= Groove.DrumCount and < Core.Mix.Lines ? Named(_app.Patch.Samples[track - Groove.DrumCount]) ?? $"Sample {track - Groove.DrumCount + 1}" : Instrument(track);

    private void FadersPage(SKRect r)
    {
        long now = Environment.TickCount64;
        float fall = MathF.Exp(-Math.Clamp(now - _meterAt, 0, 500) / 250f);
        _meterAt = now;
        bool solo = Enumerable.Range(0, Core.Mix.Groups).Any(g => _app.Get(ParamId.GroupSolo1 + g) > 0 && Core.Mix.Members(_app.Patch, g) > 0);
        var main = r.CutBottom(44);
        r.Bottom -= 8;
        for (int g = 0; g < Core.Mix.Groups; g++)
        {
            var c = Theme.Groups[g];
            int pick = g, members = Core.Mix.Members(_app.Patch, g);
            bool mute = _app.Get(ParamId.GroupMute1 + g) > 0, alone = _app.Get(ParamId.GroupSolo1 + g) > 0, heard = members > 0 && !mute && (!solo || alone);
            var strip = r.Cell(g, Core.Mix.Groups, gap: 5);
            _kit.Box(strip, Theme.Card, 12);
            strip = strip.Inset(2, 4);

            var head = strip.CutTop(44);
            _kit.Box(head, Touch.IsHeld($"open:{g}") ? Theme.Line : Theme.Raised);
            _kit.Box(new(head.Left + 8, head.Bottom - 5, head.Right - 8, head.Bottom - 2), c, 1.5f);
            var words = head.Inset(2, 4);
            _kit.Text(members == 0 ? "Empty" : members == 1 ? "1 part" : $"{members} parts", words.CutBottom(15), 11, Theme.Muted);
            _kit.Text(GroupName(g), words, 13, members > 0 ? Theme.Text : Theme.Muted, true);
            _kit.Zone(new($"open:{g}", head) { Tap = _ => { _group = pick; _tab[_section] = members > 0 ? 1 : 2; } });

            var buttons = strip.CutBottom(_wide ? 34 : 74);
            _kit.Button(_wide ? buttons.Cell(0, 2, gap: 4) : buttons.Cell(0, 1, 0, 2, 4), $"{ParamId.GroupMute1 + g}", _wide ? "M" : "Mute", () => _app.Cycle(ParamId.GroupMute1 + pick), mute ? Theme.Danger : null, 12);
            _kit.Button(_wide ? buttons.Cell(1, 2, gap: 4) : buttons.Cell(0, 1, 1, 2, 4), $"{ParamId.GroupSolo1 + g}", _wide ? "S" : "Solo", () => _app.Cycle(ParamId.GroupSolo1 + pick), alone ? Theme.Motion : null, 12);
            strip.Bottom -= 4;
            _kit.Text(Kit.Value(ParamId.GroupLevel1 + g, _app.Get(ParamId.GroupLevel1 + g)), strip.CutBottom(20), 12, heard ? Theme.Text : Theme.Muted, true);
            strip.Top += 6;

            _meter[g] = Math.Max(_meter[g] * fall, _app.Engine.Groove.TakePeak(g));
            _kit.Fader(strip, ParamId.GroupLevel1 + g, GroupName(g), heard ? c : Theme.Muted, _meter[g]);
        }
        Slider(main, nameof(ParamId.MainOut), _app.Get(ParamId.MainOut), 0, $"Main level {Kit.Value(ParamId.MainOut, _app.Get(ParamId.MainOut))}", Current.Color, v => _app.Set(ParamId.MainOut, v));
    }

    /// <summary>The six groups side by side; the chosen one is what the page is about.</summary>
    private void GroupBar(SKRect r)
    {
        for (int g = 0; g < Core.Mix.Groups; g++)
        {
            int pick = g;
            var cell = r.Cell(g, Core.Mix.Groups, gap: 4);
            _kit.Button(cell, $"group:{g}", GroupName(g), () => { Touch.CancelAll(); _group = pick; }, g == _group ? Theme.Groups[g] : null, 12);
            if (g != _group) _kit.Box(new(cell.Left + 10, cell.Bottom - 5, cell.Right - 10, cell.Bottom - 2), Theme.Groups[g], 1.5f);
        }
    }

    private void Rename() { int g = _group; _host.AskText("Name this group", GroupName(g), name => _app.NameGroup(g, name)); }

    private void GroupPage(SKRect r)
    {
        GroupBar(r.CutTop(40));
        r.Top += 6;
        var c = Theme.Groups[_group];
        int g = _group;
        var parts = r.Share(_wide, 8, _wide ? 1.6f : 1.75f, 1);
        var a = _kit.Card(parts[0]);
        var head = a.CutTop(36);
        _kit.Button(head.CutRight(64), $"{ParamId.GroupSolo1 + g}", "Solo", () => _app.Cycle(ParamId.GroupSolo1 + g), _app.Get(ParamId.GroupSolo1 + g) > 0 ? Theme.Motion : null);
        head.Right -= 6;
        _kit.Button(head.CutRight(64), $"{ParamId.GroupMute1 + g}", "Mute", () => _app.Cycle(ParamId.GroupMute1 + g), _app.Get(ParamId.GroupMute1 + g) > 0 ? Theme.Danger : null);
        head.Right -= 6;
        _kit.Button(head.CutRight(72), "rename", "Rename", Rename);
        head.Right -= 8;
        var members = Enumerable.Range(0, Core.Mix.Tracks).Where(t => Core.Mix.GroupOf(_app.Patch, t) == g).Select(TrackLabel).ToList();
        _kit.Text(members.Count == 0 ? "Empty" : string.Join(", ", members), head, 12, Theme.Muted, align: -1);
        a.Top += 6;
        _kit.Knobs(a, 4, c, (ParamId.GroupLevel1 + g, "Level"), (ParamId.GroupPan1 + g, "Pan"), (ParamId.GroupSpread1 + g, "Random pan"), (ParamId.GroupFilter1 + g, "Filter sweep"),
            (ParamId.GroupEcho1 + g, "Delay"), (ParamId.GroupReverb1 + g, "Reverb"), (ParamId.GroupDrive1 + g, "Drive"), (ParamId.GroupPump1 + g, "Pump"));

        var b = _kit.Card(parts[1], "Delay and reverb every group shares", Current.Color);
        _kit.Knob(b.CutLeft(b.Width * 0.3f), ParamId.EchoRepeats, "Repeats", Current.Color);
        b.Left += 8;
        float high = Math.Min(60, (b.Height - 6) / 2), gap = Math.Min(24, b.Height - 2 * high);
        b = new(b.Left, b.MidY - high - gap / 2, b.Right, b.MidY + high + gap / 2);
        _kit.Choice(b.CutTop(high), ParamId.EchoTime, "Delay time", Current.Color);
        _kit.Stepper(b.CutBottom(high), ParamId.ReverbAlgo, "Reverb type (drones too)", Current.Color);
    }

    private void MembersPage(SKRect r)
    {
        GroupBar(r.CutTop(40));
        r.Top += 6;
        var a = _kit.Card(r);
        var head = a.CutTop(36);
        _kit.Button(head.CutRight(72), "rename", "Rename", Rename);
        head.Right -= 8;
        _kit.Text(Word($"Tap to add to {GroupName(_group)}, drag for own level"), head, 13, Theme.Muted, align: -1);
        a.Top += 6;
        int columns = _wide ? 5 : 3, rows = (Core.Mix.Tracks + columns - 1) / columns;
        for (int t = 0; t < Core.Mix.Tracks; t++)
        {
            // The drones and lines come first: they are what most groups are built around.
            int track = (t + Core.Mix.Lines) % Core.Mix.Tracks, g = Core.Mix.GroupOf(_app.Patch, track);
            var cell = a.Cell(t % columns, columns, t / columns, rows);
            var id = ParamId.TrackGroup1 + track;
            var level = Core.Mix.TrackLevel(track);
            var c = Theme.Groups[g];
            bool here = g == _group, held = Touch.IsHeld(id.ToString());
            _kit.Box(cell, held ? Theme.Line : here ? Theme.Mix(Theme.Raised, c, 0.35f) : Theme.Raised);
            if (here) _kit.Outline(cell, c);
            var words = cell.Inset(8, 5);
            var bar = words.CutBottom(4);
            _kit.Box(bar, Theme.Line, 2);
            _kit.Box(new(bar.Left, bar.Top, bar.Left + Math.Max(4, bar.Width * _app.Get(level)), bar.Bottom), c, 2);
            words.Bottom -= 1;
            bool dragging = Touch.HeldBy(id.ToString()) is { Dragging: true };
            _kit.Text(dragging ? $"Level {Kit.Value(level, _app.Get(level))}" : GroupName(g), words.CutBottom(14), 11, dragging ? Theme.Text : c);
            _kit.Text(TrackLabel(track), words, 14, Theme.Text, true);
            _kit.Zone(new(id.ToString(), cell)
            {
                Tap = _ => { if (here) _app.Say($"{TrackLabel(track)} is already here. Choose another group above to move it"); else _app.Set(id, _group); },
                Move = f => _app.Set(level, _app.Get(level) + f.Step.X / 200),
                Long = () => { (_detail, _detailLabel) = (level, TrackLabel(track) + " level"); Open(Sheet.Control); },
            });
        }
    }
}
