// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Reika.Settings.Files;

/// <summary>A mode of a monitor: its size in pixels and refresh rate (mHz).</summary>
sealed record DisplayMode(int Width, int Height, int Refresh, bool Preferred)
{
    /// <summary>The refresh rate in Hz, as people know it: 59.95, 120.</summary>
    public double Hertz => Refresh / 1000.0;

    public bool SameAs(DisplayMode other) => (Width, Height, Refresh) == (other.Width, other.Height, other.Refresh);
}

/// <summary>When a monitor may vary its refresh rate (the compositor's <c>vrr</c>).</summary>
enum VrrPolicy
{
    Off,
    On,
    /// <summary>While a fullscreen window is on top (games, video).</summary>
    Fullscreen,
}

/// <summary>Settings of a display, as bits (<c>reika_display_head_v1.setting</c>).</summary>
[Flags]
enum DisplaySetting
{
    None = 0,
    Enabled = 1,
    Mode = 2,
    Scale = 4,
    Position = 8,
    Vrr = 16,
    BitDepth = 32,
    Primary = 64,
}

/// <summary>
/// A connected monitor and its settings, as the compositor tells them, or as
/// the page would change them. Positions and sizes are in the layout's
/// logical pixels.
/// </summary>
sealed record Display
{
    /// <summary>The connector, as DP-1: what tells displays apart.</summary>
    public required string Name { get; init; }
    public string Make { get; init; } = "";
    public string Model { get; init; } = "";
    public string Serial { get; init; } = "";
    /// <summary>Millimeters, 0 when unknown.</summary>
    public int WidthMm { get; init; }
    public int HeightMm { get; init; }
    public IReadOnlyList<DisplayMode> Modes { get; init; } = [];
    public bool Enabled { get; init; }
    /// <summary>The mode in use, or the one it gets when it is turned on.</summary>
    public DisplayMode? Mode { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public double Scale { get; init; } = 1;
    public VrrPolicy Vrr { get; init; }
    public bool VrrCapable { get; init; }
    public int BitDepth { get; init; } = 8;
    public bool Primary { get; init; }
    /// <summary>What the compositor's <c>config.toml</c> fixes.</summary>
    public DisplaySetting Fixed { get; init; }

    /// <summary>"Make Model", or the connector when the monitor says neither.</summary>
    public string Title
    {
        get
        {
            var name = $"{Make} {Model}".Trim();
            return name.Length == 0 || Model == "Unknown" ? Name : name;
        }
    }

    /// <summary>The diagonal in inches, if the monitor says its size.</summary>
    public double? Inches => WidthMm > 0 && HeightMm > 0 ? Math.Sqrt(WidthMm * WidthMm + HeightMm * HeightMm) / 25.4 : null;

    /// <summary>Its size in the layout: rounded up, as the compositor does, so neighbors touch.</summary>
    public (int Width, int Height) Size => Mode is { } m ? ((int)Math.Ceiling(m.Width / Scale), (int)Math.Ceiling(m.Height / Scale)) : (0, 0);

    public bool IsFixed(DisplaySetting setting) => (Fixed & setting) != 0;

    /// <summary>Whether two states of it would be applied the same way.</summary>
    public bool SameSettings(Display other) =>
        Enabled == other.Enabled && (!Enabled || (Mode is { } m && other.Mode is { } o && m.SameAs(o)
            && X == other.X && Y == other.Y && Math.Abs(Scale - other.Scale) < 1e-6
            && Vrr == other.Vrr && BitDepth == other.BitDepth))
        && Primary == other.Primary;
}

/// <summary>The arithmetic of arranging displays: what the page shows and changes before Apply.</summary>
static class DisplayLayout
{
    /// <summary>Screens touch along at least this much of their edges (or all of the shorter one).</summary>
    public const int MinimumOverlap = 160;

    /// <summary>The scales offered; another one in use is offered too.</summary>
    public static readonly double[] Scales = [1, 1.25, 1.5, 1.75, 2];

    /// <summary>To the 1/120 steps the compositor uses.</summary>
    public static double RoundScale(double scale) => Math.Round(scale * 120) / 120;

    /// <summary>Whether the layouts would be applied the same way.</summary>
    public static bool Same(IReadOnlyList<Display> a, IReadOnlyList<Display> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Name == p.Second.Name && p.First.SameSettings(p.Second));

    /// <summary>
    /// The mode a monitor uses when it is turned on: the one it had, else its
    /// preferred one, else its largest at the highest rate.
    /// </summary>
    public static DisplayMode? DefaultMode(Display display) =>
        display.Mode ?? display.Modes.FirstOrDefault(m => m.Preferred)
        ?? display.Modes.OrderByDescending(m => m.Width * m.Height).ThenByDescending(m => m.Refresh).FirstOrDefault();

    /// <summary>The refresh rates for a size, highest first.</summary>
    public static IReadOnlyList<DisplayMode> Rates(Display display, int width, int height) =>
        display.Modes.Where(m => m.Width == width && m.Height == height).OrderByDescending(m => m.Refresh).ToList();

    /// <summary>The sizes, largest first.</summary>
    public static IReadOnlyList<(int Width, int Height)> Sizes(Display display) =>
        display.Modes.Select(m => (m.Width, m.Height)).Distinct().OrderByDescending(s => s.Width * s.Height).ThenByDescending(s => s.Width).ToList();

    /// <summary>
    /// Replaces one display's settings. When its size changes, the displays
    /// right of it and below it move with its edges, so none is cut off or
    /// overlaps (the compositor does the same for programs that do not).
    /// </summary>
    public static IReadOnlyList<Display> With(IReadOnlyList<Display> layout, Display changed)
    {
        var old = layout.Single(d => d.Name == changed.Name);
        var list = layout.Select(d => d.Name == changed.Name ? changed : d).ToList();
        if (old.Enabled && changed.Enabled && (old.X, old.Y) == (changed.X, changed.Y))
        {
            var (ow, oh) = old.Size;
            var (nw, nh) = changed.Size;
            for (var i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (!d.Enabled || d.Name == changed.Name || d.IsFixed(DisplaySetting.Position))
                    continue;
                var dx = d.X >= old.X + ow ? nw - ow : 0;
                var dy = d.Y >= old.Y + oh ? nh - oh : 0;
                if (dx != 0 || dy != 0)
                    list[i] = d with { X = d.X + dx, Y = d.Y + dy };
            }
        }
        return list;
    }

    /// <summary>
    /// Turns a display on or off. One turned on goes right of the others,
    /// at the top; the others close the gap one turned off leaves.
    /// </summary>
    public static IReadOnlyList<Display> Turn(IReadOnlyList<Display> layout, string name, bool on)
    {
        var display = layout.Single(d => d.Name == name);
        if (display.Enabled == on)
            return layout;
        if (on)
        {
            var mode = DefaultMode(display);
            var others = layout.Where(d => d.Enabled && d.Name != name).ToList();
            var right = others.Count == 0 ? 0 : others.Max(d => d.X + d.Size.Width);
            var top = others.Count == 0 ? 0 : others.Min(d => d.Y);
            return Normalized(layout.Select(d => d.Name == name ? d with { Enabled = true, Mode = mode, X = right, Y = top } : d).ToList());
        }
        var list = layout.Select(d => d.Name == name ? d with { Enabled = false, Primary = false } : d).ToList();
        // Close the gap: what was right of it moves left by its width, if that frees nothing else.
        var width = display.Size.Width;
        for (var i = 0; i < list.Count; i++)
        {
            var d = list[i];
            if (d.Enabled && d.X >= display.X + width && !d.IsFixed(DisplaySetting.Position))
                list[i] = d with { X = d.X - width };
        }
        return Normalized(Touching(list));
    }

    /// <summary>
    /// Where a display dropped at (<paramref name="x"/>, <paramref name="y"/>)
    /// goes: against the nearest edge of another display, overlapping it by
    /// <see cref="MinimumOverlap"/> at least, and overlapping no display.
    /// The layout then starts at 0, 0.
    /// </summary>
    public static IReadOnlyList<Display> Drop(IReadOnlyList<Display> layout, string name, int x, int y)
    {
        var moved = layout.Single(d => d.Name == name);
        var others = layout.Where(d => d.Enabled && d.Name != name).ToList();
        if (others.Count == 0)
            return Normalized(layout.Select(d => d.Name == name ? d with { X = 0, Y = 0 } : d).ToList());
        var (w, h) = moved.Size;
        (int X, int Y)? best = null;
        var bestDistance = double.MaxValue;
        foreach (var o in others)
        {
            var (ow, oh) = o.Size;
            // How far a side may slide along the other's edge.
            var overlapX = Math.Min(MinimumOverlap, Math.Min(w, ow));
            var overlapY = Math.Min(MinimumOverlap, Math.Min(h, oh));
            int ClampX(int value) => Math.Clamp(value, o.X - w + overlapX, o.X + ow - overlapX);
            int ClampY(int value) => Math.Clamp(value, o.Y - h + overlapY, o.Y + oh - overlapY);
            (int, int)[] candidates =
            [
                (o.X - w, ClampY(y)),
                (o.X + ow, ClampY(y)),
                (ClampX(x), o.Y - h),
                (ClampX(x), o.Y + oh),
            ];
            foreach (var (cx, cy) in candidates)
            {
                if (others.Any(d => Overlaps((cx, cy, w, h), d)))
                    continue;
                var distance = Math.Pow(cx - x, 2) + Math.Pow(cy - y, 2);
                if (distance < bestDistance)
                    (best, bestDistance) = ((cx, cy), distance);
            }
        }
        if (best is not { } place)
            return layout;
        return Normalized(layout.Select(d => d.Name == name ? d with { X = place.X, Y = place.Y } : d).ToList());
    }

    static bool Overlaps((int X, int Y, int W, int H) a, Display b)
    {
        var (bw, bh) = b.Size;
        return a.X < b.X + bw && b.X < a.X + a.W && a.Y < b.Y + bh && b.Y < a.Y + a.H;
    }

    /// <summary>
    /// Moves displays that touch no other back against the one before them,
    /// left to right, so that the pointer can cross between all of them.
    /// </summary>
    static List<Display> Touching(List<Display> list)
    {
        var on = list.Where(d => d.Enabled).OrderBy(d => d.X).ThenBy(d => d.Y).ToList();
        for (var i = 1; i < on.Count; i++)
        {
            var d = on[i];
            var placed = on.Take(i).ToList();
            if (placed.Any(p => Touch(p, d)) || d.IsFixed(DisplaySetting.Position))
                continue;
            var near = placed.OrderBy(p => Math.Abs(p.X + p.Size.Width - d.X) + Math.Abs(p.Y - d.Y)).First();
            var overlap = Math.Min(MinimumOverlap, Math.Min(d.Size.Height, near.Size.Height));
            var y = Math.Clamp(d.Y, near.Y - d.Size.Height + overlap, near.Y + near.Size.Height - overlap);
            on[i] = d with { X = near.X + near.Size.Width, Y = y };
        }
        return list.Select(d => on.FirstOrDefault(o => o.Name == d.Name) ?? d).ToList();
    }

    /// <summary>Whether two displays share part of an edge.</summary>
    public static bool Touch(Display a, Display b)
    {
        var (aw, ah) = a.Size;
        var (bw, bh) = b.Size;
        var sideBySide = (a.X + aw == b.X || b.X + bw == a.X) && a.Y < b.Y + bh && b.Y < a.Y + ah;
        var stacked = (a.Y + ah == b.Y || b.Y + bh == a.Y) && a.X < b.X + bw && b.X < a.X + aw;
        return sideBySide || stacked;
    }

    /// <summary>The layout moved so that the displays that are on start at 0, 0.</summary>
    public static IReadOnlyList<Display> Normalized(IReadOnlyList<Display> layout)
    {
        var on = layout.Where(d => d.Enabled).ToList();
        if (on.Count == 0 || on.Any(d => d.IsFixed(DisplaySetting.Position)))
            return layout;
        var (minX, minY) = (on.Min(d => d.X), on.Min(d => d.Y));
        if ((minX, minY) == (0, 0))
            return layout;
        return layout.Select(d => d.Enabled ? d with { X = d.X - minX, Y = d.Y - minY } : d).ToList();
    }
}
