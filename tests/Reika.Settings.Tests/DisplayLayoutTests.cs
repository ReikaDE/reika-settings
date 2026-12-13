// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Settings.Files;

namespace Reika.Settings.Tests;

/// <summary>Arranging displays before Apply: snapping, turning on and off, and sizes that change.</summary>
public sealed class DisplayLayoutTests
{
    static readonly DisplayMode Qhd = new(2560, 1440, 165_000, true);
    static readonly DisplayMode QhdSlow = new(2560, 1440, 59_951, false);
    static readonly DisplayMode Fhd = new(1920, 1080, 60_000, true);

    /// <summary>A 27-inch QHD monitor at 125 % left of a full HD one at 100 %, both on; the first is primary.</summary>
    internal static IReadOnlyList<Display> TwoMonitors() =>
    [
        new Display
        {
            Name = "DP-1", Make = "Ono", Model = "27Q", WidthMm = 597, HeightMm = 336,
            Modes = [Qhd, QhdSlow, Fhd], Enabled = true, Mode = Qhd, Scale = 1.25, VrrCapable = true, Primary = true,
        },
        new Display
        {
            Name = "HDMI-A-1", Make = "Hosaka", Model = "24F", WidthMm = 527, HeightMm = 296,
            Modes = [Fhd], Enabled = true, Mode = Fhd, X = 2048, Scale = 1,
        },
    ];

    static Display Get(IReadOnlyList<Display> layout, string name) => layout.Single(d => d.Name == name);

    [Fact]
    public void SizesAreLogicalAndRoundedUp()
    {
        var dp = Get(TwoMonitors(), "DP-1");
        Assert.Equal((2048, 1152), dp.Size);
        Assert.Equal((1707, 960), (dp with { Scale = 1.5 }).Size);
        Assert.Equal(27, Math.Round(dp.Inches!.Value));
        Assert.Equal("Ono 27Q", dp.Title);
        Assert.Equal("DP-2", (dp with { Name = "DP-2", Make = "", Model = "Unknown" }).Title);
    }

    [Fact]
    public void ADroppedScreenSnapsAgainstTheNearestEdge()
    {
        var layout = TwoMonitors();
        // Dropped above the right half of DP-1: it sits on top of it.
        var above = DisplayLayout.Drop(layout, "HDMI-A-1", 1000, -900);
        Assert.Equal((1000, 0), (Get(above, "HDMI-A-1").X, Get(above, "HDMI-A-1").Y));
        Assert.Equal((0, 1080), (Get(above, "DP-1").X, Get(above, "DP-1").Y));
        Assert.True(DisplayLayout.Touch(Get(above, "DP-1"), Get(above, "HDMI-A-1")));

        // Dropped lower at the right: against the right edge.
        var lower = DisplayLayout.Drop(layout, "HDMI-A-1", 2300, 600);
        Assert.Equal((2048, 600), (Get(lower, "HDMI-A-1").X, Get(lower, "HDMI-A-1").Y));
        // Far below: under DP-1, still overlapping it by 160.
        var low = DisplayLayout.Drop(layout, "HDMI-A-1", 2100, 5000);
        Assert.Equal((2048 - 160, 1152), (Get(low, "HDMI-A-1").X, Get(low, "HDMI-A-1").Y));

        // Dropped on the left: the layout starts at 0, 0 again.
        var left = DisplayLayout.Drop(layout, "HDMI-A-1", -1800, 50);
        Assert.Equal((0, 50), (Get(left, "HDMI-A-1").X, Get(left, "HDMI-A-1").Y));
        Assert.Equal((1920, 0), (Get(left, "DP-1").X, Get(left, "DP-1").Y));
    }

    [Fact]
    public void NeighborsFollowASizeThatChanges()
    {
        var layout = TwoMonitors();
        var dp = Get(layout, "DP-1");
        var smaller = DisplayLayout.With(layout, dp with { Scale = 2 });
        Assert.Equal(1280, Get(smaller, "HDMI-A-1").X);
        var slower = DisplayLayout.With(layout, dp with { Mode = QhdSlow });
        Assert.Equal(2048, Get(slower, "HDMI-A-1").X);
        var fhd = DisplayLayout.With(layout, dp with { Mode = Fhd });
        Assert.Equal(1536, Get(fhd, "HDMI-A-1").X);
        Assert.True(DisplayLayout.Touch(Get(fhd, "DP-1"), Get(fhd, "HDMI-A-1")));
        // A screen the file places stays.
        var fixedPlace = layout.Select(d => d.Name == "HDMI-A-1" ? d with { Fixed = DisplaySetting.Position } : d).ToList();
        Assert.Equal(2048, Get(DisplayLayout.With(fixedPlace, dp with { Scale = 2 }), "HDMI-A-1").X);
    }

    [Fact]
    public void ScreensTurnedOnGoRightAndOffLeaveNoGap()
    {
        var layout = DisplayLayout.Turn(TwoMonitors(), "DP-1", false);
        var dp = Get(layout, "DP-1");
        Assert.False(dp.Enabled);
        Assert.False(dp.Primary);
        Assert.Equal((0, 0), (Get(layout, "HDMI-A-1").X, Get(layout, "HDMI-A-1").Y));

        var back = DisplayLayout.Turn(layout, "DP-1", true);
        dp = Get(back, "DP-1");
        Assert.True(dp.Enabled);
        Assert.Equal(Qhd, dp.Mode);
        Assert.Equal((1920, 0), (dp.X, dp.Y));

        // One that was never on gets its preferred mode.
        var off = TwoMonitors().Select(d => d.Name == "HDMI-A-1" ? d with { Enabled = false, Mode = null } : d).ToList();
        Assert.Equal(Fhd, Get(DisplayLayout.Turn(off, "HDMI-A-1", true), "HDMI-A-1").Mode);
    }

    [Fact]
    public void LayoutsCompareByWhatWouldBeApplied()
    {
        var layout = TwoMonitors();
        Assert.True(DisplayLayout.Same(layout, TwoMonitors()));
        Assert.False(DisplayLayout.Same(layout, DisplayLayout.With(layout, Get(layout, "DP-1") with { BitDepth = 10 })));
        // What a screen that is off would get does not count.
        var off = DisplayLayout.Turn(layout, "HDMI-A-1", false);
        Assert.True(DisplayLayout.Same(off, off.Select(d => d.Name == "HDMI-A-1" ? d with { Scale = 2 } : d).ToList()));
        Assert.Equal([1, 1.25, 1.5, 1.75, 2], DisplayLayout.Scales);
        Assert.Equal(1.333333, DisplayLayout.RoundScale(4 / 3.0), 5);
    }
}
