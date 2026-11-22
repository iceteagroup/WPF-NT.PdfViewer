// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PdfEngine;

namespace WpfNt.PdfViewer;

/// <summary>The buttons of <see cref="PdfDialogs.Show"/>.</summary>
public enum PdfDialogButtons
{
    Ok, OkCancel, YesNo, YesNoCancel,
}

/// <summary>
/// The dialogs of the viewer, written with WPF controls so that they work on every platform of WPF NT (MessageBox and
/// the file dialogs are Windows only there): messages, text prompts, the signature pad and a file browser. On Windows
/// the open and save dialogs are the system's.
/// </summary>
public static class PdfDialogs
{
    /// <summary>Shows a message; returns true for OK/Yes, false for No, null for Cancel or closing.</summary>
    public static bool? Show(DependencyObject? owner, string title, string message, PdfDialogButtons buttons = PdfDialogButtons.Ok)
    {
        Window window = NewWindow(owner, title);
        bool? result = null;
        var panel = new DockPanel { Margin = new Thickness(16), LastChildFill = true };
        StackPanel row = ButtonRow();
        DockPanel.SetDock(row, Dock.Bottom);
        panel.Children.Add(row);
        void Add(string text, bool? value, bool isDefault, bool isCancel)
        {
            Button b = DialogButton(text, isDefault, isCancel);
            b.Click += (_, _) => { result = value; window.Close(); };
            row.Children.Add(b);
        }
        switch (buttons)
        {
            case PdfDialogButtons.Ok: Add("OK", true, true, true); break;
            case PdfDialogButtons.OkCancel: Add("OK", true, true, false); Add("Cancel", null, false, true); break;
            case PdfDialogButtons.YesNo: Add("Yes", true, true, false); Add("No", false, false, true); break;
            case PdfDialogButtons.YesNoCancel: Add("Yes", true, true, false); Add("No", false, false, false); Add("Cancel", null, false, true); break;
        }
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Margin = new Thickness(0, 0, 0, 16) });
        window.Content = panel;
        window.ShowDialog();
        return result;
    }

    /// <summary>Asks for a text; null when canceled.</summary>
    public static string? Prompt(DependencyObject? owner, string title, string label, string initial = "", bool multiline = false, bool password = false)
    {
        Window window = NewWindow(owner, title);
        string? result = null;
        var panel = new DockPanel { Margin = new Thickness(16) };
        StackPanel row = ButtonRow();
        DockPanel.SetDock(row, Dock.Bottom);
        panel.Children.Add(row);
        var labelBlock = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6), TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(labelBlock, Dock.Top);
        panel.Children.Add(labelBlock);
        Func<string> read;
        UIElement input;
        if (password)
        {
            var box = new PasswordBox { Width = 320, Margin = new Thickness(0, 0, 0, 16) };
            read = () => box.Password;
            input = box;
            window.Loaded += (_, _) => box.Focus();
        }
        else
        {
            var box = new TextBox
            {
                Text = initial, Width = 340, Margin = new Thickness(0, 0, 0, 16), AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap, Height = multiline ? 110 : double.NaN,
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            };
            read = () => box.Text;
            input = box;
            window.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        }
        panel.Children.Add(input);
        Button ok = DialogButton("OK", !multiline, false);
        ok.Click += (_, _) => { result = read(); window.Close(); };
        Button cancel = DialogButton("Cancel", false, true);
        cancel.Click += (_, _) => window.Close();
        row.Children.Add(ok);
        row.Children.Add(cancel);
        window.Content = panel;
        window.ShowDialog();
        return result;
    }

    /// <summary>The signature pad: draw a signature, or type a name. Null when canceled.</summary>
    public static PdfSignature? SignaturePad(DependencyObject? owner)
    {
        Window window = NewWindow(owner, "Signature");
        PdfSignature? result = null;
        var strokes = new List<List<PdfPoint>>();
        List<PdfPoint>? current = null;
        var canvas = new Canvas { Width = 420, Height = 150, Background = Brushes.White, ClipToBounds = true, Cursor = Cursors.Pen };
        var line = new Line { X1 = 20, X2 = 400, Y1 = 118, Y2 = 118, Stroke = Brushes.LightGray, StrokeThickness = 1 };
        canvas.Children.Add(line);
        Polyline? polyline = null;
        void Start(Point p)
        {
            current = new List<PdfPoint> { new(p.X, p.Y) };
            strokes.Add(current);
            polyline = new Polyline { Stroke = new SolidColorBrush(Color.FromRgb(23, 37, 84)), StrokeThickness = 2.5, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            polyline.Points.Add(p);
            canvas.Children.Add(polyline);
        }
        void Extend(Point p)
        {
            if (current == null || polyline == null)
                return;
            current.Add(new PdfPoint(p.X, p.Y));
            polyline.Points.Add(p);
        }
        canvas.MouseLeftButtonDown += (_, e) => { canvas.CaptureMouse(); Start(e.GetPosition(canvas)); e.Handled = true; };
        canvas.MouseMove += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) Extend(e.GetPosition(canvas)); };
        canvas.MouseLeftButtonUp += (_, _) => { canvas.ReleaseMouseCapture(); current = null; };
        canvas.TouchDown += (_, e) => { canvas.CaptureTouch(e.TouchDevice); Start(e.GetTouchPoint(canvas).Position); e.Handled = true; };
        canvas.TouchMove += (_, e) => { Extend(e.GetTouchPoint(canvas).Position); e.Handled = true; };
        canvas.TouchUp += (_, e) => { canvas.ReleaseTouchCapture(e.TouchDevice); current = null; e.Handled = true; };

        var name = new TextBox { Width = 420, FontSize = 16 };
        var tabs = new TabControl { Margin = new Thickness(0, 0, 0, 12) };
        tabs.Items.Add(new TabItem
        {
            Header = "Draw",
            Content = new StackPanel
            {
                Margin = new Thickness(8),
                Children =
                {
                    new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = canvas },
                    new TextBlock { Text = "Sign above the line with the mouse, a pen or a finger.", Foreground = Brushes.Gray, Margin = new Thickness(0, 6, 0, 0) },
                },
            },
        });
        tabs.Items.Add(new TabItem
        {
            Header = "Type",
            Content = new StackPanel
            {
                Margin = new Thickness(8),
                Children = { new TextBlock { Text = "Your name:", Margin = new Thickness(0, 0, 0, 4) }, name },
            },
        });
        var panel = new DockPanel { Margin = new Thickness(16) };
        StackPanel row = ButtonRow();
        DockPanel.SetDock(row, Dock.Bottom);
        panel.Children.Add(row);
        panel.Children.Add(tabs);
        Button clear = DialogButton("Clear", false, false);
        clear.Click += (_, _) =>
        {
            strokes.Clear();
            canvas.Children.Clear();
            canvas.Children.Add(line);
            name.Text = string.Empty;
        };
        Button ok = DialogButton("Use signature", true, false);
        ok.Click += (_, _) =>
        {
            if (tabs.SelectedIndex == 1)
            {
                if (string.IsNullOrWhiteSpace(name.Text))
                    return;
                result = PdfSignature.FromName(name.Text);
            }
            else
            {
                if (!strokes.Any(s => s.Count > 0))
                    return;
                result = PdfSignature.FromStrokes(strokes.Select(s => (IReadOnlyList<PdfPoint>)s).ToList());
            }
            window.Close();
        };
        Button cancel = DialogButton("Cancel", false, true);
        cancel.Click += (_, _) => window.Close();
        row.Children.Add(clear);
        row.Children.Add(ok);
        row.Children.Add(cancel);
        window.Content = panel;
        window.ShowDialog();
        return result;
    }

    /// <summary>Asks for a file to open; null when canceled.</summary>
    public static string? OpenFile(DependencyObject? owner, string title, string filter = "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*")
    {
        if (OperatingSystem.IsWindows())
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
            return dialog.ShowDialog(OwnerWindow(owner)) == true ? dialog.FileName : null;
        }
        return FileBrowser(owner, title, null, filter, save: false);
    }

    /// <summary>Asks for a file to save; null when canceled.</summary>
    public static string? SaveFile(DependencyObject? owner, string title, string? fileName, string filter = "PDF documents (*.pdf)|*.pdf|All files (*.*)|*.*")
    {
        if (OperatingSystem.IsWindows())
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = title, Filter = filter, FileName = fileName != null ? System.IO.Path.GetFileName(fileName) : string.Empty };
            if (fileName != null && System.IO.Path.GetDirectoryName(fileName) is { Length: > 0 } dir)
                dialog.InitialDirectory = dir;
            return dialog.ShowDialog(OwnerWindow(owner)) == true ? dialog.FileName : null;
        }
        return FileBrowser(owner, title, fileName, filter, save: true);
    }

    /// <summary>A file browser of WPF controls (folders and files of a filter; a name box to save).</summary>
    private static string? FileBrowser(DependencyObject? owner, string title, string? fileName, string filter, bool save)
    {
        string[] parts = filter.Split('|');
        var patterns = new List<(string Name, string[] Patterns)>();
        for (int i = 0; i + 1 < parts.Length; i += 2)
            patterns.Add((parts[i], parts[i + 1].Split(';', StringSplitOptions.RemoveEmptyEntries)));
        if (patterns.Count == 0)
            patterns.Add(("All files", ["*.*"]));

        string folder = fileName != null && System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(fileName)) is { } d && Directory.Exists(d)
            ? d : s_lastFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (!Directory.Exists(folder))
            folder = Environment.CurrentDirectory;

        Window window = NewWindow(owner, title);
        window.SizeToContent = SizeToContent.Manual;
        window.Width = 560;
        window.Height = 460;
        window.ResizeMode = ResizeMode.CanResize;
        string? result = null;
        var path = new TextBox { Margin = new Thickness(0, 0, 6, 0) };
        var up = DialogButton("Up", false, false);
        var list = new ListBox { Margin = new Thickness(0, 8, 0, 8) };
        var name = new TextBox { Text = fileName != null ? System.IO.Path.GetFileName(fileName) : string.Empty, Margin = new Thickness(0, 0, 6, 0) };
        var types = new ComboBox { Width = 170, ItemsSource = patterns.Select(p => p.Name).ToList(), SelectedIndex = 0 };

        void Fill()
        {
            path.Text = folder;
            list.Items.Clear();
            try
            {
                foreach (string dir in Directory.GetDirectories(folder).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                {
                    string n = System.IO.Path.GetFileName(dir);
                    if (!n.StartsWith('.'))
                        list.Items.Add(new ListBoxItem { Content = n + System.IO.Path.DirectorySeparatorChar, Tag = dir });
                }
                string[] pats = patterns[Math.Max(0, types.SelectedIndex)].Patterns;
                foreach (string file in pats.SelectMany(p => Directory.GetFiles(folder, p)).Distinct().OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                    list.Items.Add(new ListBoxItem { Content = System.IO.Path.GetFileName(file), Tag = file });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                list.Items.Add(new ListBoxItem { Content = e.Message, IsEnabled = false });
            }
        }
        void Accept()
        {
            string candidate = name.Text.Trim();
            if (candidate.Length == 0)
                return;
            string full = System.IO.Path.IsPathRooted(candidate) ? candidate : System.IO.Path.Combine(folder, candidate);
            if (Directory.Exists(full))
            {
                folder = full;
                name.Text = string.Empty;
                Fill();
                return;
            }
            if (save)
            {
                string first = patterns[Math.Max(0, types.SelectedIndex)].Patterns[0];
                if (!System.IO.Path.HasExtension(full) && first.StartsWith("*.") && first != "*.*")
                    full += first.Substring(1);
                if (File.Exists(full) && Show(window, title, $"{System.IO.Path.GetFileName(full)} exists. Replace it?", PdfDialogButtons.YesNo) != true)
                    return;
            }
            else if (!File.Exists(full))
            {
                return;
            }
            result = full;
            s_lastFolder = System.IO.Path.GetDirectoryName(full);
            window.Close();
        }
        up.Click += (_, _) =>
        {
            if (Directory.GetParent(folder) is { } parent)
            {
                folder = parent.FullName;
                Fill();
            }
        };
        path.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Directory.Exists(path.Text))
            {
                folder = path.Text;
                Fill();
            }
        };
        types.SelectionChanged += (_, _) => Fill();
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: string p } && File.Exists(p))
                name.Text = System.IO.Path.GetFileName(p);
        };
        list.MouseDoubleClick += (_, _) =>
        {
            if (list.SelectedItem is ListBoxItem { Tag: string p })
            {
                if (Directory.Exists(p))
                {
                    folder = p;
                    Fill();
                }
                else
                {
                    name.Text = System.IO.Path.GetFileName(p);
                    Accept();
                }
            }
        };
        name.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                Accept();
        };

        var top = new DockPanel();
        DockPanel.SetDock(up, Dock.Right);
        top.Children.Add(up);
        top.Children.Add(path);
        var bottom = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(types, Dock.Right);
        bottom.Children.Add(types);
        bottom.Children.Add(name);
        StackPanel row = ButtonRow();
        Button ok = DialogButton(save ? "Save" : "Open", true, false);
        ok.Click += (_, _) => Accept();
        Button cancel = DialogButton("Cancel", false, true);
        cancel.Click += (_, _) => window.Close();
        row.Children.Add(ok);
        row.Children.Add(cancel);
        var panel = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(row, Dock.Bottom);
        DockPanel.SetDock(bottom, Dock.Bottom);
        panel.Children.Add(top);
        panel.Children.Add(row);
        panel.Children.Add(bottom);
        panel.Children.Add(list);
        window.Content = panel;
        Fill();
        window.Loaded += (_, _) => name.Focus();
        window.ShowDialog();
        return result;
    }

    /// <summary>Shows the document's properties: metadata, PDF version, pages, page size, file.</summary>
    public static void Properties(DependencyObject? owner, PdfDocument document, PdfViewerStrings? strings = null)
    {
        strings ??= new PdfViewerStrings();
        Window window = NewWindow(owner, strings.Get("Menu.Properties", "Document properties"));
        var grid = new Grid { Margin = new Thickness(18, 16, 18, 8) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Row(string key, string english, string? value)
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = new TextBlock { Text = strings.Get(key, english), Foreground = Brushes.Gray, Margin = new Thickness(0, 3, 16, 3) };
            var text = new TextBox
            {
                Text = string.IsNullOrWhiteSpace(value) ? "—" : value, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                TextWrapping = TextWrapping.Wrap, MaxWidth = 380, Margin = new Thickness(0, 3, 0, 3), Padding = new Thickness(0),
            };
            Grid.SetRow(label, row);
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 1);
            grid.Children.Add(label);
            grid.Children.Add(text);
        }
        string? fileName = document.FileName;
        long? fileSize = null;
        try
        {
            if (fileName != null && File.Exists(fileName))
                fileSize = new FileInfo(fileName).Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
        }
        Row("Properties.FileName", "File", fileName == null ? null : System.IO.Path.GetFileName(fileName) + (fileSize is long n ? $" ({AttachmentRow.FormatSize(n)})" : string.Empty));
        Row("Properties.Title", "Title", document.GetMetadata("Title"));
        Row("Properties.Author", "Author", document.GetMetadata("Author"));
        Row("Properties.Subject", "Subject", document.GetMetadata("Subject"));
        Row("Properties.Keywords", "Keywords", document.GetMetadata("Keywords"));
        Row("Properties.Creator", "Creator", document.GetMetadata("Creator"));
        Row("Properties.Producer", "Producer", document.GetMetadata("Producer"));
        Row("Properties.Created", "Created", FormatPdfDate(document.GetMetadata("CreationDate")));
        Row("Properties.Modified", "Modified", FormatPdfDate(document.GetMetadata("ModDate")));
        Row("Properties.Version", "PDF version", document.Version > 0 ? $"{document.Version / 10}.{document.Version % 10}" : null);
        Row("Properties.Pages", "Pages", document.PageCount.ToString(System.Globalization.CultureInfo.CurrentCulture));
        if (document.PageCount > 0)
        {
            PdfSize size = document.GetPageSize(0);
            Row("Properties.PageSize", "Page size", FormatPageSize(size.Width, size.Height));
        }
        var panel = new DockPanel();
        StackPanel buttons = ButtonRow();
        buttons.Margin = new Thickness(16, 4, 16, 16);
        Button ok = DialogButton("OK", true, true);
        ok.Click += (_, _) => window.Close();
        buttons.Children.Add(ok);
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(grid);
        window.Content = panel;
        window.ShowDialog();
    }

    /// <summary>A PDF date ("D:20240131120000+01'00'") in the current culture, or the text as is.</summary>
    internal static string? FormatPdfDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        string s = value.StartsWith("D:", StringComparison.Ordinal) ? value[2..] : value;
        string digits = new(s.TakeWhile(char.IsDigit).ToArray());
        if (digits.Length < 4)
            return value;
        int Part(int start, int length, int fallback) => digits.Length >= start + length ? int.Parse(digits.Substring(start, length), System.Globalization.CultureInfo.InvariantCulture) : fallback;
        try
        {
            var date = new DateTime(Part(0, 4, 1), Math.Max(1, Part(4, 2, 1)), Math.Max(1, Part(6, 2, 1)), Part(8, 2, 0), Part(10, 2, 0), Part(12, 2, 0));
            return date.ToString("g", System.Globalization.CultureInfo.CurrentCulture);
        }
        catch (ArgumentOutOfRangeException)
        {
            return value;
        }
    }

    /// <summary>A page size in millimeters and inches, with its paper name when it is a common one.</summary>
    internal static string FormatPageSize(double widthPoints, double heightPoints)
    {
        double wmm = widthPoints / 72 * 25.4, hmm = heightPoints / 72 * 25.4;
        string? name = null;
        foreach ((string n, double w, double h) in new[] { ("A3", 297.0, 420.0), ("A4", 210.0, 297.0), ("A5", 148.0, 210.0), ("Letter", 215.9, 279.4), ("Legal", 215.9, 355.6) })
        {
            if ((Math.Abs(wmm - w) < 2 && Math.Abs(hmm - h) < 2) || (Math.Abs(wmm - h) < 2 && Math.Abs(hmm - w) < 2))
                name = n;
        }
        var c = System.Globalization.CultureInfo.CurrentCulture;
        string text = string.Format(c, "{0:0} × {1:0} mm ({2:0.##} × {3:0.##} in)", wmm, hmm, widthPoints / 72, heightPoints / 72);
        return name != null ? $"{name}, {text}" : text;
    }

    private static string? s_lastFolder;

    private static Window? OwnerWindow(DependencyObject? owner) => owner as Window ?? (owner != null ? Window.GetWindow(owner) : null);

    private static Window NewWindow(DependencyObject? owner, string title)
    {
        var window = new Window
        {
            Title = title,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        Window? ownerWindow = OwnerWindow(owner);
        if (ownerWindow != null && ownerWindow.IsLoaded)
            window.Owner = ownerWindow;
        else
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window;
    }

    private static StackPanel ButtonRow() => new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };

    private static Button DialogButton(string text, bool isDefault, bool isCancel) => new()
    {
        Content = text, IsDefault = isDefault, IsCancel = isCancel, MinWidth = 80, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 3, 10, 3),
    };
}
