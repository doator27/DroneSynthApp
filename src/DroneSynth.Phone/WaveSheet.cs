using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Drawing a wave with a finger, or picking one, for any drone, line or LFO.</summary>
public sealed partial class PhoneApp
{
    private int _wavePart;
    private readonly Random _waveRandom = new();

    private void OpenWave(int part) { _wavePart = part; Open(Sheet.Wave); }
    private string WaveLabel(int part) => _app.WaveOf(part) is > 0 and var w ? Kit.Nice(Waves.Names[w]) : "Wave";
    private static SKColor WaveColour(int part) => part switch { >= Waves.AllMoreLfos => MoreColour(part - Waves.FirstMoreLfo), 0 => Theme.Drone1, 1 => Theme.Drone2, >= Waves.FirstMore => MoreColour(part - Waves.FirstMore), >= Waves.FirstLfo => Theme.Motion, _ => Theme.Lines[part - Waves.FirstLine] };

    private void WaveSheet(SKRect r)
    {
        int added = _app.Patch.More.Count;
        if (_wavePart >= Waves.AllMoreLfos ? added == 0 || _wavePart - Waves.FirstMoreLfo >= added : _wavePart >= Waves.FirstMore + added) _wavePart = 0; // undone while open
        var tabs = r.CutTop(36);
        r.Top += 8;
        for (int i = 0; i < Waves.Parts.Length; i++)
        {
            int part = i;
            _kit.Button(tabs.Cell(i, Waves.Parts.Length, gap: 4), $"wave-part:{i}", r.Width < 350 ? Waves.Parts[i].Replace("Drone", "Dr.") : Waves.Parts[i], () => _wavePart = part, i == _wavePart ? WaveColour(i) : null, 12);
        }
        var halves = r.Share(_wide, 10, 1, 1.15f);
        DrawingBoard(halves[0], WaveColour(_wavePart));
        WaveList(halves[1], WaveColour(_wavePart));
    }

    private void DrawingBoard(SKRect r, SKColor c)
    {
        var tools = r.CutBottom(38);
        r.Bottom -= 6;
        _kit.Button(tools.Cell(0, 5, gap: 5), "wave-undo", "Undo", _app.Undo);
        void Tool(int i, string id, string text, Func<float[], float[]> change) => _kit.Button(tools.Cell(i, 5, gap: 5), id, text, () => { if (_app.EditWave(_wavePart, change)) HearWave(); });
        Tool(1, "wave-smooth", "Smooth", Waves.Smooth);
        Tool(2, "wave-flip", "Flip", Waves.Flip);
        Tool(3, "wave-double", "Double", Waves.Double);
        Tool(4, "wave-random", "Random", _ => Waves.Random(_waveRandom));

        _kit.Box(r, Theme.Raised);
        var board = r.Inset(8, 10);
        for (int i = 1; i < 4; i++) _kit.Canvas.DrawLine(board.Left + board.Width * i / 4, board.Top, board.Left + board.Width * i / 4, board.Bottom, _kit.Stroke(Theme.Line, 1));
        _kit.Canvas.DrawLine(board.Left, board.MidY, board.Right, board.MidY, _kit.Stroke(Theme.Muted.WithAlpha(120), 1));
        int option = _app.WaveOf(_wavePart);
        using (var path = WavePath(_app.WavePoints(_wavePart, option), board, 1))
        {
            _kit.Canvas.DrawPath(path, _kit.Stroke(c.WithAlpha(60), 7));
            _kit.Canvas.DrawPath(path, _kit.Stroke(c, 2.5f));
        }
        if (option < Waves.FirstMine && !_kit.IsHeld("wave-board")) _kit.Text(Word("Draw here with a finger"), new(board.Left, board.Bottom - 18, board.Right, board.Bottom), 12, Theme.Muted);

        // The finger draws from where it was to where it is, however fast it moves.
        (float X, float Y) At(SKPoint p) => (Math.Clamp((p.X - board.Left) / board.Width, 0, 1), Math.Clamp((board.MidY - p.Y) / board.Height * 2, -1, 1));
        void Stroke(SKPoint from, SKPoint to, bool start)
        {
            var (a, b) = (At(from), At(to));
            _app.EditWave(_wavePart, s => Waves.Draw(s, a.X, a.Y, b.X, b.Y), start);
        }
        _kit.Zone(new("wave-board", r)
        {
            Slop = 1,
            Down = f => { f.Memory = _app.EditWave(_wavePart, s => { var (x, y) = At(f.At); return Waves.Draw(s, x, y, x, y); }); },
            Move = f => { if (f.Memory is true) Stroke(f.At - f.Step, f.At, false); },
            Up = f => { if (f.Memory is true) HearWave(); },
        });
    }

    private static SKPath WavePath(float[] points, SKRect r, int every)
    {
        var path = new SKPath();
        for (int i = 0; i < Waves.Points; i += every)
        {
            var p = new SKPoint(r.Left + r.Width * (i + 0.5f) / Waves.Points, r.MidY - points[i] * r.Height / 2);
            if (i == 0) path.MoveTo(p); else path.LineTo(p);
        }
        return path;
    }

    private void WaveList(SKRect r, SKColor c)
    {
        int count = Waves.Names.Length, columns = 5, rows = (count + columns - 1) / columns, chosen = _app.WaveOf(_wavePart);
        for (int i = 0; i < count; i++)
        {
            int pick = i;
            bool on = i == chosen, empty = i >= Waves.FirstMine && _app.Patch.Waves[i - Waves.FirstMine] is null;
            var cell = r.Cell(i % columns, columns, i / columns, rows, 5);
            _kit.Box(cell, on ? c : Theme.Raised);
            var picture = cell.Inset(8, 4);
            _kit.Text(i == 0 ? "Its own" : Kit.Nice(Waves.Names[i]), picture.CutBottom(14), 11, on ? Theme.Ink : Theme.Muted);
            picture.Bottom -= 2;
            if (empty) _kit.Text("+", picture, 16, on ? Theme.Ink : Theme.Muted, true);
            else
            {
                using var path = WavePath(_app.WavePoints(_wavePart, i), picture.Inset(0, 2), 4);
                _kit.Canvas.DrawPath(path, _kit.Stroke(on ? Theme.Ink : i >= Waves.FirstMine ? c : Theme.Text, 1.8f));
            }
            _kit.Zone(new($"wave:{i}", cell) { Tap = _ => { _app.ChooseWave(_wavePart, pick); HearWave(); } });
        }
    }

    /// <summary>Starting over from one tone: which wave it has.</summary>
    private void BlankSheet(SKRect r)
    {
        r.Top += _kit.Paragraph("One steady tone and nothing else: no effects, movement or beat. Choose its wave, then build it up.", r, 15, Theme.Muted) + 10;
        void Start(int wave) { Close(); _app.StartBlank(wave); Show(0, 0); }
        _kit.Button(r.CutBottom(44), "blank-draw", "Draw a wave of my own", () => { Start(1); OpenWave(0); }, Theme.Drone1, 15);
        r.Bottom -= 8;
        int[] picks = [.. Enumerable.Range(1, Waves.Names.Length - 1).Where(i => i < Waves.FirstMine || _app.Patch.Waves[i - Waves.FirstMine] is not null)];
        int columns = r.Height < 260 && picks.Length > 18 ? 9 : r.Height < 260 ? 6 : r.Width < 350 ? 4 : 5, rows = (picks.Length + columns - 1) / columns;
        for (int k = 0; k < picks.Length; k++)
        {
            int wave = picks[k];
            var cell = r.Cell(k % columns, columns, k / columns, rows, 6);
            _kit.Box(cell, Theme.Raised);
            var picture = cell.Inset(8, 5);
            _kit.Text(Kit.Nice(Waves.Names[wave]), picture.CutBottom(14), 11, Theme.Muted);
            picture.Bottom -= 2;
            using var path = WavePath(_app.WavePoints(0, wave), picture.Inset(0, 2), 4);
            _kit.Canvas.DrawPath(path, _kit.Stroke(Theme.Drone1, 1.8f));
            _kit.Zone(new($"blank:{wave}", cell) { Tap = _ => Start(wave) });
        }
    }

    /// <summary>Drones are heard anyway; a line plays a note, unless the groove is already playing.</summary>
    private void HearWave()
    {
        int line = _wavePart - Waves.FirstLine;
        if (line is >= 0 and < Groove.LineCount && _app.Get(ParamId.Play) == 0) _app.Preview(line, Groove.HomeNotes[line]);
    }
}
