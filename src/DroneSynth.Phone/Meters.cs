using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>A time signature for each instrument: a list of them all, and a page to choose one.</summary>
public sealed partial class PhoneApp
{
    private int _meterTrack = -1; // -1 shows the list
    private bool _meterBack;      // the picker was opened from the list
    private int _meterFor;        // what the choice is for: this instrument, the whole kit or everything
    private static readonly int[] WholeKit = [.. Enumerable.Range(0, Groove.DrumCount)], Everyone = [.. Enumerable.Range(0, Groove.TrackCount)];

    private static string TrackName(int track) => track < Groove.RowCount ? RowNames[track] : Sections[RollSection].Tabs[track - Groove.RowCount + 1];
    /// <summary>An instrument's signature, or the shared bar's when it follows that.</summary>
    private string MeterName(int track) => _app.EditPattern.IsOwn(track) ? _app.EditPattern.MeterOf(track).Name
        : (int)_app.Get(ParamId.GrooveLength) + 1 is var n && n % 4 == 0 ? $"{n / 4}/4" : n % 2 == 0 ? $"{n / 2}/8" : $"{n}/16";

    /// <summary>Opens the choice for one instrument, or with -1 the list.</summary>
    private void OpenMeter(int track)
    {
        (_meterTrack, _meterBack, _meterFor) = (track, false, 0);
        Open(Sheet.Meter);
    }

    /// <summary>A small button that shows an instrument's time signature and changes it.</summary>
    private void MeterButton(SKRect r, int track, SKColor c) =>
        _kit.Button(r, "meter", MeterName(track), () => OpenMeter(track), _app.EditPattern.IsOwn(track) ? c : null, 12);

    private void MeterSheet(SKRect r)
    {
        if (_meterTrack < 0) { MeterList(r); return; }
        int track = _meterTrack;
        var c = track < Groove.RowCount ? Theme.Beat : Theme.Lines[track - Groove.RowCount];
        var p = _app.EditPattern;
        if (_meterBack)
        {
            _kit.Button(r.CutBottom(42), "meter-list", "All instruments", () => _meterTrack = -1);
            r.Bottom -= 8;
        }
        string[] whom = [TrackName(track), "Whole drum kit", "Everything"];
        var pick = r.CutTop(40);
        for (int i = 0; i < whom.Length; i++)
        {
            int to = i;
            _kit.Button(pick.Cell(i, whom.Length, gap: 6), $"meter-for:{i}", whom[i], () => _meterFor = to, i == _meterFor ? c : null, 14);
        }
        r.Top += 8;
        int[] tracks = _meterFor switch { 1 => WholeKit, 2 => Everyone, _ => [track] };
        int chosen = _app.Patch.Groove.MeterOf(tracks[0]);
        if (tracks.Any(t => _app.Patch.Groove.MeterOf(t) != chosen)) chosen = -1; // they differ
        int bar = p.MeterOf(track).Bar, bars = p.EndOf(track) / bar;
        r.Top += _kit.Paragraph(_meterFor > 0
            ? $"Changes {(_meterFor == 1 ? "all thirteen drums" : "every drum, sample and line")} together{(chosen < 0 ? ". They differ now" : "")}. You can still change single instruments afterwards."
            : p.IsOwn(track) ? $"Goes round every {(bars > 1 ? $"{bars} bars of " : "")}{bar / Groove.TicksPerStep} sixteenths, whatever the others do. All keep the same tempo."
            : "Follows the bar everyone shares. Choose a signature to let it go round at its own length.", r, 13, Theme.Muted) + 8;
        // There is just room for it among the others when the phone is on its side.
        bool among = r.Height < 220;
        if (!among)
        {
            _kit.Button(r.CutTop(42), "meter:0", "With the bar", () => _app.SetMeters(tracks, 0), chosen == 0 ? c : null, 15);
            r.Top += 6;
        }
        // Those always there, the user's own, and one in use that is in neither list, as from someone else's preset.
        var own = _app.OwnMeters;
        int[] offered = [.. Enumerable.Range(among ? 0 : 1, Meter.All.Length - (among ? 0 : 1)), .. own, .. chosen >= Meter.All.Length && !own.Contains(chosen) ? [chosen] : Array.Empty<int>()];
        int count = offered.Length + 1, columns = among ? 8 : count > 25 ? 6 : 5, rows = (count + columns - 1) / columns;
        r.Bottom = Math.Min(r.Bottom, r.Top + rows * 58);
        for (int i = 0; i < offered.Length; i++)
        {
            int meter = offered[i];
            _kit.Button(r.Cell(i % columns, columns, i / columns, rows, 6), $"meter:{meter}", Meter.Every[meter].Name, () => _app.SetMeters(tracks, meter), chosen == meter ? c : null, 16);
        }
        _kit.Button(r.Cell((count - 1) % columns, columns, (count - 1) / columns, rows, 6), "meter-own", "+ Own", () => OpenOwnMeters(tracks), size: 14);
    }

    // ---- The user's own -------------------------------------------------------------------------------------

    private int _over = 13, _under = 8;
    private int[] _ownFor = []; // the instruments a new one is for, when it was asked for while choosing

    private void OpenOwnMeters(int[] tracks) { _ownFor = tracks; Open(Sheet.OwnMeters); }

    /// <summary>Making a time signature, and those made before.</summary>
    private void OwnMetersSheet(SKRect r)
    {
        bool low = r.Height < 330;
        var c = Theme.Beat;
        void Over(int n) => _over = Math.Clamp(n, _under switch { 16 => 3, 8 => 2, _ => 1 }, Meter.Most(_under));
        int now = Meter.Find($"{_over}/{_under}");

        var top = r.CutTop(low ? 42 : 56);
        r.Top += 6;
        _kit.Button(top.CutLeft(64), "over-", "−", () => Over(_over - 1), size: 22);
        _kit.Button(top.CutRight(64), "over+", "+", () => Over(_over + 1), size: 22);
        top = top.Inset(6, 0);
        _kit.Box(top, Theme.Raised);
        _kit.Text(Meter.Every[now].Name, top, low ? 24 : 30, c, true);
        _kit.Zone(new("over-type", top) { Tap = _ => _host.AskText("Time signature, such as 13/8", Meter.Every[now].Name, TypeMeter) });
        var unders = r.CutTop(low ? 36 : 42);
        r.Top += 6;
        for (int i = 0; i < Meter.Unders.Length; i++)
        {
            int under = Meter.Unders[i];
            _kit.Button(unders.Cell(i, Meter.Unders.Length, gap: 6), $"under:{under}", $"/{under}", () => { _under = under; Over(_over); }, under == _under ? c : null, 16);
        }
        int bar = Meter.Every[now].Bar / Groove.TicksPerStep;
        if (!low) r.Top += _kit.Paragraph($"One bar is {bar} sixteenths long; a bar of 4/4 has 16. Tap the number to type it.", r, 13, Theme.Muted) + 8;
        bool choosing = _ownFor.Length > 0;
        _kit.Button(r.CutTop(low ? 38 : 46), "own-save", choosing ? "Save and use it" : "Save", () =>
        {
            bool there = now < Meter.All.Length || _app.OwnMeters.Contains(now);
            if (!(there && choosing) && !_app.SaveMeter(now)) return;
            _app.Say($"Saved {Meter.Every[now].Name}. It is with the other time signatures");
            if (!choosing) return;
            _app.SetMeters(_ownFor, now);
            _app.Say($"Now in {Meter.Every[now].Name}");
            Open(Sheet.Meter); // back to where it was asked for
        }, c, 16);
        r.Top += 8;
        var own = _app.OwnMeters;
        if (own.Count == 0) { _kit.Text("Yours will be listed here", r.CutTop(Math.Min(r.Height, 40)), 13, Theme.Muted); return; }
        List(r, own.Count, (i, whole, seen) =>
        {
            int meter = own[i];
            string name = Meter.Every[meter].Name;
            Row(whole, seen, $"own:{i}", name, $"{Meter.Every[meter].Bar / Groove.TicksPerStep} sixteenths", meter == now, () => TypeMeter(name),
                (_confirmDelete == name ? "Sure?" : "Delete", Theme.Danger, () => Delete(name, () => _app.DeleteMeter(meter), () => { })));
        });
    }

    private void TypeMeter(string text)
    {
        if (!text.Contains('/')) text += $"/{_under}"; // only the upper number
        if (Meter.Find(text) is > 0 and var m)
        {
            var parts = Meter.Every[m].Name.Split('/');
            (_over, _under) = (int.Parse(parts[0]), int.Parse(parts[1]));
        }
        else _app.Say($"Type it like 13/8. The lower number is 2, 4, 8 or 16, and a bar can be up to {Meter.Most(4)}/4 or {Meter.Most(8)}/8 long", 8);
    }

    private void MeterList(SKRect r)
    {
        // The lines first, then the drums as on the drum page.
        int[] tracks = [.. Enumerable.Range(0, Groove.LineCount).Select(Groove.LineTrack), .. Groove.RowOrder];
        var both = r.CutTop(42);
        r.Top += 8;
        void For(int whom, int track) => (_meterTrack, _meterBack, _meterFor) = (track, true, whom);
        string Shared(int[] of) => of.All(t => _app.Patch.Groove.MeterOf(t) == _app.Patch.Groove.MeterOf(of[0])) ? MeterName(of[0]) : "mixed";
        _kit.Button(both.Cell(0, 2, gap: 8), "meter-kit", $"Whole drum kit: {Shared(WholeKit)}", () => For(1, 0), Theme.Beat, 14);
        _kit.Button(both.Cell(1, 2, gap: 8), "meter-everything", $"Everything: {Shared(Everyone)}", () => For(2, 0), size: 14);
        List(r, tracks.Length, (i, whole, seen) =>
        {
            int track = tracks[i];
            bool own = _app.EditPattern.IsOwn(track);
            void Choose() => For(0, track);
            Row(whole, seen, $"track:{track}", TrackName(track), own ? "Its own time signature" : "With the bar", own, Choose, (own ? MeterName(track) : "Change", own ? Theme.Beat : Theme.Muted, Choose));
        });
    }
}
