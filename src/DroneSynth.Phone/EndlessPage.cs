using DroneSynth.Core;
using SkiaSharp;

namespace DroneSynth.Phone;

/// <summary>Endless music: start it, steer it, and see who is playing.</summary>
public sealed partial class PhoneApp
{
    private void EndlessPage(SKRect r)
    {
        var c = Theme.Song;
        var music = _app.Engine.Endless;
        bool on = _app.Get(ParamId.Endless) > 0;
        var parts = r.Share(_wide, 8, 1, 1.25f);

        var a = _kit.Card(parts[0], on ? $"Now in {music.KeyName}" : "Music that makes itself up", c);
        var tools = a.CutBottom(46);
        a.Bottom -= 6;
        if (on)
        {
            _kit.Button(tools.CutRight(tools.Width * 0.45f), "endless-new", "Something new", () => { music.Skip(); _app.Say("Something new from the next bar"); }, size: 15);
            tools.Right -= 6;
        }
        _kit.Button(tools, "endless", on ? "Stop" : "Start endless music", () => _app.Cycle(ParamId.Endless), on ? null : Theme.Go, 16);
        for (int i = 0; i < Endless.PartNames.Length; i++)
        {
            var cell = a.Cell(i % 2, 2, i / 2, 3, 5);
            float here = on ? music.Presence(i) : 0;
            _kit.Box(cell, Theme.Raised);
            if (here > 0.01f) _kit.Box(new(cell.Left, cell.Top, cell.Left + cell.Width * here, cell.Bottom), Theme.Mix(Theme.Raised, c, 0.35f));
            var words = cell.Inset(10, 3);
            if (on && cell.Height > 34) _kit.Text(here < 0.02f ? i > 3 ? "In the background" : "Resting" : music.SoundOf(i) ?? "Your sound", words.CutBottom(words.Height * 0.45f), 12, Theme.Muted, align: -1);
            _kit.Text(Endless.PartNames[i], words, 14, here > 0.02f ? Theme.Text : Theme.Muted, true, -1);
        }

        var b = _kit.Card(parts[1]);
        // It always keeps to a key: the chosen one, or one it picks.
        var row = b.CutTop(34);
        int mood = (int)_app.Get(ParamId.EndlessMood);
        _kit.Button(row.Cell(0, 2, gap: 6), "mood", mood > 0 ? Mood.All[mood].Name : "Any mood", () => Open(Sheet.Mood), mood > 0 ? c : null, 14);
        _kit.Button(row.Cell(1, 2, gap: 6), "key", _app.Get(ParamId.Scale) > 1 ? _app.KeyName : "Any key", OpenKeys, size: 14);
        b.Top += 6;
        var choices = b.CutBottom(Math.Clamp(b.Height * 0.55f, 104, 128));
        b.Bottom -= 4;
        _kit.Choice(choices.Cell(0, 1, 0, 2, 6), ParamId.EndlessDrums, "Drums", c, ["None", "Soft", "Beat"]);
        var last = choices.Cell(0, 1, 1, 2, 6);
        _kit.Choice(last.Cell(0, 2, gap: 6), ParamId.EndlessKey, "Key", c, ["Stay", "Wander"]);
        _kit.Choice(last.Cell(1, 2, gap: 6), ParamId.EndlessSounds, "Sounds", c, ["Change", "Keep"]);
        _kit.Knobs(b, 3, c, (ParamId.EndlessPace, "Pace"), (ParamId.EndlessBusy, "Notes"), (ParamId.Tempo, "Tempo"));
    }

    private void MoodSheet(SKRect r)
    {
        int columns = _wide ? 3 : 2, rows = (Mood.All.Length + columns - 1) / columns;
        for (int i = 0; i < Mood.All.Length; i++)
        {
            var cell = r.Cell(i % columns, columns, i / columns, rows, 8);
            int pick = i;
            bool here = i == (int)_app.Get(ParamId.EndlessMood);
            _kit.Box(cell, here ? Theme.Song : Theme.Raised);
            var words = cell.Inset(10, 4);
            if (cell.Height > 62) { var about = words.CutBottom(words.Height * 0.6f); _kit.Paragraph(Mood.All[i].About, about, 12, here ? Theme.Ink : Theme.Muted); }
            _kit.Text(Mood.All[i].Name, words, 15, here ? Theme.Ink : Theme.Text, true, -1);
            _kit.Zone(new($"mood:{i}", cell) { Tap = _ => { _app.Set(ParamId.EndlessMood, pick); Close(); } });
        }
    }
}
