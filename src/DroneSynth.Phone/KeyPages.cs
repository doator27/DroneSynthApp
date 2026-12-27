using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Choosing a key, and pads that only have the key's notes.</summary>
public sealed partial class PhoneApp
{
    /// <summary>The key, which opens the list of scales, and the switch that keeps everything in it.</summary>
    private void KeyBar(SKRect r, SKColor c, bool label = true)
    {
        if (label) _kit.Text("Key", r.CutTop(17).Inset(2, 0), 12, Theme.Muted, align: -1);
        bool on = _app.ActiveScale > 0;
        _kit.Button(r.CutRight(Math.Clamp(r.Width * 0.35f, 60, 76)), "in-key", on ? "In key" : "Any note", _app.ToggleKeyLock, on ? c : null);
        r.Right -= 5;
        _kit.Button(r, "key", _app.Get(ParamId.Scale) > 0 ? _app.KeyName : "Choose a key", OpenKeys);
    }

    private void OpenKeys()
    {
        Open(Sheet.Key);
        _scroll = Math.Max(0, ((int)_app.Get(ParamId.Scale) - 2) * 52); // starts near the one in use
    }

    private void KeySheet(SKRect r)
    {
        var c = Theme.Play;
        int root = (int)_app.Get(ParamId.ScaleRoot), scale = (int)_app.Get(ParamId.Scale);
        bool wide = r.Width > 440 && r.Height < 330;
        var top = r.CutTop(wide ? 40 : 86);
        for (int i = 0; i < 12; i++)
        {
            int pick = i;
            _kit.Button(wide ? top.Cell(i, 12, gap: 4) : top.Cell(i % 6, 6, i / 6, 2, 5), $"root:{i}", Scales.Roots[i], () => _app.Set(ParamId.ScaleRoot, pick), i == root ? c : null, 15);
        }
        r.Top += 8;
        var tools = r.CutBottom(44);
        r.Bottom -= 8;
        bool on = _app.ActiveScale > 0;
        _kit.Button(tools.Cell(0, 2, gap: 8), "in-key", on ? "Stay in key: on" : "Stay in key: off", _app.ToggleKeyLock, on ? c : null, 15);
        _kit.Button(tools.Cell(1, 2, gap: 8), "surprise", "Surprise me", () =>
        {
            int next = _random.Next(2, Scales.All.Length);
            _app.Set(ParamId.ScaleRoot, _random.Next(12));
            _app.Set(ParamId.Scale, next);
            _scroll = Math.Max(0, (next - 2) * 52);
        }, size: 15);
        // "Any note" is what the switch is for, so the list starts after it.
        List(r, Scales.All.Length - 1, (i, whole, seen) =>
        {
            var s = Scales.All[i + 1];
            Row(whole, seen, $"scale:{i + 1}", s.Name, s.From, on && i + 1 == scale, () => _app.Set(ParamId.Scale, i + 1));
        });
    }
    private readonly Random _random = new();

    /// <summary>The scale the pads show, or 0 for a piano keyboard, which suits all twelve notes better.</summary>
    private int PadScale => _app.ActiveScale > 1 ? _app.ActiveScale : 0;

    private void Pads(SKRect r, SKColor c)
    {
        int scale = PadScale, root = (int)_app.Get(ParamId.ScaleRoot), size = Scales.All[scale].Notes.Length;
        int columns = size * (size < 4 || (_wide && size < 7) ? 2 : 1), rows = Math.Clamp((int)(r.Height / 78), 1, 4);
        // Each row is higher than the one below; the home note is on the left.
        int home = (_octave + 1) * 12 + (root > 6 ? root - 12 : root) - (rows > 2 ? 12 : 0), lit = _app.Note;
        int At(int column, int row)
        {
            int n = Scales.Step(home, scale, row * columns + column);
            while (n > 120) n -= 12;
            return n;
        }
        SKRect Cell(int column, int row) => r.Cell(column, columns, rows - 1 - row, rows, 5);
        int Under(SKPoint p) => At(Math.Clamp((int)((p.X - r.Left) / r.Width * columns), 0, columns - 1), rows - 1 - Math.Clamp((int)((p.Y - r.Top) / r.Height * rows), 0, rows - 1));
        for (int row = 0; row < rows; row++)
            for (int i = 0; i < columns; i++)
            {
                int n = At(i, row);
                bool here = n == lit, first = i % size == 0;
                var cell = Cell(i, row);
                _kit.Box(cell, here ? c : first ? Theme.Mix(Theme.Raised, c, 0.4f) : Theme.Raised, 12);
                _kit.Text(NoteNames.Of(n), cell.Inset(3, 0), 15, here ? Theme.Ink : Theme.Text, true);
            }
        PlayZone(r, Under);
    }

    /// <summary>Each finger plays its own key, and sliding moves to the next one.</summary>
    private void PlayZone(SKRect r, Func<SKPoint, int> at) => _kit.Zone(new("keys", r)
    {
        Slop = 1,
        Down = f => { int n = at(f.At); f.Memory = n; _app.NoteOn(n); },
        Move = f => { int n = at(f.At); if (f.Memory is int old && old != n) { _app.NoteOn(n); _app.NoteOff(old); f.Memory = n; } },
        Up = f => { if (f.Memory is int n) _app.NoteOff(n); f.Memory = null; },
    });
}
