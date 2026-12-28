using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>A time signature for each instrument: a list of them all, and a page to choose one.</summary>
public sealed partial class PhoneApp
{
    private int _meterTrack = -1; // -1 shows the list
    private bool _meterBack;      // the picker was opened from the list

    private static string TrackName(int track) => track < Groove.RowCount ? RowNames[track] : Sections[RollSection].Tabs[track - Groove.RowCount + 1];
    /// <summary>An instrument's signature, or the shared bar's when it follows that.</summary>
    private string MeterName(int track) => _app.EditPattern.IsOwn(track) ? _app.EditPattern.MeterOf(track).Name
        : (int)_app.Get(ParamId.GrooveLength) + 1 is var n && n % 4 == 0 ? $"{n / 4}/4" : n % 2 == 0 ? $"{n / 2}/8" : $"{n}/16";

    /// <summary>Opens the choice for one instrument, or with -1 the list.</summary>
    private void OpenMeter(int track)
    {
        (_meterTrack, _meterBack) = (track, false);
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
        int bar = p.MeterOf(track).Bar, bars = p.EndOf(track) / bar;
        r.Top += _kit.Paragraph(p.IsOwn(track)
            ? $"Goes round every {(bars > 1 ? $"{bars} bars of " : "")}{bar / Groove.TicksPerStep} sixteenths, whatever the others do. All keep the same tempo."
            : "Follows the bar everyone shares. Choose a signature to let it go round at its own length.", r, 13, Theme.Muted) + 8;
        _kit.Button(r.CutTop(42), "meter:0", "With the bar", () => _app.SetMeter(track, 0), p.IsOwn(track) ? null : c, 15);
        r.Top += 6;
        const int columns = 5;
        int count = Meter.All.Length - 1, rows = (count + columns - 1) / columns;
        r.Bottom = Math.Min(r.Bottom, r.Top + rows * 58);
        for (int i = 0; i < count; i++)
        {
            int meter = i + 1;
            _kit.Button(r.Cell(i % columns, columns, i / columns, rows, 6), $"meter:{meter}", Meter.All[meter].Name, () => _app.SetMeter(track, meter), _app.Patch.Groove.MeterOf(track) == meter ? c : null, 16);
        }
    }

    private void MeterList(SKRect r)
    {
        // The lines first, then the drums as on the drum page.
        int[] tracks = [.. Enumerable.Range(0, Groove.LineCount).Select(Groove.LineTrack), .. Groove.RowOrder];
        List(r, tracks.Length, (i, whole, seen) =>
        {
            int track = tracks[i];
            bool own = _app.EditPattern.IsOwn(track);
            void Choose() => (_meterTrack, _meterBack) = (track, true);
            Row(whole, seen, $"track:{track}", TrackName(track), own ? "Its own time signature" : "With the bar", own, Choose, (own ? MeterName(track) : "Change", own ? Theme.Beat : Theme.Muted, Choose));
        });
    }
}
