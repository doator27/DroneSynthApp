using Android.Content;
using Android.Opengl;
using Javax.Microedition.Khronos.Opengles;
using SkiaSharp;
using EGLConfig = Javax.Microedition.Khronos.Egl.EGLConfig;

namespace DroneSynth.Android;

/// <summary>
/// Draws with SkiaSharp on the graphics chip. Android discards everything on the chip while the app is in the background;
/// this view then drops what it had without touching it and starts afresh.
/// </summary>
public sealed class SkiaView : GLSurfaceView, GLSurfaceView.IRenderer
{
    private readonly Action<SKCanvas, int, int> _paint;
    private GRContext? _context;
    private GRBackendRenderTarget? _target;
    private SKSurface? _surface;
    private int _width, _height;

    public SkiaView(Context context, Action<SKCanvas, int, int> paint) : base(context)
    {
        _paint = paint;
        SetEGLContextClientVersion(2);
        SetEGLConfigChooser(8, 8, 8, 8, 0, 8); // Skia needs the stencil
        SetRenderer(this);
        RenderMode = Rendermode.WhenDirty;
    }

    public void OnSurfaceCreated(IGL10? gl, EGLConfig? config)
    {
        // A new graphics context: whatever belonged to the old one is already gone.
        _context?.AbandonContext();
        DropSurface();
        _context?.Dispose();
        using var api = GRGlInterface.Create();
        _context = GRContext.CreateGl(api);
    }

    public void OnSurfaceChanged(IGL10? gl, int width, int height)
    {
        GLES20.GlViewport(0, 0, width, height);
        (_width, _height) = (width, height);
        DropSurface();
    }

    public void OnDrawFrame(IGL10? gl)
    {
        if (_context is null || _width <= 0 || _height <= 0) return;
        if (_surface is null)
        {
            var found = new int[3];
            GLES20.GlGetIntegerv(GLES20.GlFramebufferBinding, found, 0);
            GLES20.GlGetIntegerv(GLES20.GlStencilBits, found, 1);
            GLES20.GlGetIntegerv(GLES20.GlSamples, found, 2);
            int samples = Math.Min(found[2], _context.GetMaxSurfaceSampleCount(SKColorType.Rgba8888));
            _target = new GRBackendRenderTarget(_width, _height, samples, found[1], new GRGlFramebufferInfo((uint)found[0], SKColorType.Rgba8888.ToGlSizedFormat()));
            _surface = SKSurface.Create(_context, _target, GRSurfaceOrigin.BottomLeft, SKColorType.Rgba8888);
            if (_surface is null) { DropSurface(); return; } // tried again on the next frame
        }
        _paint(_surface.Canvas, _width, _height);
        _context.Flush();
    }

    private void DropSurface()
    {
        _surface?.Dispose();
        _target?.Dispose();
        (_surface, _target) = (null, null);
    }
}
