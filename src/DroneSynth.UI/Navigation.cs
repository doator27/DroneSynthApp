namespace DroneSynth.UI;

/// <summary>Picks the next control for the arrow keys.</summary>
public static class Navigation
{
    /// <summary>
    /// Nearest widget in the given direction, or null at the edge. Widgets overlapping the current row (or column)
    /// win over ones that need a sideways step.
    /// </summary>
    public static Widget? Next(IReadOnlyList<Widget> all, Widget from, int dx, int dy)
    {
        Widget? best = null;
        float bestScore = float.MaxValue;
        var a = from.Area;
        foreach (var w in all)
        {
            if (w == from) continue;
            var b = w.Area;
            float ahead = dx != 0
                ? dx > 0 ? b.X - a.MaxExtentX : a.X - b.MaxExtentX
                : dy > 0 ? b.Y - a.MaxExtentY : a.Y - b.MaxExtentY;
            if (ahead <= 0) continue;
            float gap = dx != 0
                ? Math.Max(0, Math.Max(b.Y - a.MaxExtentY, a.Y - b.MaxExtentY)) * 2 // rows are twice as tall as columns
                : Math.Max(0, Math.Max(b.X - a.MaxExtentX, a.X - b.MaxExtentX));
            float centre = dx != 0 ? Math.Abs(b.Center.Y - a.Center.Y) * 0.2f : Math.Abs(b.Center.X - a.Center.X) * 0.1f;
            float score = (dx != 0 ? ahead : ahead * 2) + gap * 4 + centre;
            if (score < bestScore) (best, bestScore) = (w, score);
        }
        return best;
    }
}
