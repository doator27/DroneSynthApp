using System.Runtime.InteropServices;

namespace DroneSynth.Desktop;

/// <summary>Saves and shows an error that stopped the app, instead of it vanishing without a word.</summary>
internal static class CrashReport
{
    public static void Show(Exception e, string folder)
    {
        string file = Path.Combine(folder, "error.txt");
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, $"{DateTime.Now:u}\n{RuntimeInformation.OSDescription}\n{e}\n");
        }
        catch (Exception io) when (io is IOException or UnauthorizedAccessException) { file = "(could not be saved)"; }
        Console.Error.WriteLine(e);
        bool graphics = e.GetType().Name == "NoSuitableGraphicsDeviceException";
        string text = (graphics ? "Drone Synth needs a graphics driver with OpenGL. Updating your graphics driver usually fixes this."
            : "Drone Synth had to stop.") + $"\n\n{e.Message}\n\nDetails: {file}";
        if (OperatingSystem.IsWindows()) MessageBoxW(0, text, "Drone Synth", 0x10);
    }

    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(nint owner, string text, string title, uint type);
}
