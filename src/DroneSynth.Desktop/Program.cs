using System.Diagnostics;
using DroneSynth.Core;
using DroneSynth.Desktop;
using DroneSynth.UI;
using SadConsole;
using SadConsole.Configuration;

// Optional: --compact and --touch show the classic panel's small layout and touch controls.
var layout = new PanelLayout(args.Contains("--compact"), args.Contains("--touch"));
// Optional: --data <folder> keeps presets, recordings and settings somewhere else.
int at = Array.IndexOf(args, "--data");
string root = at >= 0 && at + 1 < args.Length ? args[at + 1] : PresetStore.DefaultRoot;

var engine = new SynthEngine { Muted = true, EaseOff = true }; // until the last session is loaded
var midi = MidiInputs.Create();
OpenAlAudio? audio = null;
Controller? app = null;
bool change = false; // to the other look
try
{
    audio = new OpenAlAudio(engine);
    app = new Controller(engine, new PresetStore(root), midi, audio);
    engine.Muted = false;

    // Optional: --classic and --modern choose the look for this time only; --software draws without the graphics card.
    bool classic = args.Contains("--classic") || layout.Touch || layout.Compact || (app.Settings.ClassicPanel && !args.Contains("--modern"));
    if (classic) Classic(app, audio);
    else
    {
        using var window = new ModernWindow(app, () => audio.Status, args.Contains("--software"));
        window.Run();
        System.Console.Error.WriteLine(window.Details);
        change = window.WantsClassic;
    }
    if (change) app.Settings.ClassicPanel = !classic;
}
catch (Exception e)
{
    change = false;
    CrashReport.Show(e, root);
    return 1;
}
finally
{
    app?.Dispose();
    audio?.Dispose();
    midi?.Dispose();
    Game.Instance?.Dispose();
    // The two looks each want the whole graphics system, so changing starts the program afresh. The session has just been saved.
    if (change) Restart();
}
return 0;

void Classic(Controller app, OpenAlAudio audio)
{
    Settings.WindowTitle = "Drone Synth";
    Settings.ResizeMode = Settings.WindowResizeOptions.Fit;
    Settings.AllowWindowResize = true;

    app.Say("Ctrl+L goes to the modern look", 8);
    Game.Create(new Builder()
        .SetWindowSizeInCells(PanelLayout.Width, layout.Height)
        .ConfigureFonts(true)
        .SetStartingScreen(_ => new SynthPanel(app, layout, new(() => audio.Status)
        {
            ToggleFullScreen = () => Game.Instance.ToggleFullScreen(),
            Quit = () => Game.Instance.MonoGameInstance.Exit(),
            ChangeLook = () => { change = true; Game.Instance.MonoGameInstance.Exit(); },
        }))
        .IsStartingScreenFocused(true));
    Game.Instance.Run();
}

void Restart()
{
    if (Environment.ProcessPath is not { } program) return;
    var start = new ProcessStartInfo(program);
    if (Path.GetFileNameWithoutExtension(program) == "dotnet") start.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
    foreach (string a in args) if (a is not ("--classic" or "--modern" or "--compact" or "--touch")) start.ArgumentList.Add(a);
    Process.Start(start)?.Dispose();
}
