using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Views;
using DroneSynth.Core;
using DroneSynth.Desktop;
using DroneSynth.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input.Touch;
using SadConsole.Configuration;
using Point = SadRogue.Primitives.Point;

namespace DroneSynth.Android;

/// <summary>The app window: hosts the panel full screen and feeds it touches.</summary>
[Activity(Label = "Drone Synth", MainLauncher = true, Exported = true, AlwaysRetainTaskState = true,
    LaunchMode = LaunchMode.SingleInstance, ScreenOrientation = ScreenOrientation.SensorLandscape,
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation
        | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Density)]
public class MainActivity : AndroidGameActivity
{
    /// <summary>The running synth, for the playback service.</summary>
    internal static SynthEngine? Engine { get; private set; }
    internal static bool Visible { get; private set; }

    private OpenAlAudio? _audio;
    private AndroidMidi? _midi;
    private Controller? _app;
    private SynthPanel? _panel;
    private Point _lastTouch;

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        Window.Attributes!.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;

        Engine = new SynthEngine { Muted = true };
        _audio = new OpenAlAudio(Engine);
        _midi = new AndroidMidi(this);
        string root = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
        _app = new Controller(Engine, new PresetStore(root), _midi, new PermissionAux(this, _audio));
        _app.RecordingSaved += file => Task.Run(() => PublishRecording(file));
        Engine.Muted = false;

        var size = Resources!.DisplayMetrics!;
        float aspect = Math.Max(size.WidthPixels, size.HeightPixels) / (float)Math.Min(size.WidthPixels, size.HeightPixels);
        var layout = new PanelLayout(compact: aspect > 1.65f, touch: true); // phones are wide, tablets squarer

        SadConsole.Settings.ResizeMode = SadConsole.Settings.WindowResizeOptions.Fit;
        SadConsole.Settings.Input.DoMouse = false; // touches go straight to the panel
        SadConsole.Game.Create(new Builder()
            .SetWindowSizeInCells(PanelLayout.Width, layout.Height)
            .ConfigureFonts(true)
            .WithMonoGameCtor(g =>
            {
                var graphics = (GraphicsDeviceManager)g.Services.GetService(typeof(IGraphicsDeviceManager))!;
                graphics.IsFullScreen = true;
                graphics.SupportedOrientations = DisplayOrientation.LandscapeLeft | DisplayOrientation.LandscapeRight;
            })
            .SetStartingScreen(_ => _panel = new SynthPanel(_app, layout, new(() => _audio.Status)
            {
                AskText = async (title, text) => await Microsoft.Xna.Framework.Input.KeyboardInput.Show(title, "", text),
            }))
            .IsStartingScreenFocused(true)
            .AddFrameUpdateEvent((_, _) => ReadTouch()));

        // SadConsole's own Run() would close the game at once: on Android, MonoGame's Run returns immediately.
        var game = SadConsole.Game.Instance.MonoGameInstance;
        SetContentView((View)game.Services.GetService(typeof(View))!);
        game.Run();
    }

    private void ReadTouch()
    {
        var touches = TouchPanel.GetState();
        bool down = touches.Count > 0 && touches[0].State is TouchLocationState.Pressed or TouchLocationState.Moved;
        if (touches.Count > 0)
        {
            var at = touches[0].Position;
            var r = SadConsole.Settings.Rendering.RenderRect;
            var (sx, sy) = SadConsole.Settings.Rendering.RenderScale;
            _lastTouch = new((int)((at.X - r.X) * sx), (int)((at.Y - r.Y) * sy));
        }
        _panel?.Touch(_lastTouch, down);
    }

    protected override void OnResume()
    {
        base.OnResume();
        Visible = true;
        HideSystemBars();
        StartForegroundService(new Intent(this, typeof(PlaybackService)));
    }

    protected override void OnPause()
    {
        Visible = false;
        _app?.SaveSession();
        base.OnPause();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus) HideSystemBars();
    }

#pragma warning disable CA1422 // the replacement needs Android 11; this works on every version we support
    private void HideSystemBars() => Window!.DecorView.SystemUiFlags =
        SystemUiFlags.ImmersiveSticky | SystemUiFlags.Fullscreen | SystemUiFlags.HideNavigation
        | SystemUiFlags.LayoutFullscreen | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.LayoutStable;
#pragma warning restore CA1422

    /// <summary>Back leaves the drones playing, like Home. Swiping the app away stops it.</summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e?.KeyCode != Keycode.Back) return base.DispatchKeyEvent(e);
        if (e.Action == KeyEventActions.Up) MoveTaskToBack(true);
        return true;
    }

    protected override void OnDestroy()
    {
        _app?.Dispose();
        _audio?.Dispose();
        _midi?.Dispose();
        StopService(new Intent(this, typeof(PlaybackService)));
        base.OnDestroy();
        // SadConsole can only be created once per process, so the next launch needs a new one.
        Process.KillProcess(Process.MyPid());
    }

    /// <summary>Moves a finished recording (and any extra parts) to the phone's Music/DroneSynth folder, where other apps can see it.</summary>
    private void PublishRecording(string file)
    {
        try
        {
            string folder = Path.GetDirectoryName(file)!;
            foreach (string part in Directory.GetFiles(folder, Path.GetFileNameWithoutExtension(file) + "*.wav"))
            {
                var values = new ContentValues();
                values.Put(MediaStore.IMediaColumns.DisplayName, Path.GetFileName(part));
                values.Put(MediaStore.IMediaColumns.MimeType, "audio/x-wav");
                values.Put(MediaStore.IMediaColumns.RelativePath, "Music/DroneSynth");
                var uri = ContentResolver!.Insert(MediaStore.Audio.Media.ExternalContentUri!, values) ?? throw new IOException("Music folder unavailable");
                using (var output = ContentResolver.OpenOutputStream(uri) ?? throw new IOException("Music folder unavailable"))
                using (var input = File.OpenRead(part))
                    input.CopyTo(output);
                File.Delete(part);
            }
            _app?.Say($"Saved to Music/DroneSynth/{Path.GetFileName(file)}", 15);
        }
        catch (Exception e) when (e is IOException or Java.Lang.Exception or UnauthorizedAccessException)
        {
            _app?.Say($"Kept in the app's folder: {e.Message}", 15);
        }
    }

    /// <summary>Asks for the microphone permission before using live input.</summary>
    private sealed class PermissionAux(Activity activity, IAuxInput inner) : IAuxInput
    {
        public bool Enabled => inner.Enabled;
        public string? SetEnabled(bool on)
        {
            const string mic = global::Android.Manifest.Permission.RecordAudio;
            if (on && activity.CheckSelfPermission(mic) != Permission.Granted)
            {
                activity.RunOnUiThread(() => activity.RequestPermissions([mic], 1));
                return "Allow the microphone, then tap LIVE IN again";
            }
            return inner.SetEnabled(on);
        }
    }
}
