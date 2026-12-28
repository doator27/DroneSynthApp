using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace DroneSynth.Desktop;

/// <summary>
/// Every press and release of the mouse buttons, straight from SDL. MonoGame only tells how the buttons are once per picture,
/// so a quick tap on a touchpad could come and go unseen.
/// </summary>
internal sealed unsafe class Clicks : IDisposable
{
    public readonly record struct Click(int Button, bool Down, int X, int Y);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Watch(nint user, byte* e);
    private readonly Watch _watch;
    private readonly nint _remove;
    private readonly ConcurrentQueue<Click> _all = new();

    /// <summary>Null when SDL can't be reached; the caller then has to ask MonoGame. Call once the window exists.</summary>
    public static Clicks? Create()
    {
        // The copy MonoGame has loaded, which the system finds again by its name.
        string name = OperatingSystem.IsWindows() ? "SDL2.dll" : "libSDL2-2.0.so.0";
        return NativeLibrary.TryLoad(name, out nint sdl) && NativeLibrary.TryGetExport(sdl, "SDL_AddEventWatch", out nint add) && NativeLibrary.TryGetExport(sdl, "SDL_DelEventWatch", out nint remove)
            && NativeLibrary.TryGetExport(sdl, "SDL_WasInit", out nint ready) && ((delegate* unmanaged[Cdecl]<uint, uint>)ready)(0x20) != 0 ? new(add, remove) : null;
    }

    private Clicks(nint add, nint remove)
    {
        _remove = remove;
        _watch = (_, e) =>
        {
            uint type = *(uint*)e;
            if (type is 0x401 or 0x402) _all.Enqueue(new(e[16], type == 0x401, *(int*)(e + 20), *(int*)(e + 24)));
            return 0;
        };
        ((delegate* unmanaged[Cdecl]<nint, nint, void>)add)(Marshal.GetFunctionPointerForDelegate(_watch), 0);
    }

    public bool Next(out Click c) => _all.TryDequeue(out c);

    public void Dispose()
    {
        ((delegate* unmanaged[Cdecl]<nint, nint, void>)_remove)(Marshal.GetFunctionPointerForDelegate(_watch), 0);
        GC.KeepAlive(_watch);
    }
}
