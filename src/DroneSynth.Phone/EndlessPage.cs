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

        var a = _kit.Card(parts[0], on ? music.SectionName is { Length: > 0 } part ? $"{part}, in {music.KeyName}" : $"Now in {music.KeyName}" : "Music that makes itself up", c);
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
            bool silent = on && music.SitsOut(i);
            float here = on && !silent ? music.Presence(i) : 0;
            _kit.Box(cell, Theme.Raised);
            if (here > 0.01f) _kit.Box(new(cell.Left, cell.Top, cell.Left + cell.Width * here, cell.Bottom), Theme.Mix(Theme.Raised, c, 0.35f));
            var words = cell.Inset(10, 3);
            if (on && cell.Height > 34) _kit.Text(silent ? "Sitting out" : here < 0.02f ? i > 3 ? "In the background" : "Resting" : music.SoundOf(i) ?? "Your sound", words.CutBottom(words.Height * 0.45f), 12, Theme.Muted, align: -1);
            _kit.Text(Endless.PartNames[i], words, 14, here > 0.02f ? Theme.Text : Theme.Muted, true, -1);
        }

        var b = _kit.Card(parts[1]);
        // It always keeps to a key: the chosen one, or one it picks.
        var row = b.CutTop(34);
        int mood = (int)_app.Get(ParamId.EndlessMood);
        int genre = (int)_app.Get(ParamId.EndlessGenre);
        _kit.Button(row.Cell(0, 3, gap: 6), "genre", Genre.All[genre].Name, () => Open(Sheet.Genre), genre > 0 ? c : null, 14);
        _kit.Button(row.Cell(1, 3, gap: 6), "mood", mood > 0 ? Mood.All[mood].Name : "Any mood", () => Open(Sheet.Mood), mood > 0 ? c : null, 14);
        _kit.Button(row.Cell(2, 3, gap: 6), "key", _app.Get(ParamId.Scale) > 1 ? _app.KeyName : "Any key", OpenKeys, size: 14);
        b.Top += 6;
        var choices = b.CutBottom(Math.Clamp(b.Height * 0.55f, 104, 128));
        b.Bottom -= 4;
        _kit.Choice(choices.Cell(0, 1, 0, 2, 6), ParamId.EndlessDrums, "Drums", c, ["None", "Soft", "Beat"]);
        var last = choices.Cell(0, 1, 1, 2, 6);
        _kit.Choice(last.Cell(0, 2, gap: 6), ParamId.EndlessKey, "Key", c, ["Stay", "Wander"]);
        _kit.Choice(last.Cell(1, 2, gap: 6), ParamId.EndlessSounds, "Sounds", c, ["Change", "Keep"]);
        _kit.Knobs(b, 3, c, (ParamId.EndlessPace, "Pace"), (ParamId.EndlessBusy, "Notes"), (ParamId.Tempo, "Tempo"));
    }

    private void GenreSheet(SKRect r)
    {
        int columns = _wide ? 5 : 3, chosen = (int)_app.Get(ParamId.EndlessGenre);
        var groups = new[] { ("Western", false), ("Around the world", true) }.Select(g => (g.Item1, Items: Enumerable.Range(0, Genre.All.Length).Where(i => Genre.All[i].World == g.Item2).ToArray())).ToArray();
        int rows = groups.Sum(g => (g.Items.Length + columns - 1) / columns);
        const float gap = 6, head = 22;
        float height = Math.Min(48, (r.Height - head * groups.Length - gap * rows) / rows);
        foreach (var (name, items) in groups)
        {
            _kit.Text(name, r.CutTop(head).Inset(2, 0), 13, Theme.Muted, true, -1);
            for (int k = 0; k < items.Length; k += columns)
            {
                var row = r.CutTop(height);
                r.Top += gap;
                for (int i = k; i < Math.Min(k + columns, items.Length); i++)
                {
                    int pick = items[i];
                    _kit.Button(row.Cell(i - k, columns, gap: gap), $"genre:{pick}", Genre.All[pick].Name, () => { _app.Set(ParamId.EndlessGenre, pick); Close(); }, pick == chosen ? Theme.Song : null, 14);
                }
            }
        }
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
