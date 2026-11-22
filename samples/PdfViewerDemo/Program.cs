// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfEngine;
using WpfNt.Platform;
using WpfNt.Platform.Headless;
using WpfNt.Platform.Windowing;

namespace PdfViewerDemo;

/// <summary>
/// Starts the demo in a window, or with <c>--snapshot &lt;folder&gt;</c> on the headless platform: it drives the viewer
/// (sidebar panels, search, form filling, editing tools), saves a PNG per step and exits with 0 when every step showed
/// what it should.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        int snapshot = Array.IndexOf(args, "--snapshot");
        HeadlessPlatform? headless = null;
        if (snapshot >= 0)
        {
            headless = new HeadlessPlatform();
            PlatformServices.Use(headless);
        }

        var app = new App();
        var window = new MainWindow();
        string? file = args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal) && a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
        file ??= Path.Combine(AppContext.BaseDirectory, "sample.pdf");
        SampleFile.OpenWhenLoaded(window, file);
        if (headless is not null)
        {
            string folder = Path.GetFullPath(snapshot + 1 < args.Length ? args[snapshot + 1] : "snapshots");
            Directory.CreateDirectory(folder);
            app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => app.Shutdown(Snapshots(headless, window, folder))));
        }
        app.MainWindow = window;
        window.Show();
        return app.Run();
    }

    private static int Snapshots(HeadlessPlatform headless, MainWindow window, string folder)
    {
        var viewer = window.Viewer;
        PdfViewController view = viewer.Controller;
        var failures = new List<string>();
        void Check(bool ok, string what)
        {
            if (!ok)
                failures.Add(what);
            Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}");
        }

        Settle(headless);
        Check(view.Document?.PageCount == 4, "the sample is open (4 pages)");

        // 1. The pages, the thumbnails, the editing toolbar; a search.
        viewer.ShowEditToolbar = true;
        viewer.Search("viewer");
        Settle(headless);
        Check(view.SearchResults.Count >= 4, $"search found {view.SearchResults.Count} results");
        var shot = Save(headless, folder, "1-pages.png");
        Check(CountColor(shot, c => c.R > 200 && c.G > 180 && c.B < 120) > 50, "search results are highlighted");
        Check(CountColor(shot, c => c.R < 40 && c.G < 40 && c.B < 40) > 1000, "page text is drawn");

        // 2. Editing: a highlight, a drawing, a stamp, a signature, typed text, a note; then the comments panel.
        viewer.Search("");
        PdfDocument doc = view.Document!;
        PdfPage page0 = doc.GetPage(0);
        view.GoToPage(0);
        var hit = page0.Find("thumbnails")[0];
        PdfRect r = page0.GetTextRects(hit.Start, hit.Count)[0];
        view.Tool = PdfTool.Highlight;
        Drag(view, view.PageToView(0, new PdfPoint(r.Left + 0.5, (r.Top + r.Bottom) / 2)), view.PageToView(0, new PdfPoint(r.Right - 0.5, (r.Top + r.Bottom) / 2)));
        view.Tool = PdfTool.Ink;
        view.InkColor = PdfColor.Blue;
        var from = view.PageToView(0, new PdfPoint(380, 470));
        view.PointerDown(from, PdfPointerButton.Left, PdfKeyModifiers.None);
        for (int i = 1; i <= 24; i++)
            view.PointerMove(new ViewPoint(from.X + i * 6, from.Y + Math.Sin(i / 2.0) * 14), PdfKeyModifiers.None, true);
        view.PointerUp(new ViewPoint(from.X + 144, from.Y), PdfPointerButton.Left, PdfKeyModifiers.None);
        view.Tool = PdfTool.Stamp;
        view.StampKind = PdfStampKind.Approved;
        Click(view, view.PageToView(0, new PdfPoint(470, 420)));
        view.Tool = PdfTool.Signature;
        view.Signature = PdfSignature.FromName("Jane Doe");
        Click(view, view.PageToView(0, new PdfPoint(170, 300)));
        view.Tool = PdfTool.Text;
        PdfTextInputRequest? request = null;
        view.TextInputRequested += (_, q) => request = q;
        Click(view, view.PageToView(0, new PdfPoint(300, 360)));
        Settle(headless);
        Check(request != null, "the Text tool asks for text (inline editor)");
        var editor = FindEditor(viewer);
        Check(editor != null, "the inline editor is shown");
        if (editor != null)
        {
            editor.Text = "Typed on the page";
            Save(headless, folder, "2-inline-editor.png");
            editor.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor)!, 0, System.Windows.Input.Key.Enter)
            {
                RoutedEvent = UIElement.PreviewKeyDownEvent,
            });
        }
        view.Tool = PdfTool.Select;
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Comments;
        Settle(headless);
        IReadOnlyList<PdfAnnotation> annotations = page0.Annotations;
        Check(annotations.Any(a => a.Type == PdfAnnotationType.Highlight), "highlight added");
        Check(annotations.Any(a => a.Type == PdfAnnotationType.Ink), "drawing added");
        Check(annotations.Any(a => a.Subject == "Stamp"), "stamp added");
        Check(annotations.Any(a => a.Subject == "Signature"), "signature added");
        Check(annotations.Any(a => a.Contents == "Typed on the page"), "typed text added");
        shot = Save(headless, folder, "3-editing-comments.png");
        Check(CountColor(shot, c => c.G > 100 && c.R < 60 && c.B < 100) > 100, "the green stamp is drawn");
        Check(CountColor(shot, c => c.B > 180 && c.R < 80 && c.G < 140) > 50, "the blue drawing is drawn");

        // 3. The form: typed into a field, a check box ticked; outline panel; two-page layout.
        view.GoToPage(1);
        Settle(headless);
        var field = view.PageToView(1, new PdfPoint(200, 642));
        Click(view, field);
        foreach (char c in "jane@example.com")
            view.Char(c, PdfKeyModifiers.None);
        Click(view, view.PageToView(1, new PdfPoint(89, 504)));
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Outline;
        Settle(headless);
        Check(doc.GetPage(1).Annotations.Any(a => a.FieldName == "email" && a.FieldValue == "jane@example.com"), "the e-mail field has the typed value");
        Check(doc.GetPage(1).Annotations.Any(a => a.FieldName == "accept" && a.FieldValue == "Yes"), "the check box is ticked");
        Save(headless, folder, "4-form-outline.png");

        view.Layout = PdfPageLayout.TwoPageContinuous;
        view.ZoomMode = PdfZoomMode.FitPage;
        view.GoToPage(1);
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Attachments;
        Settle(headless);
        Check(view.GetPageBounds(2).X > view.GetPageBounds(1).Right && view.GetPageBounds(2).Y < view.GetPageBounds(1).Bottom, "two pages side by side");
        Save(headless, folder, "5-two-pages-attachments.png");

        // 4. Redaction and saving.
        view.Layout = PdfPageLayout.Continuous;
        view.ZoomMode = PdfZoomMode.FitWidth;
        view.GoToPage(0);
        var secret = page0.Find("4111-2222-3333-4444")[0];
        foreach (PdfRect b in page0.GetTextRects(secret.Start, secret.Count))
            view.AddRedaction(0, b.Inflate(1));
        view.ApplyRedactions();
        Check(!page0.GetText().Contains("4111"), "the redacted number is gone from the text");
        view.EnsureVisible(0, page0.GetTextRects(page0.Find("Secret account")[0].Start, 5)[0]);
        viewer.ShowSidebar = false;
        Settle(headless);
        Save(headless, folder, "6-redacted-no-sidebar.png");
        var saved = new MemoryStream();
        doc.Save(saved);
        using (PdfDocument again = PdfDocument.Load(saved.ToArray()))
        {
            Check(!again.GetPage(0).GetText().Contains("4111"), "saved: redaction kept");
            Check(again.GetPage(0).Annotations.Any(a => a.Subject == "Stamp"), "saved: stamp kept");
            Check(again.GetPage(1).Annotations.Any(a => a.FieldName == "email" && a.FieldValue == "jane@example.com"), "saved: form value kept");
        }

        RealInput(headless, window, folder, Check);
        Chrome(headless, window, folder, Check);

        Console.WriteLine(failures.Count == 0 ? "PdfViewerDemo: OK" : $"PdfViewerDemo: FAILED ({failures.Count})");
        return failures.Count == 0 ? 0 : 1;
    }

    // Mouse, wheel and keyboard through the platform window (WPF's input stack, the control's handlers).
    private static void RealInput(HeadlessPlatform headless, MainWindow window, string folder, Action<bool, string> check)
    {
        var viewer = window.Viewer;
        PdfViewController view = viewer.Controller;
        HeadlessWindow main = headless.HeadlessWindows.Windows.First(w => w.Kind == PlatformWindowKind.TopLevel);
        viewer.ShowSidebar = true;
        view.Tool = PdfTool.Select;
        view.ZoomMode = PdfZoomMode.FitWidth;
        view.GoToPage(0);
        Settle(headless);
        Point ToWindow(ViewPoint p) => viewer.PagesView.TranslatePoint(new Point(p.X, p.Y), window);
        Point ToWindowOf(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), window);

        // Drag over the title: selects it; Ctrl+C copies it.
        PdfPage page0 = view.Document!.GetPage(0);
        var hit = page0.Find("PDF Viewer sample")[0];
        PdfRect r = page0.GetTextRects(hit.Start, hit.Count)[0];
        Point a = ToWindow(view.PageToView(0, new PdfPoint(r.Left + 0.5, (r.Top + r.Bottom) / 2)));
        Point b = ToWindow(view.PageToView(0, new PdfPoint(r.Right - 0.5, (r.Top + r.Bottom) / 2)));
        main.Drag(a.X, a.Y, b.X, b.Y);
        Settle(headless);
        check(view.SelectedText == "PDF Viewer sample", $"mouse drag selects the title (\"{view.SelectedText}\")");
        main.Key(0x43, KeyModifiers.Control);
        string clip = string.Empty;
        try { clip = Clipboard.GetText(); } catch (Exception) { }
        check(clip == "PDF Viewer sample", "Ctrl+C copies the selection");
        Save(headless, folder, "7-mouse-selection.png");

        // The wheel scrolls; the Next page button turns the page.
        double y = view.ScrollY;
        Point center = ToWindowOf(viewer.PagesView);
        main.Wheel(center.X, center.Y, -3);
        Settle(headless);
        check(view.ScrollY > y, "the wheel scrolls");
        view.GoToPage(0);
        Settle(headless);
        Point next = ToWindowOf(viewer.FindName("NextButton") as FrameworkElement ?? throw new InvalidOperationException());
        main.Click(next.X, next.Y);
        Settle(headless);
        check(view.CurrentPageIndex == 1, "the Next page button goes to page 2");

        // A click in a form field, then typing.
        Settle(headless);
        Point field = ToWindow(view.PageToView(1, new PdfPoint(200, 682)));
        main.Click(field.X, field.Y);
        Settle(headless);
        main.Key(0x23); // End
        main.Type(" Smith");
        Settle(headless);
        string focused = view.Document.Form.GetFocusedText();
        check(focused == "Jane Doe Smith", $"typing into a form field (\"{focused}\", keyboard focus on {System.Windows.Input.Keyboard.FocusedElement?.GetType().Name})");
        main.Key(0x1B); // Escape: the field keeps its value
        Settle(headless);
        check(view.Document.GetPage(1).Annotations.Any(f => f.FieldName == "name" && f.FieldValue == "Jane Doe Smith"), "the typed value is committed");

        // Ctrl+F, a search typed, Enter.
        main.Key(0x46, KeyModifiers.Control);
        main.Type("landscape");
        main.Key(0x0D);
        Settle(headless);
        check(view.SearchResults.Count >= 1 && view.CurrentPageIndex == 2, $"Ctrl+F search finds \"landscape\" on page 3 ({view.SearchResults.Count} results)");
        Save(headless, folder, "8-keyboard-search.png");
    }

    // The toolbar: modes and their tool rows, panels, the menu, a configured toolbar, a dark theme, the phone layout.
    private static void Chrome(HeadlessPlatform headless, MainWindow window, string folder, Action<bool, string> check)
    {
        var viewer = window.Viewer;
        PdfViewController view = viewer.Controller;
        HeadlessWindow main = headless.HeadlessWindows.Windows.First(w => w.Kind == PlatformWindowKind.TopLevel);
        T Named<T>(string name) where T : class => viewer.FindName(name) as T ?? throw new InvalidOperationException(name);
        Point Center(FrameworkElement e) => e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), window);
        var toolRow = Named<FrameworkElement>("ToolRow");
        var overlay = Named<Canvas>("OverlayLayer");
        Color accent = Color.FromRgb(0x2F, 0x6F, 0xED);
        bool Near(Color c, Color k, int d = 24) => Math.Abs(c.R - k.R) <= d && Math.Abs(c.G - k.G) <= d && Math.Abs(c.B - k.B) <= d;

        main.Key(0x1B); // Escape: closes the search panel
        viewer.Search("");
        viewer.ShowSearch = false;
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Thumbnails;
        viewer.ShowSidebar = true;
        view.Layout = PdfPageLayout.Continuous;
        view.ZoomMode = PdfZoomMode.FitWidth;
        view.Mode = PdfViewerMode.View;
        view.Tool = PdfTool.Select;
        view.GoToPage(0);
        var shot = Save(headless, folder, "10-view.png");
        check(toolRow.Visibility != Visibility.Visible, "View mode: no tool row");
        check(CountColor(shot, c => Near(c, accent)) > 40, "View mode: the active tab and tools are in the accent color");

        // Annotate: the tool row, with the highlight tool active and a highlight on the page.
        view.Mode = PdfViewerMode.Annotate;
        view.Tool = PdfTool.Highlight;
        PdfPage page0 = view.Document!.GetPage(0);
        var hit = page0.Find("Links")[0];
        PdfRect r = page0.GetTextRects(hit.Start, hit.Count)[0];
        Drag(view, view.PageToView(0, new PdfPoint(r.Left + 0.5, (r.Top + r.Bottom) / 2)), view.PageToView(0, new PdfPoint(r.Right - 0.5, (r.Top + r.Bottom) / 2)));
        Settle(headless);
        shot = Save(headless, folder, "11-annotate.png");
        check(toolRow.Visibility == Visibility.Visible && toolRow.ActualHeight > 40, "Annotate mode: the tool row is shown");
        check(view.Tool == PdfTool.Highlight, "Annotate mode: the highlight tool stays active");
        check(CountColor(shot, c => Near(c, Color.FromRgb(0xE8, 0xEF, 0xFF), 6)) > 300, "Annotate mode: the active tool has the soft accent fill");

        // Fill & Sign.
        view.Mode = PdfViewerMode.FillAndSign;
        view.Tool = PdfTool.Signature;
        view.GoToPage(1);
        Settle(headless);
        Save(headless, folder, "12-fill-sign.png");
        check(view.Mode == PdfViewerMode.FillAndSign && toolRow.Visibility == Visibility.Visible, "Fill & Sign mode: its tool row is shown");

        // Redact: two areas marked, the danger button.
        view.Mode = PdfViewerMode.Redact;
        view.GoToPage(0);
        var title = page0.Find("PDF Viewer sample")[0];
        view.AddRedaction(0, page0.GetTextRects(title.Start, title.Count)[0].Inflate(2));
        var links = page0.Find("Go to the form")[0];
        view.AddRedaction(0, page0.GetTextRects(links.Start, links.Count)[0].Inflate(2));
        Settle(headless);
        shot = Save(headless, folder, "13-redact.png");
        check(view.Tool == PdfTool.Redact && view.PendingRedactions.Count == 2, "Redact mode: the marker is active, two areas marked");
        check(CountColor(shot, c => Near(c, Color.FromRgb(0xD0, 0x34, 0x2C), 10)) > 300, "Redact mode: the apply button is in the danger color");
        view.ClearPendingRedactions();

        // The search panel with results.
        view.Mode = PdfViewerMode.View;
        viewer.ShowSearch = true;
        viewer.Search("viewer");
        Settle(headless);
        shot = Save(headless, folder, "14-search.png");
        var results = Named<ListBox>("SearchResultList");
        check(results.Items.Count == view.SearchResults.Count && results.Items.Count >= 4, $"search panel: {results.Items.Count} results listed");
        results.SelectedIndex = 3;
        Settle(headless);
        check(view.CurrentSearchIndex == 3, "search panel: a click on a result shows it");

        // The comments panel.
        viewer.Search("");
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Comments;
        view.Mode = PdfViewerMode.Annotate;
        view.Tool = PdfTool.Highlight;
        view.GoToPage(0);
        Settle(headless);
        Save(headless, folder, "15-comments.png");
        view.Mode = PdfViewerMode.View;
        Settle(headless);
        check(Named<ListBox>("CommentList").Items.Count > 5, "comments panel: comments listed by page");

        // The menu (a real click), with the page layout submenu.
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Thumbnails;
        var left = Named<Panel>("LeftZone");
        Point menu = Center((FrameworkElement)left.Children[0]);
        main.Click(menu.X, menu.Y);
        Settle(headless);
        check(overlay.Children.Count == 1, "the menu button opens the menu");
        var layoutRow = FindAll<System.Windows.Controls.Primitives.ToggleButton>(overlay).FirstOrDefault(b => FindAll<TextBlock>(b).Any(t => t.Text == view.Strings["Menu.PageLayout"]));
        if (layoutRow != null)
        {
            Point p = Center(layoutRow);
            main.Click(p.X, p.Y);
        }
        Settle(headless);
        Save(headless, folder, "16-menu.png");
        check(overlay.Children.Count == 2, "the page layout submenu opens beside the menu");
        main.Key(0x1B);
        Settle(headless);
        check(overlay.Children.Count == 0, "Escape closes the menu");

        // A configured toolbar: icon tabs, no hand/select, comments or page navigator, an application button, an application mode.
        int clicked = 0;
        viewer.TabStyle = PdfTabStyle.Icons;
        viewer.Features = PdfFeatures.All & ~(PdfFeatures.Tools | PdfFeatures.Comments | PdfFeatures.PageNavigator | PdfFeatures.Attachments);
        // The application's button as in XAML: a command bound to the data context.
        viewer.DataContext = new DemoCommands(() => clicked++);
        var shareButton = new WpfNt.PdfViewer.PdfToolbarButton
        {
            Zone = PdfToolbarZone.Right, ToolTip = "Share", IconPath = "M4 12v7a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-7M16 6l-4-4-4 4M12 2v13",
        };
        System.Windows.Data.BindingOperations.SetBinding(shareButton, WpfNt.PdfViewer.PdfToolbarButton.CommandProperty, new System.Windows.Data.Binding(nameof(DemoCommands.Share)));
        viewer.ToolbarItems.Add(shareButton);
        viewer.Toolbar.AddMode("review", "Review", PdfIconData.FromSvgPath("M9 11l3 3 8-8M20 12v7a1 1 0 0 1-1 1H5a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1h11"),
            PdfToolbarItem.ForTool(PdfTool.Highlight), PdfToolbarItem.ForTool(PdfTool.Note),
            new PdfToolbarItem { Id = "approve", Text = "Approve", Icon = PdfIconData.FromSvgPath("M5 12l5 5 9-10"), Click = _ => clicked++ });
        view.SetCustomMode("review");
        view.Tool = PdfTool.Note;
        Settle(headless);
        Save(headless, folder, "17-configured.png");
        var right = Named<Panel>("RightZone");
        var share = right.Children.OfType<System.Windows.Controls.Primitives.ToggleButton>().FirstOrDefault(b => (b.ToolTip as string) == "Share");
        if (share != null)
        {
            Point p = Center(share);
            main.Click(p.X, p.Y);
            Settle(headless);
        }
        check(clicked == 1, "the application's button runs its bound command");
        check(view.Mode == PdfViewerMode.Custom && view.CustomModeId == "review" && toolRow.Visibility == Visibility.Visible, "the application's mode shows its tool row");
        check(Named<FrameworkElement>("PageNavigator").Visibility != Visibility.Visible, "the page navigator is off");
        check(FindAll<WpfNt.PdfViewer.PdfModeTab>(Named<Panel>("TabsZone")).Count() == 5, "five icon tabs (View, three modes, Review)");

        // Dark theme with a custom accent.
        viewer.ToolbarItems.Clear();
        viewer.Toolbar.CustomModes.Clear();
        viewer.Features = PdfFeatures.All;
        viewer.TabStyle = PdfTabStyle.Text;
        viewer.Theme.CopyFrom(PdfViewerTheme.Dark);
        viewer.Theme.Accent = PdfColor.FromRgb(0xF5, 0x9E, 0x0B);
        viewer.Theme.AccentSoft = PdfColor.FromRgb(0x4A, 0x37, 0x12);
        view.Mode = PdfViewerMode.Annotate;
        view.Tool = PdfTool.Ink;
        Settle(headless);
        shot = Save(headless, folder, "18-dark.png");
        check(CountColor(shot, c => Near(c, Color.FromRgb(0x1C, 0x20, 0x29), 4)) > 50000, "dark theme: dark bars and panels");
        check(CountColor(shot, c => Near(c, Color.FromRgb(0xF5, 0x9E, 0x0B), 16)) > 60, "dark theme: the custom accent is used");

        // The phone layout at 400 pixels.
        viewer.Theme.CopyFrom(PdfViewerTheme.Light);
        viewer.ShowSidebar = false;
        viewer.SidebarPanel = WpfNt.PdfViewer.PdfSidebarPanel.Thumbnails;
        window.Width = 400;
        window.Height = 820;
        view.Mode = PdfViewerMode.Annotate;
        view.Tool = PdfTool.Highlight;
        Settle(headless);
        shot = Save(headless, folder, "19-phone.png");
        check(shot.Width <= 420, $"phone: the window is {shot.Width} pixels wide");
        check(!FindAll<WpfNt.PdfViewer.PdfModeTab>(Named<Panel>("TabsZone")).Any() && Named<Panel>("TabsZone").Children.Count == 1, "phone: the tabs become a drop-down");
        check(!FindAll<WpfNt.PdfViewer.PdfZoomSlider>(left).Any(), "phone: no zoom slider (pinch)");
        Point modes = Center((FrameworkElement)Named<Panel>("TabsZone").Children[0]);
        main.Click(modes.X, modes.Y);
        Settle(headless);
        Save(headless, folder, "20-phone-modes.png");
        check(overlay.Children.Count == 1, "phone: the mode drop-down opens");
        main.Key(0x1B);
        viewer.ShowSidebar = true;
        Settle(headless);
        Save(headless, folder, "21-phone-sidebar.png");
        check(Named<FrameworkElement>("SidebarPane").ActualWidth < 340, "phone: the sidebar is an overlay");
    }

    private static IEnumerable<T> FindAll<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T t)
                yield return t;
            foreach (T inner in FindAll<T>(child))
                yield return inner;
        }
    }

    private static TextBox? FindEditor(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBox { Tag: PdfTextInputRequest } box)
                return box;
            if (FindEditor(child) is TextBox found)
                return found;
        }
        return null;
    }

    private static void Click(PdfViewController view, ViewPoint p)
    {
        view.PointerDown(p, PdfPointerButton.Left, PdfKeyModifiers.None);
        view.PointerUp(p, PdfPointerButton.Left, PdfKeyModifiers.None);
    }

    private static void Drag(PdfViewController view, ViewPoint from, ViewPoint to)
    {
        view.PointerDown(from, PdfPointerButton.Left, PdfKeyModifiers.None);
        view.PointerMove(to, PdfKeyModifiers.None, true);
        view.PointerUp(to, PdfPointerButton.Left, PdfKeyModifiers.None);
    }

    private sealed record Frame(byte[] Pixels, int Width, int Height);

    private static Frame Save(HeadlessPlatform headless, string folder, string name)
    {
        Settle(headless);
        HeadlessWindow main = headless.HeadlessWindows.Windows.First(w => w.Kind == PlatformWindowKind.TopLevel);
        (byte[] pixels, int width, int height) = main.GetFrame() ?? throw new InvalidOperationException("The window has not presented a frame.");
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(folder, name);
        using (FileStream file = File.Create(path))
            encoder.Save(file);
        Console.WriteLine($"{path}: {width}x{height}");
        return new Frame(pixels, width, height);
    }

    private static int CountColor(Frame frame, Func<Color, bool> match)
    {
        int count = 0;
        for (int i = 0; i + 3 < frame.Pixels.Length; i += 4)
        {
            if (match(Color.FromRgb(frame.Pixels[i + 2], frame.Pixels[i + 1], frame.Pixels[i])))
                count++;
        }
        return count;
    }

    // Runs the dispatcher until the window has presented its frames and the renderer is idle: at least 300 ms, then
    // until no new frame came for 500 ms (at most 20 s).
    private static void Settle(HeadlessPlatform headless)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int last = -1;
        long changed = 0;
        while ((watch.ElapsedMilliseconds < 300 || watch.ElapsedMilliseconds - changed < 500) && watch.ElapsedMilliseconds < 20000)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            int frames = headless.HeadlessWindows.Windows.Sum(w => w.FrameCount);
            if (frames != last)
            {
                last = frames;
                changed = watch.ElapsedMilliseconds;
            }
            Thread.Sleep(10);
        }
    }
}

/// <summary>A data context with a command, as an application's view model.</summary>
public sealed class DemoCommands(Action share)
{
    public System.Windows.Input.ICommand Share { get; } = new Command(share);

    private sealed class Command(Action action) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
    }
}
