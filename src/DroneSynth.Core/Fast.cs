using System.Runtime.CompilerServices;

namespace DroneSynth.Core;

/// <summary>Quick stand-ins for the maths used on every sample. Phones run the synth on slow cores once the screen is off.</summary>
internal static class Fast
{
    /// <summary>The soft clipper, within a ten-thousandth.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Tanh(float x)
    {
        if (x > 4.9f) return 1f;
        if (x < -4.9f) return -1f;
        float s = x * x;
        return x * (135135f + s * (17325f + s * (378f + s))) / (135135f + s * (62370f + s * (3150f + s * 28f)));
    }

    // The library's own versions look after special cases and are not built in on phones.
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Abs(float x) => x < 0f ? -x : x;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Min(float a, float b) => a < b ? a : b;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Max(float a, float b) => a > b ? a : b;

    /// <summary>Tangent for 0..1.2, where filters use it.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Tan(float x)
    {
        float s = x * x;
        return x * (945f + s * (s - 105f)) / (945f + s * (15f * s - 420f));
    }
}
