using DroneSynth.Core;
using DroneSynth.Desktop;
using DroneSynth.UI;
using SadConsole;
using SadConsole.Configuration;

// Optional: --compact and --touch show the phone layout and controls, for trying them on a computer.
var layout = new PanelLayout(args.Contains("--compact"), args.Contains("--touch"));
// Optional: --data <folder> keeps presets, recordings and settings somewhere else.
int at = Array.IndexOf(args, "--data");
string root = at >= 0 && at + 1 < args.Length ? args[at + 1] : PresetStore.DefaultRoot;

var engine = new SynthEngine { Muted = true }; // until the last session is loaded
using var midi = MidiInputs.Create();
OpenAlAudio? audio = null;
Controller? app = null;
try
{
    audio = new OpenAlAudio(engine);
    app = new Controller(engine, new PresetStore(root), midi, audio);
    engine.Muted = false;

    Settings.WindowTitle = "Drone Synth";
    Settings.ResizeMode = Settings.WindowResizeOptions.Fit;
    Settings.AllowWindowResize = true;

    Game.Create(new Builder()
        .SetWindowSizeInCells(PanelLayout.Width, layout.Height)
        .ConfigureFonts(true)
        .SetStartingScreen(_ => new SynthPanel(app, layout, new(() => audio.Status)
        {
            ToggleFullScreen = () => Game.Instance.ToggleFullScreen(),
            Quit = () => Game.Instance.MonoGameInstance.Exit(),
        }))
        .IsStartingScreenFocused(true));
    Game.Instance.Run();
}
catch (Exception e)
{
    CrashReport.Show(e, root);
    return 1;
}
finally
{
    app?.Dispose();
    audio?.Dispose();
    Game.Instance?.Dispose();
}
return 0;
