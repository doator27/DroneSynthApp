using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Styles for what Random writes: a walking bass, held chords, a rock beat and so on.</summary>
public sealed partial class PhoneApp
{
    private int _styleLine; // -1 for the beat

    private void OpenStyles(int line) { _styleLine = line; Open(Sheet.Style); }
    private string StyleName(int line) => PartStyle.For(line)[_app.StyleOf(line)].Name;
    private void Make(int line) { if (line < 0) _app.NewBeat(); else _app.NewLine(line); }

    private void StyleSheet(SKRect r)
    {
        bool low = r.Height < 300;
        string[] parts = ["Beat", "Bass", "Lead", "Chords"];
        var tabs = r.CutTop(low ? 34 : 40);
        for (int i = 0; i < parts.Length; i++)
        {
            int line = i - 1;
            _kit.Button(tabs.Cell(i, parts.Length), $"style-for:{line}", parts[i], () => _styleLine = line, line == _styleLine ? Colour(line) : null, 14);
        }
        r.Top += 8;
        if (!low) r.Top += _kit.Paragraph("Tap a style to hear a new part in it, and again for another. It fits the chords and the beat already there. Random keeps to it from now on.", r, 13, Theme.Muted) + 8;
        var c = Colour(_styleLine);
        var bottom = r.CutBottom(low ? 34 : 42);
        r.Bottom -= 8;
        _kit.Button(bottom.Cell(0, 2, gap: 8), "style-undo", "Undo", _app.Undo, size: 14);
        _kit.Button(bottom.Cell(1, 2, gap: 8), "style-all", "Random all lines", _app.NewLines, size: 14);
        var styles = PartStyle.For(_styleLine);
        int columns = low ? 4 : 2, rows = (styles.Length + columns - 1) / columns, chosen = _app.StyleOf(_styleLine);
        r.Bottom = Math.Min(r.Bottom, r.Top + rows * 66);
        for (int i = 0; i < styles.Length; i++)
        {
            var cell = r.Cell(i % columns, columns, i / columns, rows, 6);
            int pick = i;
            bool here = i == chosen;
            _kit.Box(cell, here ? c : Theme.Raised);
            var words = cell.Inset(9, 4);
            if (cell.Height > 42) _kit.Text(styles[i].About, words.CutBottom(words.Height * 0.45f), 12, here ? Theme.Ink : Theme.Muted, align: -1);
            _kit.Text(styles[i].Name, words, 14, here ? Theme.Ink : Theme.Text, true, -1);
            _kit.Zone(new($"style:{i}", cell) { Tap = _ => { _app.SetStyle(_styleLine, pick); Make(_styleLine); } });
        }

        static SKColor Colour(int line) => line < 0 ? Theme.Beat : Theme.Lines[line];
    }
}
