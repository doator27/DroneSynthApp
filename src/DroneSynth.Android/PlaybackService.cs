using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.OS;

namespace DroneSynth.Android;

/// <summary>
/// Keeps the drones playing with the screen off or another app in front. Mutes for calls and other players, and when
/// headphones are unplugged. Ends itself once the sound is muted and the app isn't on screen.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
public class PlaybackService : Service, AudioManager.IOnAudioFocusChangeListener
{
    private const string Channel = "playback", StopAction = "stop";
    private readonly Handler _handler = new(Looper.MainLooper!);
    private PowerManager.WakeLock? _awake;
    private AudioFocusRequestClass? _focus;
    private NoisyReceiver? _noisy;
    private bool _mutedByFocus, _started;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        var channel = new NotificationChannel(Channel, "Playing", NotificationImportance.Low);
        ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);
        var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(MainActivity)), PendingIntentFlags.Immutable);
        var stop = PendingIntent.GetService(this, 1, new Intent(this, typeof(PlaybackService)).SetAction(StopAction), PendingIntentFlags.Immutable);
        var notification = new Notification.Builder(this, Channel)
            .SetContentTitle("Drone Synth is playing")!
            .SetSmallIcon(Resource.Drawable.icon)!
            .SetContentIntent(open)!
            .AddAction(new Notification.Action.Builder(null, "Mute", stop).Build())!
            .SetOngoing(true)!.Build()!;
        StartForeground(1, notification, ForegroundService.TypeMediaPlayback);

        if (intent?.Action == StopAction || MainActivity.Engine is null) { Finish(); return StartCommandResult.NotSticky; }
        if (!_started)
        {
            _started = true;
            _awake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "DroneSynth:play");
            _awake!.Acquire();
            _noisy = new NoisyReceiver();
            RegisterReceiver(_noisy, new IntentFilter(AudioManager.ActionAudioBecomingNoisy));
            _focus = new AudioFocusRequestClass.Builder(AudioFocus.Gain).SetOnAudioFocusChangeListener(this)!.Build();
            ((AudioManager)GetSystemService(AudioService)!).RequestAudioFocus(_focus!);
            _handler.PostDelayed(Check, 5000);
        }
        return StartCommandResult.NotSticky;
    }

    /// <summary>Lets the phone sleep once there is nothing to hear.</summary>
    private void Check()
    {
        if (!_started) return;
        if (MainActivity.Engine is not { Muted: false } && !MainActivity.Visible && !_mutedByFocus) Finish();
        else _handler.PostDelayed(Check, 5000);
    }

    public void OnAudioFocusChange(AudioFocus change)
    {
        if (MainActivity.Engine is not { } engine) return;
        if (change is AudioFocus.Loss or AudioFocus.LossTransient)
        {
            if (!engine.Muted) _mutedByFocus = change == AudioFocus.LossTransient;
            engine.Muted = true;
            MainActivity.Hush();
        }
        else if (change == AudioFocus.Gain && _mutedByFocus) { _mutedByFocus = false; engine.Muted = false; }
    }

    private void Finish()
    {
        if (MainActivity.Engine is { } engine) engine.Muted = true;
        MainActivity.Hush();
        StopForeground(StopForegroundFlags.Remove);
        StopSelf();
    }

    public override void OnTaskRemoved(Intent? rootIntent) => Finish();

    public override void OnDestroy()
    {
        if (_started)
        {
            _started = false;
            UnregisterReceiver(_noisy);
            ((AudioManager)GetSystemService(AudioService)!).AbandonAudioFocusRequest(_focus!);
            _awake!.Release();
        }
        base.OnDestroy();
    }

    private sealed class NoisyReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (MainActivity.Engine is { } engine) engine.Muted = true;
            MainActivity.Hush();
        }
    }
}
