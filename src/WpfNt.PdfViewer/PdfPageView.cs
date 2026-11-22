// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfEngine;
using PdfEngine.Rendering;

namespace WpfNt.PdfViewer;

/// <summary>
/// The pages of a PDF document: hosts a <see cref="PdfViewController"/> (layout, rendering, selection, tools) and
/// draws its tiles and overlays. Mouse, wheel, keyboard and touch (one finger: the tool; two fingers: pan and pinch
/// zoom) go to the controller. The scroll bars are the host's: see <see cref="ScrollChanged"/>.
/// </summary>
public class PdfPageView : FrameworkElement, IPdfViewHost
{

    private readonly Dictionary<int, Point> _touches = new();
    private int _primaryTouch = -1;
    private double _pinchDistance;
    private Point _pinchCenter;
    private readonly ToolTip _toolTip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Mouse };

    /// <summary>Creates the view and its controller.</summary>
    public PdfPageView()
    {
        Controller = new PdfViewController(this) { UnitsPerInch = 96 };
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        Controller.ScrollChanged += (_, _) => ScrollChanged?.Invoke(this, EventArgs.Empty);
        Controller.CursorChanged += (_, _) => Cursor = ToCursor(Controller.Cursor);
        Controller.HoverAnnotationChanged += (_, _) => UpdateToolTip();
        ToolTipService.SetInitialShowDelay(this, 400);
        Loaded += (_, _) => UpdateDpi();
    }

    /// <summary>The view logic (zoom, navigation, tools, search...).</summary>
    public PdfViewController Controller { get; }

    /// <summary>The page background around the pages.</summary>
    public Brush Background
    {
        get => (Brush)GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.Register(nameof(Background), typeof(Brush),
        typeof(PdfPageView), new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB))), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The shadow under the pages.</summary>
    public Brush PageShadow
    {
        get => (Brush)GetValue(PageShadowProperty);
        set => SetValue(PageShadowProperty, value);
    }

    public static readonly DependencyProperty PageShadowProperty = DependencyProperty.Register(nameof(PageShadow), typeof(Brush),
        typeof(PdfPageView), new FrameworkPropertyMetadata(Freeze(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0))), FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The scroll position or the extent changed (the host updates its scroll bars).</summary>
    public event EventHandler? ScrollChanged;

    // ---- IPdfViewHost ----

    void IPdfViewHost.Post(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Normal, action);

    bool IPdfViewHost.CheckAccess() => Dispatcher.CheckAccess();

    void IPdfViewHost.Invalidate()
    {
        if (Dispatcher.CheckAccess())
            InvalidateVisual();
        else
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(InvalidateVisual));
    }

    // ---- size and painting ----

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 400 : availableSize.Height);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateDpi();
        Controller.ViewportSize = new ViewSize(sizeInfo.NewSize.Width, sizeInfo.NewSize.Height);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateDpi();
    }

    private void UpdateDpi()
    {
        try
        {
            Controller.DeviceScale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        }
        catch (InvalidOperationException)
        {
            // Not in a tree with a presentation source yet.
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Background, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Controller.Document == null || Controller.Document.IsDisposed)
            return;
        foreach (PdfPaintPage page in Controller.GetPaintPages())
        {
            Rect bounds = ToRect(page.Bounds);
            // A soft shadow: three widening layers of the shadow color, fading out.
            Brush shadow = PageShadow;
            for (int k = 3; k >= 1; k--)
            {
                dc.PushOpacity(0.18 * (4 - k));
                dc.DrawRoundedRectangle(shadow, null, new Rect(bounds.X - k + 0.5, bounds.Y - k + 2.5, bounds.Width + 2 * k - 1, bounds.Height + 2 * k - 1), k + 1, k + 1);
                dc.Pop();
            }
            dc.DrawRectangle(Brushes.White, null, bounds);
            if (page.Preview != null && (!page.IsComplete || page.Tiles.Count == 0))
                dc.DrawImage(GetImage(page.Preview), bounds);
            foreach ((PdfTile tile, ViewRect tileBounds) in page.Tiles)
                dc.DrawImage(GetImage(tile), ToRect(tileBounds));
        }
        foreach (PdfOverlay overlay in Controller.GetOverlays())
            DrawOverlay(dc, overlay);
    }

    private static ImageSource GetImage(PdfTile tile) => tile.GetHostImage<ImageSource>(b =>
    {
        BitmapSource source = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgra32, null, b.Pixels, b.Stride);
        source.Freeze();
        return source;
    });

    private static void DrawOverlay(DrawingContext dc, PdfOverlay overlay)
    {
        Color color = ToColor(overlay.Color);
        switch (overlay.Kind)
        {
            case PdfOverlayKind.Fill:
                dc.DrawRectangle(Freeze(new SolidColorBrush(color)), null, ToRect(overlay.Rect));
                break;
            case PdfOverlayKind.Stroke:
            {
                var pen = new Pen(Freeze(new SolidColorBrush(color)), overlay.Width);
                if (overlay.Dashed)
                    pen.DashStyle = DashStyles.Dash;
                dc.DrawRectangle(null, Freeze(pen), ToRect(overlay.Rect));
                break;
            }
            case PdfOverlayKind.Polyline when overlay.Points is { Count: > 0 } points:
            {
                var geometry = new StreamGeometry();
                using (StreamGeometryContext g = geometry.Open())
                {
                    g.BeginFigure(new Point(points[0].X, points[0].Y), false, false);
                    for (int i = 1; i < points.Count; i++)
                        g.LineTo(new Point(points[i].X, points[i].Y), true, true);
                }
                geometry.Freeze();
                var pen = new Pen(Freeze(new SolidColorBrush(color)), Math.Max(1, overlay.Width))
                {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round,
                };
                dc.DrawGeometry(null, Freeze(pen), geometry);
                break;
            }
        }
    }

    // ---- mouse ----

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.StylusDevice != null && _touches.Count > 0)
            return;
        Focus();
        PdfPointerButton? button = e.ChangedButton switch
        {
            MouseButton.Left => PdfPointerButton.Left,
            MouseButton.Right => PdfPointerButton.Right,
            MouseButton.Middle => PdfPointerButton.Middle,
            _ => null,
        };
        if (button is not PdfPointerButton b)
            return;
        if (b != PdfPointerButton.Right)
            CaptureMouse();
        Controller.PointerDown(ToPoint(e.GetPosition(this)), b, Modifiers, e.ClickCount, e.StylusDevice != null ? PdfPointerKind.Touch : PdfPointerKind.Mouse);
        e.Handled = b != PdfPointerButton.Right;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.StylusDevice != null && _touches.Count > 0)
            return;
        Controller.PointerMove(ToPoint(e.GetPosition(this)), Modifiers, e.LeftButton == MouseButtonState.Pressed);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.StylusDevice != null && _touches.Count > 0)
            return;
        PdfPointerButton b = e.ChangedButton switch
        {
            MouseButton.Right => PdfPointerButton.Right,
            MouseButton.Middle => PdfPointerButton.Middle,
            _ => PdfPointerButton.Left,
        };
        Controller.PointerUp(ToPoint(e.GetPosition(this)), b, Modifiers);
        if (IsMouseCaptured)
            ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Controller.PointerLeave();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        Controller.Wheel(ToPoint(e.GetPosition(this)), 0, e.Delta / 120.0, Modifiers);
        e.Handled = true;
    }

    // ---- touch: one finger drives the tool (scrolls with Select and Pan), two fingers pan and pinch ----

    protected override void OnTouchDown(TouchEventArgs e)
    {
        base.OnTouchDown(e);
        Point p = e.GetTouchPoint(this).Position;
        _touches[e.TouchDevice.Id] = p;
        CaptureTouch(e.TouchDevice);
        Focus();
        if (_touches.Count == 1)
        {
            _primaryTouch = e.TouchDevice.Id;
            Controller.PointerDown(ToPoint(p), PdfPointerButton.Left, PdfKeyModifiers.None, 1, PdfPointerKind.Touch);
        }
        else if (_touches.Count == 2)
        {
            // The one-finger gesture ends where it started; the pinch begins.
            if (_primaryTouch >= 0)
                Controller.PointerUp(ToPoint(_touches[_primaryTouch]), PdfPointerButton.Left, PdfKeyModifiers.None, PdfPointerKind.Touch);
            _primaryTouch = -1;
            (_pinchCenter, _pinchDistance) = Pinch();
        }
        e.Handled = true;
    }

    protected override void OnTouchMove(TouchEventArgs e)
    {
        base.OnTouchMove(e);
        if (!_touches.ContainsKey(e.TouchDevice.Id))
            return;
        Point p = e.GetTouchPoint(this).Position;
        _touches[e.TouchDevice.Id] = p;
        if (_touches.Count == 1 && e.TouchDevice.Id == _primaryTouch)
        {
            Controller.PointerMove(ToPoint(p), PdfKeyModifiers.None, true, PdfPointerKind.Touch);
        }
        else if (_touches.Count >= 2)
        {
            (Point center, double distance) = Pinch();
            Controller.ScrollBy(_pinchCenter.X - center.X, _pinchCenter.Y - center.Y);
            if (_pinchDistance > 10 && distance > 10)
                Controller.ZoomBy(distance / _pinchDistance, ToPoint(center));
            _pinchCenter = center;
            _pinchDistance = distance;
        }
        e.Handled = true;
    }

    protected override void OnTouchUp(TouchEventArgs e)
    {
        base.OnTouchUp(e);
        Point p = e.GetTouchPoint(this).Position;
        if (e.TouchDevice.Id == _primaryTouch)
        {
            Controller.PointerUp(ToPoint(p), PdfPointerButton.Left, PdfKeyModifiers.None, PdfPointerKind.Touch);
            _primaryTouch = -1;
        }
        _touches.Remove(e.TouchDevice.Id);
        ReleaseTouchCapture(e.TouchDevice);
        if (_touches.Count >= 2)
            (_pinchCenter, _pinchDistance) = Pinch();
        e.Handled = true;
    }

    private (Point Center, double Distance) Pinch()
    {
        using IEnumerator<Point> it = _touches.Values.GetEnumerator();
        it.MoveNext();
        Point a = it.Current;
        it.MoveNext();
        Point b = it.Current;
        return (new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2), (a - b).Length);
    }

    // ---- keyboard ----

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (HandleKey(e))
            e.Handled = true;
    }

    /// <summary>
    /// Handles a key for the view: clipboard shortcuts, then the controller (form fields, navigation, tools). Also
    /// used by the text input proxy that brings up the on-screen keyboard for form fields.
    /// </summary>
    internal bool HandleKey(KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        PdfKeyModifiers mods = Modifiers;
        bool ctrl = (mods & (PdfKeyModifiers.Control | PdfKeyModifiers.Meta)) != 0;
        if (ctrl && key is Key.C or Key.Insert)
        {
            string text = Controller.Copy();
            if (text.Length > 0)
                TrySetClipboard(text);
            return true;
        }
        if (ctrl && key == Key.X && Controller.IsFormFieldFocused)
        {
            string text = Controller.Cut();
            if (text.Length > 0)
                TrySetClipboard(text);
            return true;
        }
        if (ctrl && key == Key.V && Controller.IsFormFieldFocused)
        {
            try
            {
                if (Clipboard.ContainsText())
                    Controller.Paste(Clipboard.GetText());
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or NotSupportedException)
            {
            }
            return true;
        }
        if (key == Key.Space && mods == PdfKeyModifiers.None && Controller.IsTextFieldFocused)
        {
            // WPF NT raises no TextInput for the space bar: the space is typed here (the key is then handled).
            Controller.Char(' ', PdfKeyModifiers.None);
            return true;
        }
        int vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0)
            return false;
        bool handled = Controller.KeyDown(vk, mods);
        // In a form field, keys that type a character stay unhandled: WPF raises TextInput only for those, and the
        // text goes to the field through it (with the keyboard layout and input methods applied).
        if (handled && Controller.IsFormFieldFocused && !ctrl && (mods & PdfKeyModifiers.Alt) == 0 && IsCharacterKey(key))
            return false;
        return handled;
    }

    private static bool IsCharacterKey(Key key) =>
        key is (>= Key.A and <= Key.Z) or (>= Key.D0 and <= Key.D9) or (>= Key.NumPad0 and <= Key.Divide)
            or (>= Key.Oem1 and <= Key.Oem102) or Key.ImeProcessed;

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        int vk = KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);
        if (vk != 0 && Controller.KeyUp(vk, Modifiers))
            e.Handled = true;
    }

    protected override void OnTextInput(TextCompositionEventArgs e)
    {
        base.OnTextInput(e);
        if (HandleText(e.Text))
            e.Handled = true;
    }

    internal bool HandleText(string text)
    {
        if (string.IsNullOrEmpty(text) || !Controller.IsFormFieldFocused)
            return false;
        bool handled = false;
        foreach (char c in text)
        {
            // Control characters (Backspace, Enter) come as keys.
            if (c >= 0x20 || c == '\t')
                handled |= Controller.Char(c, PdfKeyModifiers.None);
        }
        return handled;
    }

    private static void TrySetClipboard(string text)
    {
        try
        {
            Clipboard.SetText(text);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.ExternalException or InvalidOperationException or NotSupportedException)
        {
        }
    }

    // ---- tooltip ----

    private void UpdateToolTip()
    {
        PdfAnnotation? a = Controller.HoverAnnotation;
        if (a == null || string.IsNullOrWhiteSpace(a.Contents))
        {
            _toolTip.IsOpen = false;
            ToolTip = null;
            return;
        }
        var panel = new StackPanel { MaxWidth = 320 };
        string header = string.IsNullOrEmpty(a.Author) ? a.TypeName : $"{a.Author} · {a.TypeName}";
        panel.Children.Add(new TextBlock { Text = header, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = a.Contents, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        _toolTip.Content = panel;
        ToolTip = _toolTip;
    }

    // ---- helpers ----

    internal static PdfKeyModifiers Modifiers
    {
        get
        {
            ModifierKeys m = Keyboard.Modifiers;
            PdfKeyModifiers r = PdfKeyModifiers.None;
            if ((m & ModifierKeys.Shift) != 0) r |= PdfKeyModifiers.Shift;
            if ((m & ModifierKeys.Control) != 0) r |= PdfKeyModifiers.Control;
            if ((m & ModifierKeys.Alt) != 0) r |= PdfKeyModifiers.Alt;
            if ((m & ModifierKeys.Windows) != 0) r |= PdfKeyModifiers.Meta;
            return r;
        }
    }

    private static Cursor ToCursor(PdfCursor cursor) => cursor switch
    {
        PdfCursor.IBeam => Cursors.IBeam,
        PdfCursor.Hand => Cursors.Hand,
        PdfCursor.Grab or PdfCursor.Grabbing => Cursors.SizeAll,
        PdfCursor.Cross => Cursors.Cross,
        PdfCursor.SizeNWSE => Cursors.SizeNWSE,
        PdfCursor.SizeNESW => Cursors.SizeNESW,
        _ => Cursors.Arrow,
    };

    internal static ViewPoint ToPoint(Point p) => new(p.X, p.Y);

    internal static Rect ToRect(ViewRect r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

    internal static Color ToColor(PdfColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    internal static PdfColor FromColor(Color c) => PdfColor.FromArgb(c.A, c.R, c.G, c.B);

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
