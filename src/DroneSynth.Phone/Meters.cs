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
        const int columns = 5;
        int skip = among ? 0 : 1, count = Meter.All.Length - skip, rows = (count + columns - 1) / columns;
        r.Bottom = Math.Min(r.Bottom, r.Top + rows * 58);
        for (int i = 0; i < count; i++)
        {
            int meter = i + skip;
            _kit.Button(r.Cell(i % columns, columns, i / columns, rows, 6), $"meter:{meter}", Meter.All[meter].Name, () => _app.SetMeters(tracks, meter), chosen == meter ? c : null, 16);
        }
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
