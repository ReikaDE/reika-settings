// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Reika.Settings.Files;

namespace Reika.Settings;

/// <summary>
/// The guide's <c>DisplayArrangement</c>: every connected screen drawn to
/// scale on a grid, by its size in the layout (pixels divided by the
/// scale). A screen that is on can be dragged; where it is let go,
/// <see cref="Dropped"/> says, and the page snaps it against its neighbors.
/// Screens that are off follow at the right, dimmed. The primary screen
/// shows a panel strip with the launcher's magenta mark. A click or the
/// arrow keys choose a screen.
/// </summary>
sealed class DisplayArrangement : Control
{
    public static readonly StyledProperty<IReadOnlyList<Display>> LayoutProperty =
        AvaloniaProperty.Register<DisplayArrangement, IReadOnlyList<Display>>(nameof(Layout), []);

    public static readonly StyledProperty<string?> SelectedProperty =
        AvaloniaProperty.Register<DisplayArrangement, string?>(nameof(Selected));

    /// <summary>Space around the screens, in pixels of the control.</summary>
    const double Padding = 32;

    /// <summary>The grid's step, as the guide draws it.</summary>
    const double GridStep = 24;

    /// <summary>The gap between screens that are on and those that are off, in the layout's pixels.</summary>
    const int OffGap = 240;

    (string Name, Point Start, Point Offset)? _drag;

    static DisplayArrangement()
    {
        AffectsRender<DisplayArrangement>(LayoutProperty, SelectedProperty);
        FocusableProperty.OverrideDefaultValue<DisplayArrangement>(true);
    }

    public DisplayArrangement()
    {
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    public IReadOnlyList<Display> Layout { get => GetValue(LayoutProperty); set => SetValue(LayoutProperty, value); }

    /// <summary>The chosen screen's name.</summary>
    public string? Selected { get => GetValue(SelectedProperty); set => SetValue(SelectedProperty, value); }

    /// <summary>A screen let go at this place in the layout.</summary>
    public event Action<string, int, int>? Dropped;

    /// <summary>Each screen's place in the layout's pixels: those that are on where they are, those that are off after them.</summary>
    IReadOnlyList<(Display Display, Rect Place)> Places()
    {
        var places = new List<(Display, Rect)>();
        var on = Layout.Where(d => d.Enabled && d.Mode is not null).ToList();
        foreach (var d in on)
            places.Add((d, new Rect(d.X, d.Y, d.Size.Width, d.Size.Height)));
        var x = on.Count == 0 ? 0 : on.Max(d => d.X + d.Size.Width) + OffGap;
        var top = on.Count == 0 ? 0 : on.Min(d => d.Y);
        foreach (var d in Layout.Where(d => !d.Enabled || d.Mode is null))
        {
            var mode = DisplayLayout.DefaultMode(d);
            var (w, h) = mode is null ? (1920, 1080) : ((int)Math.Ceiling(mode.Width / d.Scale), (int)Math.Ceiling(mode.Height / d.Scale));
            places.Add((d, new Rect(x, top, w, h)));
            x += w + OffGap;
        }
        return places;
    }

    /// <summary>From the layout's pixels to the control's: the scale and the offset that center the screens.</summary>
    (double Scale, Vector Offset) Fit(IReadOnlyList<(Display Display, Rect Place)> places)
    {
        if (places.Count == 0)
            return (1, default);
        var bounds = places.Select(p => p.Place).Aggregate((a, b) => a.Union(b));
        var scale = Math.Min((Bounds.Width - 2 * Padding) / bounds.Width, (Bounds.Height - 2 * Padding) / bounds.Height);
        scale = Math.Max(scale, 0.01);
        var offset = new Vector((Bounds.Width - bounds.Width * scale) / 2 - bounds.X * scale,
            (Bounds.Height - bounds.Height * scale) / 2 - bounds.Y * scale);
        return (scale, offset);
    }

    IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : Brushes.Gray;

    FontFamily Font(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is FontFamily family ? family : FontFamily.Default;

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brush("Reika.Brush.Surface100"), bounds);
        var line = new Pen(Brush("Reika.Brush.Line"), 1);
        for (var x = GridStep - 0.5; x < bounds.Width; x += GridStep)
            context.DrawLine(line, new Point(x, 0), new Point(x, bounds.Height));
        for (var y = GridStep - 0.5; y < bounds.Height; y += GridStep)
            context.DrawLine(line, new Point(0, y), new Point(bounds.Width, y));

        var places = Places();
        var (scale, offset) = Fit(places);
        // The screen being dragged last, over the others.
        foreach (var (display, place) in places.OrderBy(p => _drag?.Name == p.Display.Name))
        {
            var rect = new Rect(place.X * scale + offset.X, place.Y * scale + offset.Y, place.Width * scale, place.Height * scale)
                .Deflate(2);
            if (_drag is { } drag && drag.Name == display.Name)
                rect = rect.Translate(drag.Offset);
            DrawScreen(context, display, rect);
        }
    }

    void DrawScreen(DrawingContext context, Display display, Rect rect)
    {
        var selected = display.Name == Selected;
        using var opacity = context.PushOpacity(display.Enabled ? 1 : 0.5);
        var shape = Chamfered(rect, Math.Min(6, Math.Min(rect.Width, rect.Height) / 4));
        var fill = Brush(selected || _drag?.Name == display.Name ? "Reika.Brush.Surface400" : "Reika.Brush.Surface300");
        var edge = selected ? new Pen(Brush("Reika.Brush.Cyan"), 2) : new Pen(Brush(display.Enabled ? "Reika.Brush.LineStrong" : "Reika.Brush.Line"), 1);
        context.DrawGeometry(fill, null, shape);
        using (context.PushClip(rect))
            context.DrawGeometry(null, edge, Chamfered(rect.Deflate(edge.Thickness / 2), Math.Min(6, Math.Min(rect.Width, rect.Height) / 4)));

        var name = Text(display.Name, Font("Reika.Font.Ui"), 14, FontWeight.SemiBold, Brush("Reika.Brush.Ink"));
        var (w, h) = display.Size;
        var detail = Text(display.Enabled ? $"{w} × {h}" : Strings.DisplaysOff, Font("Reika.Font.Mono"), 11, FontWeight.Normal, Brush("Reika.Brush.InkMuted"));
        var height = name.Height + 2 + detail.Height;
        if (height < rect.Height - 8 && name.Width < rect.Width - 8)
        {
            var top = rect.Center.Y - height / 2;
            context.DrawText(name, new Point(rect.Center.X - name.Width / 2, top));
            if (detail.Width < rect.Width - 8)
                context.DrawText(detail, new Point(rect.Center.X - detail.Width / 2, top + name.Height + 2));
        }
        if (display.Primary && display.Enabled && rect.Width > 24 && rect.Height > 24)
        {
            var strip = new Rect(rect.X + 6, rect.Bottom - 11, rect.Width - 12, 5);
            context.FillRectangle(Brush("Reika.Brush.InkMuted"), strip);
            context.FillRectangle(Brush("Reika.Brush.Magenta"), new Rect(strip.X, strip.Y, 5, 5));
        }
    }

    FormattedText Text(string text, FontFamily family, double size, FontWeight weight, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyle.Normal, weight), size, brush);

    /// <summary>A rectangle with its top-right and bottom-left corners cut at 45°, as the guide's screens.</summary>
    static StreamGeometry Chamfered(Rect r, double c)
    {
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        g.BeginFigure(r.TopLeft, true);
        g.LineTo(new Point(r.Right - c, r.Top));
        g.LineTo(new Point(r.Right, r.Top + c));
        g.LineTo(r.BottomRight);
        g.LineTo(new Point(r.Left + c, r.Bottom));
        g.LineTo(new Point(r.Left, r.Bottom - c));
        g.EndFigure(true);
        return geometry;
    }

    (Display Display, Rect Place)? Hit(Point point)
    {
        var places = Places();
        var (scale, offset) = Fit(places);
        foreach (var (display, place) in places)
        {
            var rect = new Rect(place.X * scale + offset.X, place.Y * scale + offset.Y, place.Width * scale, place.Height * scale);
            if (rect.Contains(point))
                return (display, place);
        }
        return null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Hit(e.GetPosition(this)) is not { } hit)
            return;
        Focus();
        Selected = hit.Display.Name;
        if (hit.Display.Enabled && !hit.Display.IsFixed(DisplaySetting.Position))
        {
            _drag = (hit.Display.Name, e.GetPosition(this), default);
            e.Pointer.Capture(this);
        }
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_drag is not { } drag)
            return;
        _drag = drag with { Offset = e.GetPosition(this) - drag.Start };
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag is not { } drag)
            return;
        _drag = null;
        e.Pointer.Capture(null);
        var places = Places();
        var (scale, _) = Fit(places);
        var display = places.First(p => p.Display.Name == drag.Name);
        if (Math.Abs(drag.Offset.X) + Math.Abs(drag.Offset.Y) < 4)
        {
            InvalidateVisual();
            return;
        }
        var x = (int)Math.Round(display.Place.X + drag.Offset.X / scale);
        var y = (int)Math.Round(display.Place.Y + drag.Offset.Y / scale);
        Dropped?.Invoke(drag.Name, x, y);
        InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag is null)
            return;
        _drag = null;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var step = e.Key switch
        {
            Key.Left or Key.Up => -1,
            Key.Right or Key.Down => 1,
            _ => 0,
        };
        var names = Places().Select(p => p.Display.Name).ToList();
        if (step == 0 || names.Count == 0)
            return;
        var at = Selected is null ? -1 : names.IndexOf(Selected);
        Selected = names[Math.Clamp(at + step, 0, names.Count - 1)];
        e.Handled = true;
    }
}
