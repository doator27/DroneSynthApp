using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Text;
using Android.Views;
using DroneSynth.Core;
using DroneSynth.Desktop;
using DroneSynth.Phone;
using SkiaSharp;

namespace DroneSynth.Android;

/// <summary>The app window: hosts the phone interface full screen, feeds it touches and installs updates.</summary>
[Activity(Label = "Drone Synth", MainLauncher = true, Exported = true, AlwaysRetainTaskState = true,
    LaunchMode = LaunchMode.SingleInstance, ScreenOrientation = ScreenOrientation.FullUser,
    Theme = "@android:style/Theme.DeviceDefault.NoActionBar.Fullscreen",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Navigation
        | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.UiMode | ConfigChanges.Density)]
[IntentFilter([Intent.ActionSend, Intent.ActionSendMultiple], Categories = [Intent.CategoryDefault], DataMimeTypes = ["audio/*", "application/zip", "application/x-zip-compressed", "application/ogg"], Label = "Add to samples")]
public class MainActivity : Activity, IPhoneHost
{
    /// <summary>The running synth, for the playback service.</summary>
    internal static SynthEngine? Engine { get; private set; }
    internal static bool Visible { get; private set; }
    internal static MainActivity? Current { get; private set; }

    private static readonly HttpClient Http = new();
    private readonly Handler _handler = new(Looper.MainLooper!);
    /// <summary>Drawing happens on the graphics thread, touches and timers on the main one; they take turns.</summary>
    private readonly object _turn = new();
    private OpenAlAudio? _input;
    private AndroidAudio? _audio;
    private AndroidMidi? _midi;
    private Controller? _app;
    private PhoneApp? _phone;
    private Updates? _updates;
    private SkiaView? _view;
    private SKRect _safe;
    private Intent? _confirmInstall;

    private float Density => Resources!.DisplayMetrics!.Density;
    public string AudioStatus => _audio?.Status ?? "";
    public string AudioDetail => _audio?.Detail ?? "";
    /// <summary>Silences the sound at once, along with what was made in advance.</summary>
    public bool? Wireless => _audio?.Wireless ?? false;

    internal static void Hush() => Current?._audio?.Hush();

    public bool? RunsFreely => ((PowerManager)GetSystemService(PowerService)!).IsIgnoringBatteryOptimizations(PackageName);
    public void AskToRunFreely()
    {
        try { StartActivity(new Intent(Settings.ActionRequestIgnoreBatteryOptimizations, global::Android.Net.Uri.Parse($"package:{PackageName}"))); }
        catch (ActivityNotFoundException) { _app?.Say("In Android's settings, open Apps, Drone Synth, Battery and choose Unrestricted", 15); }
    }

    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        Current = this;
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);
        Window.Attributes!.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;

        Engine = new SynthEngine { Muted = true };
        _midi = new AndroidMidi(this);
        string root = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath;
        _app = new Controller(Engine, new PresetStore(root), _midi, new PermissionAux(this, _input = new OpenAlAudio(Engine, false)));
        _app.RecordingSaved += file => Task.Run(() => PublishRecording(file));
        Engine.Muted = false;
        // Not while someone plays: live input and MIDI keys have to be heard at once, also with the screen off.
        var (app, input) = (_app, _input);
        _audio = new AndroidAudio(Engine, input, () => !Visible && !input.Enabled && (app.LastMidi == 0 || System.Environment.TickCount64 - app.LastMidi > 30_000));

        string version = PackageManager!.GetPackageInfo(PackageName!, (PackageInfoFlags)0)!.VersionName ?? "0.0.0";
        _updates = new Updates(Http, version, Path.Combine(CacheDir!.AbsolutePath, "update"), Install);
        _phone = new PhoneApp(_app, this, _updates);

        _view = new SkiaView(this, Paint);
        _view.Touch += (_, e) => { if (e.Event is { } touch) OnTouch(touch); e.Handled = true; };
        SetContentView(_view);
        Tick();
        if (state is null) TakeShared(Intent);
    }

    // ---- Samples --------------------------------------------------------------------------------------------

    private const int PickRequest = 7;

    /// <summary>Android's own file window. It shows everything, as packs and sounds are often not marked as what they are.</summary>
    public void PickSounds() => RunOnUiThread(() =>
    {
        var ask = new Intent(Intent.ActionOpenDocument);
        ask.AddCategory(Intent.CategoryOpenable);
        ask.SetType("*/*");
        ask.PutExtra(Intent.ExtraAllowMultiple, true);
        if (_app?.Store.Packs().Any() != true) // the first time, where a bought pack will be
            ask.PutExtra(DocumentsContract.ExtraInitialUri, DocumentsContract.BuildDocumentUri("com.android.externalstorage.documents", "primary:Download"));
        try { StartActivityForResult(ask, PickRequest); }
        catch (ActivityNotFoundException) { _app?.Say("This phone has no file window. Share the files to Drone Synth from another app instead", 10); }
    });

    public Sample? Decode(string path) => SoundFiles.Decode(path);

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickRequest || resultCode != Result.Ok || data is null) return;
        var picked = new List<global::Android.Net.Uri>();
        if (data.ClipData is { } many) for (int i = 0; i < many.ItemCount; i++) { if (many.GetItemAt(i)?.Uri is { } uri) picked.Add(uri); }
        else if (data.Data is { } one) picked.Add(one);
        Take(picked);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        TakeShared(intent);
    }

    /// <summary>Sounds shared to the app from another one.</summary>
    private void TakeShared(Intent? intent)
    {
        if (intent?.Action is not (Intent.ActionSend or Intent.ActionSendMultiple)) return;
#pragma warning disable CA1422 // the typed versions need Android 13
        List<global::Android.Net.Uri> given = intent.Action == Intent.ActionSend
            ? intent.GetParcelableExtra(Intent.ExtraStream) is global::Android.Net.Uri one ? [one] : []
            : [.. (intent.GetParcelableArrayListExtra(Intent.ExtraStream) ?? new List<object>()).OfType<global::Android.Net.Uri>()];
#pragma warning restore CA1422
        intent.SetAction(null); // once is enough, also when the window is made again
        Take(given);
    }

    private void Take(List<global::Android.Net.Uri> uris)
    {
        if (uris.Count == 0 || _phone is not { } phone) return;
        _app?.Say("Reading the files…", 30);
        string folder = Path.Combine(CacheDir!.AbsolutePath, "picked", Guid.NewGuid().ToString("N"));
        void Clean()
        {
            try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            global::Android.Util.Log.Info("DroneSynth", $"Samples: {_app?.Store.Samples().Count()} loose, {_app?.Store.Packs().Sum(p => p.Count)} in packs"); // for the automatic check
        }
        Task.Run(() =>
        {
            try { phone.Import([.. uris.Select(u => SoundFiles.Copy(ContentResolver!, u, folder))], Clean); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or Java.Lang.Exception)
            {
                Clean();
                _app?.Say($"Couldn't read the files: {e.Message}", 10);
            }
        });
    }

    private void Paint(SKCanvas canvas, int width, int height)
    {
        lock (_turn)
        {
            float d = Density;
            canvas.Save();
            canvas.Scale(d);
            _phone?.Draw(canvas, width / d, height / d, new(_safe.Left / d, _safe.Top / d, _safe.Right / d, _safe.Bottom / d));
            canvas.Restore();
        }
    }

    private void OnTouch(MotionEvent e)
    {
        lock (_turn)
        {
            if (_phone?.Touch is not { } touch) return;
            float d = Density;
            SKPoint At(int i) => new(e.GetX(i) / d, e.GetY(i) / d);
            int index = e.ActionIndex, finger = e.GetPointerId(index);
            switch (e.ActionMasked)
            {
                case MotionEventActions.Down or MotionEventActions.PointerDown: touch.Down(finger, At(index)); break;
                case MotionEventActions.Up or MotionEventActions.PointerUp: touch.Up(finger, At(index)); break;
                case MotionEventActions.Cancel: touch.CancelAll(); break;
                case MotionEventActions.Move: for (int i = 0; i < e.PointerCount; i++) touch.Move(e.GetPointerId(i), At(i)); break;
            }
        }
        _view?.RequestRender();
    }

    /// <summary>Thirty pictures a second on screen; in the background only timers such as morphing and sleep carry on.</summary>
    private void Tick()
    {
        if (_app is null) return;
        lock (_turn)
        {
            _app.Engine.Listening.Trim = _audio?.Wireless == true ? _app.Settings.HeadphoneDelay * (SynthEngine.SampleRate / 1000) : 0;
            _app.Update();
            var cut = Window!.DecorView.RootWindowInsets?.DisplayCutout;
            _safe = cut is null ? default : new(cut.SafeInsetLeft, cut.SafeInsetTop, cut.SafeInsetRight, cut.SafeInsetBottom);
        }
        if (Visible) _view!.RequestRender();
        _handler.PostDelayed(Tick, Visible ? 33 : 200);
    }

    /// <summary>Asks for text in a window of Android's own. Those may only be opened from the main thread, and a long press is noticed while drawing.</summary>
    public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) => RunOnUiThread(() => ShowQuestion(title, text, done, kind));

    private void ShowQuestion(string title, string text, Action<string> done, TypedText kind)
    {
        if (IsFinishing || IsDestroyed) return;
        var input = new global::Android.Widget.EditText(this) { Text = text };
        input.SetSingleLine(true);
        // Only which keyboard shows, not what it may type.
        if (kind == TypedText.Number) input.SetRawInputType(InputTypes.ClassNumber | InputTypes.NumberFlagDecimal | InputTypes.NumberFlagSigned);
        if (kind == TypedText.Ratio) input.SetRawInputType(InputTypes.ClassPhone);
        input.SelectAll();
        var dialog = new AlertDialog.Builder(this).SetTitle(title)!.SetView(input)!
            .SetPositiveButton(kind == TypedText.Words ? "Save" : "Set", (_, _) => { lock (_turn) done(input.Text ?? ""); })!
            .SetNegativeButton("Cancel", (_, _) => { })!.Create()!;
        dialog.DismissEvent += (_, _) => HideSystemBars();
        dialog.Window!.SetSoftInputMode(SoftInput.StateVisible);
        dialog.Show();
        input.RequestFocus();
    }

    // ---- Updates --------------------------------------------------------------------------------------------

    /// <summary>Hands a downloaded APK to Android, which checks the signature and asks the user.</summary>
    private void Install(string apk)
    {
        try
        {
            var installer = PackageManager!.PackageInstaller;
            var options = new PackageInstaller.SessionParams(PackageInstallMode.FullInstall);
            options.SetAppPackageName(PackageName);
            int id = installer.CreateSession(options);
            using var session = installer.OpenSession(id);
            using (var to = session.OpenWrite("app", 0, new FileInfo(apk).Length))
            {
                using (var from = File.OpenRead(apk)) from.CopyTo(to);
                session.Fsync(to);
            }
            File.Delete(apk);
            var flags = PendingIntentFlags.UpdateCurrent | (OperatingSystem.IsAndroidVersionAtLeast(31) ? PendingIntentFlags.Mutable : 0); // Android adds its answer
            var reply = PendingIntent.GetBroadcast(this, 2, new Intent(this, typeof(InstallReply)), flags)!;
            session.Commit(reply.IntentSender);
        }
        catch (Exception e) when (e is Java.Lang.Exception or IOException or UnauthorizedAccessException) { _updates?.Fail($"Couldn't start the installer: {e.Message}"); }
    }

    internal void OnInstallReply(Intent reply)
    {
        var status = (PackageInstallStatus)reply.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure);
        string detail = reply.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? "";
        if (status == PackageInstallStatus.PendingUserAction)
        {
#pragma warning disable CA1422 // the typed version needs Android 13
            _confirmInstall = reply.GetParcelableExtra(Intent.ExtraIntent) as Intent;
#pragma warning restore CA1422
            if (Visible) ConfirmInstall();
        }
        else if (status == PackageInstallStatus.FailureAborted) _updates?.Cancelled();
        else if (status == PackageInstallStatus.FailureConflict || detail.Contains("signature", StringComparison.OrdinalIgnoreCase))
            _updates?.Fail("The copy on this phone was signed with a different key. Uninstall it once, then install the new version from GitHub");
        else if (status != PackageInstallStatus.Success) _updates?.Fail($"Android didn't install it: {(detail.Length > 0 ? detail : status.ToString())}");
    }

    private void ConfirmInstall()
    {
        if (_confirmInstall is not { } ask) return;
        _confirmInstall = null;
        StartActivity(ask);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == AndroidMidi.PermissionRequest && grantResults.Length > 0) _midi?.OnPermission(grantResults.All(g => g == Permission.Granted));
    }

    // ---- Life cycle -----------------------------------------------------------------------------------------

    protected override void OnResume()
    {
        base.OnResume();
        Visible = true;
        _audio?.Wake();
        _view?.OnResume();
        HideSystemBars();
        StartForegroundService(new Intent(this, typeof(PlaybackService)));
        ConfirmInstall();
    }

    protected override void OnPause()
    {
        Visible = false;
        _audio?.Wake();
        _view?.OnPause();
        lock (_turn) { _phone?.Touch.CancelAll(); _app?.SaveSession(); }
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

    /// <summary>Back closes what is open, and otherwise leaves the drones playing, like Home. Swiping the app away stops it.</summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e?.KeyCode != Keycode.Back) return base.DispatchKeyEvent(e);
        if (e.Action != KeyEventActions.Up) return true;
        bool closed;
        lock (_turn) closed = _phone?.Back() == true;
        if (!closed) MoveTaskToBack(true);
        return true;
    }

    protected override void OnDestroy()
    {
        _handler.RemoveCallbacksAndMessages(null);
        lock (_turn)
        {
            _phone = null;
            _app?.Dispose();
            _app = null;
        }
        _audio?.Dispose();
        _input?.Dispose();
        _midi?.Dispose();
        StopService(new Intent(this, typeof(PlaybackService)));
        if (Current == this) Current = null;
        base.OnDestroy();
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
                return "Allow the microphone, then tap it again";
            }
            return inner.SetEnabled(on);
        }
    }
}

/// <summary>Hears from Android how an update went.</summary>
[BroadcastReceiver(Exported = false)]
public class InstallReply : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent) { if (intent is not null) MainActivity.Current?.OnInstallReply(intent); }
}
