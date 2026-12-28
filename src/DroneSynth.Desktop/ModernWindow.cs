using System.Diagnostics;
using System.Runtime.InteropServices;
using DroneSynth.Core;
using DroneSynth.Phone;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using SkiaSharp;
using Key = DroneSynth.Phone.Key;

namespace DroneSynth.Desktop;

/// <summary>The same interface as the phone, in a window, with a mouse and keyboard.</summary>
internal sealed class ModernWindow : Game, IPhoneHost
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly Controller _app;
    private readonly Func<string> _status;
    private readonly bool _software;
    private readonly PhoneApp _ui;

    // Drawing goes straight to the window through the graphics card, or into a picture where that doesn't work.
    private GRContext? _card;
    private GRBackendRenderTarget? _target;
    private SKSurface? _surface;
    private SKBitmap? _picture;
    private Texture2D? _texture;
    private SpriteBatch? _sprites;
    private int _width, _height;

    private Clicks? _clicks;
    private bool _left, _right;
    private int _wheel, _wheelAcross;
    private readonly HashSet<Keys> _down = [];
    private MouseCursor _cursor = MouseCursor.Arrow;

    /// <summary>The user asked for the text-mode panel instead.</summary>
    public bool WantsClassic { get; private set; }

    public ModernWindow(Controller app, Func<string> status, bool software)
    {
        (_app, _status, _software) = (app, status, software);
        Theme.Regular = Face("Inter-Regular");
        Theme.Bold = Face("Inter-SemiBold");
        if (OperatingSystem.IsWindows()) SharpText();
        _graphics = new GraphicsDeviceManager(this) { PreferredDepthStencilFormat = DepthFormat.Depth24Stencil8, SynchronizeWithVerticalRetrace = true, HardwareModeSwitch = false };
        var screen = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
        int h = Math.Clamp((int)(screen.Height * 0.78f), 480, 2000);
        (_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight) = (Math.Min((int)(h * 1.6f), Math.Max(640, (int)(screen.Width * 0.94f))), h);
        IsMouseVisible = true;
        Window.Title = "Drone Synth";
        Window.AllowUserResizing = true;
        Window.KeyDown += (_, e) => OnKey(e.Key);
        Window.KeyUp += (_, e) => { _down.Remove(e.Key); if (NoteKeys.Of(e.Key) is >= 0 and var n) _ui!.NoteKey(n, false); };
        Window.TextInput += (_, e) => _ui!.Type(e.Character);
        Window.FileDrop += (_, e) => AddSamples(e.Files);
        _ui = new PhoneApp(app, this);
    }

    private static SKTypeface Face(string name)
    {
        using var file = typeof(ModernWindow).Assembly.GetManifestResourceStream(name)!;
        return SKTypeface.FromStream(file);
    }

    // ---- What the interface asks for ------------------------------------------------------------------------

    public string AudioStatus => _status();
    public bool Computer => true;
    public void AskText(string title, string text, Action<string> done, TypedText kind = TypedText.Words) => _ui.Ask(title, text, done);
    public void ToggleFullScreen() => _graphics.ToggleFullScreen();
    public void ShowClassicPanel() { WantsClassic = true; Exit(); }
    public void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_app.Store.SamplesFolder);
            Process.Start(new ProcessStartInfo(_app.Store.Root) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or PlatformNotSupportedException) { _app.Say($"Your files are in {_app.Store.Root}", 15); }
    }

    /// <summary>WAV files dropped on the window become samples.</summary>
    private void AddSamples(string[] files)
    {
        int added = 0;
        _app.Try("add the sample", () =>
        {
            Directory.CreateDirectory(_app.Store.SamplesFolder);
            foreach (string f in files.Where(f => f.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)))
            {
                string to = Path.Combine(_app.Store.SamplesFolder, Path.GetFileName(f));
                if (File.Exists(to)) continue;
                File.Copy(f, to);
                added++;
            }
            _app.Say(added > 0 ? $"Added {added} sample{(added > 1 ? "s" : "")}. Load them on the Samples page" : "Drop WAV files that aren't in your samples yet");
        });
    }

    // ---- Drawing --------------------------------------------------------------------------------------------

    /// <summary>How many pixels one unit of the interface takes. It grows with the window, and never gets too small to read.</summary>
    private float Scale
    {
        get
        {
            float w = _width, h = _height, least = OperatingSystem.IsWindows() ? WindowsDpi() / 96f : 1f;
            float fits = w > h ? Math.Min(h / 600, w / 900) : Math.Min(w / 430, h / 860);
            least = Math.Min(least, w > h ? Math.Min(h / 360, w / 640) : Math.Min(w / 360, h / 640));
            return Math.Max(0.2f, Math.Min(Math.Max(fits, least) * _app.Settings.Zoom, w > h ? Math.Min(h / 360, w / 640) : Math.Min(w / 360, h / 640)));
        }
    }

    protected override void LoadContent()
    {
        _clicks = Clicks.Create();
        if (_software) return;
        // Linux makes up an address for functions it doesn't have, such as EGL's, and calling one crashes.
        var gl = OperatingSystem.IsWindows() ? GRGlInterface.Create() : GRGlInterface.CreateOpenGl(name => name.StartsWith("gl", StringComparison.Ordinal) ? glXGetProcAddressARB(name) : 0);
        if (gl is not null) _card = GRContext.CreateGl(gl);
    }

    /// <summary>Somewhere to draw, the size of the window.</summary>
    private SKCanvas Canvas()
    {
        int w = GraphicsDevice.PresentationParameters.BackBufferWidth, h = GraphicsDevice.PresentationParameters.BackBufferHeight;
        if (_surface is null || w != _width || h != _height)
        {
            FreeSurface();
            (_width, _height) = (w, h);
            if (_card is not null)
            {
                _target = new(w, h, 0, 8, new GRGlFramebufferInfo(0, 0x8058)); // the window itself, RGBA8
                _surface = SKSurface.Create(_card, _target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
                if (_surface is null) { _card.Dispose(); _card = null; }
            }
            if (_surface is null)
            {
                _picture = new(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul));
                _surface = SKSurface.Create(_picture.Info, _picture.GetPixels(), _picture.RowBytes);
                _texture = new(GraphicsDevice, w, h);
                _sprites ??= new(GraphicsDevice);
            }
        }
        return _surface.Canvas;
    }

    private void FreeSurface()
    {
        _surface?.Dispose(); _target?.Dispose(); _picture?.Dispose(); _texture?.Dispose();
        (_surface, _target, _picture, _texture) = (null, null, null, null);
    }

    /// <summary>For checking what this computer allows.</summary>
    public string Details => $"Drawn by the {(_card is null ? "processor" : "graphics card")}. Clicks from {(_clicks is null ? "MonoGame" : "SDL")}";

    protected override void Draw(GameTime time)
    {
        _card?.ResetContext();
        var canvas = Canvas();
        float s = Scale;
        canvas.Save();
        canvas.Scale(s);
        _ui.Draw(canvas, _width / s, _height / s, default);
        canvas.Restore();
        if (_card is not null) { canvas.Flush(); _card.Flush(); }
        else if (_picture is not null)
        {
            unsafe { _texture!.SetData(new Span<byte>((void*)_picture.GetPixels(), _picture.ByteCount).ToArray()); }
            _sprites!.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.PointClamp);
            _sprites.Draw(_texture, Microsoft.Xna.Framework.Vector2.Zero, Color.White);
            _sprites.End();
        }
        base.Draw(time);
    }

    // ---- Mouse and keys -------------------------------------------------------------------------------------

    protected override void Update(GameTime time)
    {
        _app.Update();
        var m = Mouse.GetState();
        if (_width > 0)
        {
            float s = Scale;
            var at = new SKPoint(m.X / s, m.Y / s);
            bool inside = IsActive && m.X >= 0 && m.Y >= 0 && m.X < _width && m.Y < _height;
            bool left = m.LeftButton == ButtonState.Pressed, right = m.RightButton == ButtonState.Pressed;
            if (_clicks is null)
            {
                if (left != _left) Click(new(1, left, m.X, m.Y), s);
                if (right != _right) Click(new(3, right, m.X, m.Y), s);
                _right = right;
            }
            else while (_clicks.Next(out var c))
            {
                Click(c, s);
                if (c.Button == 1 && !c.Down) break; // whatever it did is drawn before the next click lands
            }
            if (_left) _ui.Touch.Move(0, at);
            bool shift = _down.Contains(Keys.LeftShift) || _down.Contains(Keys.RightShift);
            float up = (m.ScrollWheelValue - _wheel) / 120f, across = (m.HorizontalScrollWheelValue - _wheelAcross) / 120f;
            if (inside && up != 0) _ui.Wheel(at, up, shift);
            if (inside && across != 0) _ui.Wheel(at, -across, true);
            (_wheel, _wheelAcross) = (m.ScrollWheelValue, m.HorizontalScrollWheelValue);
            var cursor = inside && !left && _ui.Clickable(at) ? MouseCursor.Hand : MouseCursor.Arrow;
            if (cursor != _cursor) Mouse.SetCursor(_cursor = cursor);
        }
        base.Update(time);
    }

    private void Click(Clicks.Click c, float scale)
    {
        var at = new SKPoint(c.X / scale, c.Y / scale);
        if (c.Button == 3 && c.Down) _ui.SecondClick(at);
        if (c.Button != 1 || c.Down == _left) return;
        _left = c.Down;
        if (c.Down) { _ui.Touch.Down(0, at); return; }
        _ui.Touch.Move(0, at);
        _ui.Touch.Up(0, at);
    }

    protected override void OnDeactivated(object sender, EventArgs args)
    {
        // Key releases go to another window from now on.
        _down.Clear();
        _ui?.ReleaseKeys();
        _ui?.Touch.CancelAll();
        _left = false;
        base.OnDeactivated(sender, args);
    }

    private void OnKey(Keys k)
    {
        bool again = !_down.Add(k); // held down, so it repeats
        bool ctrl = _down.Contains(Keys.LeftControl) || _down.Contains(Keys.RightControl), shift = _down.Contains(Keys.LeftShift) || _down.Contains(Keys.RightShift);
        Key? repeating = k switch
        {
            Keys.Left => Key.Left, Keys.Right => Key.Right, Keys.Up => Key.Up, Keys.Down => Key.Down, Keys.Back => Key.Backspace,
            Keys.OemPlus or Keys.Add when !ctrl => Key.More, Keys.OemMinus or Keys.Subtract when !ctrl => Key.Less,
            Keys.PageUp => Key.MuchMore, Keys.PageDown => Key.MuchLess, _ => null,
        };
        if (repeating is { } r) { _ui.Press(r); return; }
        if (again) return;
        if (ctrl)
        {
            switch (k)
            {
                case Keys.Q: Exit(); break;
                case Keys.L: ShowClassicPanel(); break;
                case Keys.Z: _ui.Press(Key.Undo); break;
                case Keys.S: _ui.Press(Key.Save); break;
                case Keys.Tab: _ui.Press(shift ? Key.LastPage : Key.NextPage); break;
                case Keys.OemPlus or Keys.Add: Zoom(1.1f); break;
                case Keys.OemMinus or Keys.Subtract: Zoom(1 / 1.1f); break;
                case Keys.D0: Zoom(0); break;
                case >= Keys.D1 and <= Keys.D8: _ui.Page(k - Keys.D1); break;
            }
            return;
        }
        if (NoteKeys.Of(k) is >= 0 and var note) { _ui.NoteKey(note, true); return; }
        if (k == Keys.F11) { ToggleFullScreen(); return; }
        Key? key = k switch
        {
            Keys.Enter => Key.Enter, Keys.Escape => Key.Escape, Keys.Delete => Key.Delete, Keys.Tab => shift ? Key.LastTab : Key.NextTab, Keys.Space => Key.Play,
            Keys.OemOpenBrackets => Key.OctaveDown, Keys.OemCloseBrackets => Key.OctaveUp,
            Keys.F1 => Key.Help, Keys.F2 => Key.Presets, Keys.F3 => Key.Save, Keys.F4 => Key.Random, Keys.F5 => Key.Record, Keys.F7 => Key.Link, Keys.F9 => Key.Live,
            Keys.F10 => Key.Visualizer, Keys.F12 => Key.Mute, _ => null,
        };
        if (key is { } press) _ui.Press(press);
    }

    private void Zoom(float by) => _app.Settings.Zoom = by == 0 ? 1 : Math.Clamp(_app.Settings.Zoom * by, 0.6f, 2f);

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _clicks?.Dispose(); FreeSurface(); _card?.Dispose(); _sprites?.Dispose(); }
        base.Dispose(disposing);
    }

    // ---- System ---------------------------------------------------------------------------------------------

    /// <summary>Tells Windows not to stretch the window on screens set to more than 100%, which would blur it.</summary>
    private static void SharpText()
    {
        try { SetProcessDpiAwarenessContext(-4); } catch (EntryPointNotFoundException) { }
    }
    private static float WindowsDpi()
    {
        try { return GetDpiForSystem(); } catch (EntryPointNotFoundException) { return 96; }
    }

    [DllImport("user32")] private static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32")] private static extern uint GetDpiForSystem();
    [DllImport("libGL.so.1")] private static extern nint glXGetProcAddressARB(string name);
}

/// <summary>Letter keys laid out like a piano: Z row low, Q row an octave up, black keys on the row above each.</summary>
internal static class NoteKeys
{
    private static readonly Keys[] Order =
    [
        Keys.Z, Keys.S, Keys.X, Keys.D, Keys.C, Keys.V, Keys.G, Keys.B, Keys.H, Keys.N, Keys.J, Keys.M,
        Keys.Q, Keys.D2, Keys.W, Keys.D3, Keys.E, Keys.R, Keys.D5, Keys.T, Keys.D6, Keys.Y, Keys.D7, Keys.U, Keys.I, Keys.D9, Keys.O, Keys.D0, Keys.P,
    ];
    /// <summary>Semitones above the lowest key, or -1.</summary>
    public static int Of(Keys k) => Array.IndexOf(Order, k);
}
