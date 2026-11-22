// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PdfEngine;

namespace WpfNt.PdfViewer;

/// <summary>
/// The resource keys of the viewer's chrome brushes. The control fills them from <see cref="PdfViewer.Theme"/>; an
/// application that defines a brush with one of these keys in its own resources (application, window or an ancestor
/// of the viewer) overrides that color.
/// </summary>
public static class PdfViewerBrushes
{
    public const string Background = "PdfViewer.Background";
    public const string Foreground = "PdfViewer.Foreground";
    public const string Muted = "PdfViewer.Muted";
    public const string Line = "PdfViewer.Line";
    public const string Hover = "PdfViewer.Hover";
    public const string Accent = "PdfViewer.Accent";
    public const string AccentSoft = "PdfViewer.AccentSoft";
    public const string ToolRow = "PdfViewer.ToolRow";
    public const string Canvas = "PdfViewer.Canvas";
    public const string Danger = "PdfViewer.Danger";
    public const string PageShadow = "PdfViewer.PageShadow";

    internal static readonly string[] All = [Background, Foreground, Muted, Line, Hover, Accent, AccentSoft, ToolRow, Canvas, Danger, PageShadow];

    internal static PdfColor ColorOf(PdfViewerTheme theme, string key) => key switch
    {
        Background => theme.Background,
        Foreground => theme.Foreground,
        Muted => theme.Muted,
        Line => theme.Line,
        Hover => theme.Hover,
        Accent => theme.Accent,
        AccentSoft => theme.AccentSoft,
        ToolRow => theme.ToolRow,
        Canvas => theme.Canvas,
        Danger => theme.Danger,
        _ => theme.PageShadow,
    };
}

/// <summary>
/// An icon of the viewer: <see cref="PdfIconData"/> drawn at its size in the inherited foreground (the button's), with
/// the shared path segments (the same drawing as the WinForms viewer's).
/// </summary>
public sealed class PdfIconView : FrameworkElement
{
    private static readonly ConditionalWeakTable<PdfIconLayer, StreamGeometry> s_geometries = new();

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(nameof(Icon), typeof(PdfIconData), typeof(PdfIconView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(PdfIconView),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public PdfIconView()
    {
        Width = Height = 20;
        SnapsToDevicePixels = true;
        IsHitTestVisible = false;
    }

    public PdfIconView(PdfIconData? icon, double size = 20) : this()
    {
        Icon = icon;
        Width = Height = size;
    }

    public PdfIconData? Icon
    {
        get => (PdfIconData?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (Icon is not PdfIconData icon)
            return;
        double scale = Math.Min(ActualWidth, ActualHeight) / PdfIconData.GridSize;
        if (scale <= 0)
            return;
        dc.PushTransform(new ScaleTransform(scale, scale));
        foreach (PdfIconLayer layer in icon.Layers)
        {
            Brush brush = layer.Color is PdfColor c ? Frozen(new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B))) : Foreground;
            Geometry geometry = s_geometries.GetValue(layer, Build);
            if (layer.Paint == PdfIconPaint.Fill)
            {
                dc.DrawGeometry(brush, null, geometry);
            }
            else
            {
                var pen = new Pen(brush, layer.StrokeWidth) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                dc.DrawGeometry(null, pen, geometry);
            }
        }
        dc.Pop();
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>A geometry of the segments (24-unit grid); figures close where the path closes them.</summary>
    internal static StreamGeometry Build(PdfIconLayer layer)
    {
        IReadOnlyList<PdfIconSegment> segments = layer.Segments;
        bool filled = layer.Paint == PdfIconPaint.Fill;
        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            int i = 0;
            Point start = default;
            while (i < segments.Count)
            {
                // A figure: from a move (or the point a close returned to) up to the next move or close.
                if (segments[i].Kind == PdfIconSegmentKind.Move)
                {
                    start = new Point(segments[i].X3, segments[i].Y3);
                    i++;
                }
                int end = i;
                while (end < segments.Count && segments[end].Kind is not (PdfIconSegmentKind.Move or PdfIconSegmentKind.Close))
                    end++;
                bool closed = end < segments.Count && segments[end].Kind == PdfIconSegmentKind.Close;
                ctx.BeginFigure(start, filled, closed);
                for (int k = i; k < end; k++)
                {
                    PdfIconSegment s = segments[k];
                    if (s.Kind == PdfIconSegmentKind.Line)
                        ctx.LineTo(new Point(s.X3, s.Y3), true, true);
                    else
                        ctx.BezierTo(new Point(s.X1, s.Y1), new Point(s.X2, s.Y2), new Point(s.X3, s.Y3), true, true);
                }
                if (closed)
                {
                    start = new Point(segments[end].X3, segments[end].Y3);
                    end++;
                }
                i = end;
            }
        }
        geometry.Freeze();
        return geometry;
    }
}

/// <summary>A button of the chrome: 32×32, an icon, hover and active states; never toggles by itself.</summary>
public class PdfChromeButton : ToggleButton
{
    static PdfChromeButton() => DefaultStyleKeyProperty.OverrideMetadata(typeof(PdfChromeButton), new FrameworkPropertyMetadata(typeof(ToggleButton)));

    /// <summary>The button shows itself checked only when the code says so (tools, panels).</summary>
    protected override void OnToggle()
    {
    }
}

/// <summary>A mode tab: text (or an icon), muted, accent with an underline when active.</summary>
public sealed class PdfModeTab : PdfChromeButton
{
    public PdfViewerMode Mode { get; init; }
    public string? CustomModeId { get; init; }
}

/// <summary>
/// The zoom slider: 10% to 800% on a logarithmic scale, snapping to 100% and to the fit zooms; a double click sets 100%.
/// No text: the percentage shows in a bubble while dragging (<see cref="Dragging"/>).
/// </summary>
public sealed class PdfZoomSlider : FrameworkElement
{
    internal const double MinZoom = 0.1, MaxZoom = 8;
    private double _position; // 0..1
    private bool _dragging;

    public static readonly DependencyProperty AccentProperty = DependencyProperty.Register(nameof(Accent), typeof(Brush), typeof(PdfZoomSlider),
        new FrameworkPropertyMetadata(Brushes.RoyalBlue, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(Brush), typeof(PdfZoomSlider),
        new FrameworkPropertyMetadata(Brushes.LightGray, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThumbProperty = DependencyProperty.Register(nameof(Thumb), typeof(Brush), typeof(PdfZoomSlider),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public PdfZoomSlider()
    {
        Width = 112;
        Height = 28;
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
    }

    public Brush Accent { get => (Brush)GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush Thumb { get => (Brush)GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }

    /// <summary>The zooms the slider snaps to (100%, fit width, fit page).</summary>
    public IReadOnlyList<double> SnapZooms { get; set; } = [1];

    /// <summary>The zoom shown (1 = 100%).</summary>
    public double Zoom
    {
        get => ToZoom(_position);
        set
        {
            _position = ToPosition(value);
            InvalidateVisual();
        }
    }

    /// <summary>True while the thumb is dragged.</summary>
    public bool Dragging => _dragging;

    /// <summary>The user moved the slider (the zoom, the slider's x of the thumb).</summary>
    public event EventHandler? ZoomPicked;

    /// <summary>Dragging started or ended.</summary>
    public event EventHandler? DraggingChanged;

    internal static double ToPosition(double zoom) =>
        Math.Clamp(Math.Log(Math.Clamp(zoom, MinZoom, MaxZoom) / MinZoom) / Math.Log(MaxZoom / MinZoom), 0, 1);

    internal static double ToZoom(double position) => MinZoom * Math.Pow(MaxZoom / MinZoom, Math.Clamp(position, 0, 1));

    /// <summary>The x of the thumb's center.</summary>
    public double ThumbX => 7 + _position * Math.Max(0, ActualWidth - 14);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, cy = ActualHeight / 2;
        double x = ThumbX;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        dc.DrawRoundedRectangle(Track, null, new Rect(7, cy - 2, Math.Max(0, w - 14), 4), 2, 2);
        dc.DrawRoundedRectangle(Accent, null, new Rect(7, cy - 2, Math.Max(0, x - 7), 4), 2, 2);
        dc.DrawEllipse(Thumb, new Pen(Accent, 2), new Point(x, cy), 6, 6);
        if (IsKeyboardFocused)
            dc.DrawEllipse(null, new Pen(Accent, 1) { DashStyle = DashStyles.Dot }, new Point(x, cy), 9, 9);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (e.ClickCount >= 2)
        {
            Pick(1, snap: false);
            e.Handled = true;
            return;
        }
        Focus();
        CaptureMouse();
        _dragging = true;
        DraggingChanged?.Invoke(this, EventArgs.Empty);
        PickAt(e.GetPosition(this).X);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging && IsMouseCaptured)
            PickAt(e.GetPosition(this).X);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        EndDrag();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        EndDrag();
    }

    private void EndDrag()
    {
        if (!_dragging)
            return;
        _dragging = false;
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        DraggingChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = 1.0 / 24;
        if (e.Key is Key.Right or Key.Up)
            Pick(ToZoom(_position + step), snap: false);
        else if (e.Key is Key.Left or Key.Down)
            Pick(ToZoom(_position - step), snap: false);
        else
            return;
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        InvalidateVisual();
    }

    private void PickAt(double x) => Pick(ToZoom((x - 7) / Math.Max(1, ActualWidth - 14)), snap: true);

    private void Pick(double zoom, bool snap)
    {
        if (snap)
        {
            // Within 4 pixels of a snap zoom: that zoom.
            double px = ToPosition(zoom) * Math.Max(1, ActualWidth - 14);
            foreach (double s in SnapZooms)
            {
                if (Math.Abs(ToPosition(s) * Math.Max(1, ActualWidth - 14) - px) <= 4)
                {
                    zoom = s;
                    break;
                }
            }
        }
        _position = ToPosition(zoom);
        InvalidateVisual();
        ZoomPicked?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// An application's button for XAML (<see cref="PdfViewer.ToolbarItems"/>). A freezable in a freezable collection of the
/// viewer, so bindings (<c>Command="{Binding ShareCommand}"</c>) see the viewer's data context.
/// </summary>
public class PdfToolbarButton : Freezable
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(PdfToolbarButton));
    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.Register(nameof(CommandParameter), typeof(object), typeof(PdfToolbarButton));

    /// <summary>Where the button goes.</summary>
    public PdfToolbarZone Zone { get; set; } = PdfToolbarZone.Right;

    /// <summary>For a tool row: its mode.</summary>
    public PdfViewerMode Mode { get; set; } = PdfViewerMode.Annotate;

    /// <summary>The icon as SVG path data on a 24×24 grid (stroked).</summary>
    public string? IconPath { get; set; }

    /// <summary>The icon (instead of <see cref="IconPath"/>).</summary>
    public PdfIconData? Icon { get; set; }

    /// <summary>The tooltip (or the menu item's text).</summary>
    public string ToolTip { get; set; } = string.Empty;

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? CommandParameter
    {
        get => GetValue(CommandParameterProperty);
        set => SetValue(CommandParameterProperty, value);
    }

    /// <summary>Raised on click (besides <see cref="Command"/>).</summary>
    public event EventHandler? Click;

    protected override Freezable CreateInstanceCore() => (Freezable)Activator.CreateInstance(GetType())!;

    internal PdfToolbarItem ToItem() => new()
    {
        Id = "xaml:" + ToolTip,
        Icon = Icon ?? (IconPath != null ? PdfIconData.FromSvgPath(IconPath) : null),
        Text = ToolTip,
        Zone = Zone,
        Mode = Mode,
        Click = _ =>
        {
            Click?.Invoke(this, EventArgs.Empty);
            if (Command?.CanExecute(CommandParameter) == true)
                Command.Execute(CommandParameter);
        },
    };
}

/// <summary>A built-in tool in an application mode (XAML).</summary>
public sealed class PdfToolItem : PdfToolbarButton
{
    public PdfTool Tool { get; set; }
}

/// <summary>An application mode for XAML (<see cref="PdfViewer.CustomModes"/>).</summary>
[System.Windows.Markup.ContentProperty(nameof(Items))]
public sealed class PdfMode : Freezable
{
    private static readonly DependencyPropertyKey ItemsPropertyKey = DependencyProperty.RegisterReadOnly(nameof(Items),
        typeof(FreezableCollection<PdfToolbarButton>), typeof(PdfMode), new PropertyMetadata(null));

    public static readonly DependencyProperty ItemsProperty = ItemsPropertyKey.DependencyProperty;

    public PdfMode() => SetValue(ItemsPropertyKey, new FreezableCollection<PdfToolbarButton>());

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Header { get; set; } = string.Empty;

    /// <summary>The tab's icon (icon tabs, phone list) as SVG path data on a 24×24 grid.</summary>
    public string? IconPath { get; set; }

    /// <summary>The items of its tool row: <see cref="PdfToolItem"/> (built-in tools) and <see cref="PdfToolbarButton"/>.</summary>
    public FreezableCollection<PdfToolbarButton> Items => (FreezableCollection<PdfToolbarButton>)GetValue(ItemsProperty);

    protected override Freezable CreateInstanceCore() => new PdfMode();

    internal PdfCustomMode ToMode()
    {
        var mode = new PdfCustomMode(Id, Header, IconPath != null ? PdfIconData.FromSvgPath(IconPath) : null);
        foreach (PdfToolbarButton b in Items)
        {
            PdfToolbarItem item = b is PdfToolItem t ? PdfToolbarItem.ForTool(t.Tool) : b.ToItem();
            if (b is PdfToolItem { IconPath: not null } ti)
                item.Icon = PdfIconData.FromSvgPath(ti.IconPath);
            item.Zone = PdfToolbarZone.ToolRow;
            item.Mode = PdfViewerMode.Custom;
            mode.Items.Add(item);
        }
        return mode;
    }
}

/// <summary>A search result in the search panel: page and the text around the hit.</summary>
public sealed class SearchResultItem
{
    internal SearchResultItem(int index, string page, string before, string hit, string after)
    {
        Index = index;
        Page = page;
        Before = before;
        Hit = hit;
        After = after;
    }

    public int Index { get; }
    public string Page { get; }
    public string Before { get; }
    public string Hit { get; }
    public string After { get; }
}

/// <summary>
/// The bar's layout: the first child on the left, the third on the right, the second (the tabs) centered in the bar,
/// or moved aside as much as needed to keep clear of the others.
/// </summary>
public sealed class PdfBarPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        double h = 0, w = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, availableSize.Height));
            h = Math.Max(h, child.DesiredSize.Height);
            w += child.DesiredSize.Width;
        }
        return new Size(double.IsInfinity(availableSize.Width) ? w : availableSize.Width, double.IsInfinity(availableSize.Height) ? h : availableSize.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        UIElement? left = InternalChildren.Count > 0 ? InternalChildren[0] : null;
        UIElement? center = InternalChildren.Count > 1 ? InternalChildren[1] : null;
        UIElement? right = InternalChildren.Count > 2 ? InternalChildren[2] : null;
        double lw = left?.DesiredSize.Width ?? 0, rw = right?.DesiredSize.Width ?? 0, cw = center?.DesiredSize.Width ?? 0;
        left?.Arrange(new Rect(0, 0, lw, finalSize.Height));
        right?.Arrange(new Rect(Math.Max(lw, finalSize.Width - rw), 0, rw, finalSize.Height));
        if (center != null)
        {
            double x = (finalSize.Width - cw) / 2;
            double min = lw + 8, max = finalSize.Width - rw - 8 - cw;
            if (x > max)
                x = max;
            if (x < min)
                x = min;
            center.Arrange(new Rect(x, 0, cw, finalSize.Height));
        }
        return finalSize;
    }
}
