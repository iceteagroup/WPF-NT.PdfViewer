// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PdfEngine;

namespace WpfNt.PdfViewer;

/// <summary>
/// A PDF viewer: a bar (menu, sidebar, zoom, hand and select; mode tabs; search, comments), a tool row per mode
/// (Annotate, Fill &amp; Sign, Redact, application modes), a sidebar (page thumbnails, outline, attachments), a search
/// and a comments panel, a floating page navigator, and the pages with text selection, links and form filling.
/// Everything is configurable (<see cref="Toolbar"/>), themable (<see cref="Theme"/>), with replaceable icons
/// (<see cref="Icons"/>) and texts (<see cref="Strings"/>). Rendering is PDFium's (<see cref="PdfViewController"/>);
/// the control works on every platform of WPF NT.
/// </summary>
public partial class PdfViewer : UserControl
{
    private readonly ObservableCollection<ThumbnailItem> _thumbnails = new();
    private bool _ownsDocument;
    private bool _updating;
    private bool _commentsDirty = true, _attachmentsDirty = true;
    private TextBox? _inlineEditor;
    private PdfChromeButton? _openAttachmentButton, _saveAttachmentButton, _addAttachmentButton, _removeAttachmentButton;
    private readonly Dictionary<int, string> _pageTexts = new();

    public PdfViewer()
    {
        InitializeComponent();
        Controller = PageView.Controller;
        ThumbnailList.ItemsSource = _thumbnails;

        Controller.DocumentChanged += (_, _) => OnDocumentChanged();
        Controller.CurrentPageChanged += (_, _) => UpdatePage();
        Controller.ZoomChanged += (_, _) => UpdateZoom();
        Controller.LayoutChanged += (_, _) => UpdateZoom();
        Controller.RotationChanged += (_, _) => { foreach (ThumbnailItem t in _thumbnails) t.Invalidate(); };
        Controller.ScrollChanged += (_, _) => UpdateScrollBars();
        Controller.HistoryChanged += (_, _) => UpdateCommands();
        Controller.UndoChanged += (_, _) => UpdateCommands();
        Controller.SelectionChanged += (_, _) => UpdateCommands();
        Controller.SelectedAnnotationChanged += (_, _) => UpdateCommands();
        Controller.PendingRedactionsChanged += (_, _) => UpdateCommands();
        Controller.ToolChanged += (_, _) =>
        {
            if (Controller.Tool != PdfTool.Select)
                _markText = false;
            UpdateChromeState();
        };
        Controller.SearchChanged += (_, _) =>
        {
            UpdateSearchStatus();
            RefreshSearchResults();
        };
        Controller.ThumbnailRendered += (_, page) =>
        {
            if (page < _thumbnails.Count)
                _thumbnails[page].Refresh(true);
        };
        Controller.AnnotationsChanged += (_, page) =>
        {
            _commentsDirty = _attachmentsDirty = true;
            _pageTexts.Remove(page);
            RefreshPanels();
            if (page < _thumbnails.Count)
                _thumbnails[page].Invalidate();
        };
        Controller.TextInputRequested += OnTextInputRequested;
        Controller.SignatureRequested += OnSignatureRequested;
        Controller.AnnotationActivated += (_, a) => EditAnnotation(a);
        Controller.ErrorOccurred += (_, e) => PdfDialogs.Show(this, Strings.Get("Viewer.Title", "PDF viewer"), e.Message);
        Controller.LinkClicked += OnLinkClicked;
        Controller.TextFieldFocusChanged += OnTextFieldFocusChanged;
        Controller.NamedActionRequested += (_, action) =>
        {
            if (action == "Print")
                Print();
        };
        PageView.ScrollChanged += (_, _) => UpdateScrollBars();

        // The proxy's own editing never runs: keys and text go to the focused form field.
        InputProxy.PreviewKeyDown += (_, e) => e.Handled = PageView.HandleKey(e) || e.Key is Key.Back or Key.Delete or Key.Enter or Key.Tab or Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End;
        InputProxy.PreviewTextInput += (_, e) => { PageView.HandleText(e.Text); e.Handled = true; };

        PreviewKeyDown += OnPreviewKeyDown;
        InitializeChrome();
        OnDocumentChanged();
    }

    // ---- public API ----

    /// <summary>The view logic: zoom, navigation, tools, search, editing settings.</summary>
    public PdfViewController Controller { get; }

    /// <summary>The pages.</summary>
    public PdfPageView PagesView => PageView;

    /// <summary>The document shown, or null.</summary>
    public PdfDocument? Document => Controller.Document;

    /// <summary>The document changed (opened, closed).</summary>
    public event EventHandler? DocumentChanged;

    /// <summary>A link to a web address or a file was clicked. Set Handled to stop the viewer from opening it (after asking).</summary>
    public event EventHandler<PdfLinkClickedEventArgs>? LinkClicked;

    public static readonly DependencyProperty ShowToolbarProperty = DependencyProperty.Register(nameof(ShowToolbar), typeof(bool), typeof(PdfViewer),
        new PropertyMetadata(true, (d, e) => ((PdfViewer)d).RebuildChrome()));

    public static readonly DependencyProperty ShowSidebarProperty = DependencyProperty.Register(nameof(ShowSidebar), typeof(bool), typeof(PdfViewer),
        new PropertyMetadata(true, (d, e) => ((PdfViewer)d).OnShowSidebarChanged((bool)e.NewValue)));

    public static readonly DependencyProperty AllowEditingProperty = DependencyProperty.Register(nameof(AllowEditing), typeof(bool), typeof(PdfViewer),
        new PropertyMetadata(true, (d, e) => ((PdfViewer)d).OnAllowEditingChanged((bool)e.NewValue)));

    /// <summary>Shows the bar and the tool row (default true).</summary>
    public bool ShowToolbar
    {
        get => (bool)GetValue(ShowToolbarProperty);
        set => SetValue(ShowToolbarProperty, value);
    }

    /// <summary>
    /// Obsolete: use <see cref="Modes"/>. True offers every mode (<see cref="PdfModes.All"/>, the default), false none
    /// (a pure viewer without tabs).
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public bool ShowEditToolbar
    {
        get => Toolbar.Modes != PdfModes.None;
        set => Toolbar.Modes = value ? PdfModes.All : PdfModes.None;
    }

    /// <summary>Shows the sidebar (default true; <see cref="PdfFeatures.Sidebar"/> must be on).</summary>
    public bool ShowSidebar
    {
        get => (bool)GetValue(ShowSidebarProperty);
        set => SetValue(ShowSidebarProperty, value);
    }

    /// <summary>Allows the modes (tabs and tool rows) and annotation changes (default true). False: a pure viewer.</summary>
    public bool AllowEditing
    {
        get => (bool)GetValue(AllowEditingProperty);
        set => SetValue(AllowEditingProperty, value);
    }

    /// <summary>The panel shown: a sidebar panel (pages, outline, attachments), or the comments panel on the right.</summary>
    public PdfSidebarPanel SidebarPanel
    {
        get => _rightPanel == PdfRightPanel.Comments ? PdfSidebarPanel.Comments : _sidebarPanel;
        set
        {
            if (value == PdfSidebarPanel.Comments)
            {
                ShowRightPanel(PdfRightPanel.Comments);
                return;
            }
            if (_rightPanel == PdfRightPanel.Comments)
                ShowRightPanel(PdfRightPanel.None);
            SelectSidebarPanel(value);
        }
    }

    /// <summary>Opens a PDF file, asking for its password when it has one. Returns false when it was not opened.</summary>
    public bool Open(string path)
    {
        try
        {
            return Open(File.ReadAllBytes(path), path);
        }
        catch (IOException e)
        {
            PdfDialogs.Show(this, Strings.Get("Menu.Open", "Open"), e.Message);
            return false;
        }
    }

    /// <summary>Opens a PDF document from a stream (read whole), asking for its password when it has one.</summary>
    public bool Open(Stream stream, string? fileName = null)
    {
        var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Open(buffer.ToArray(), fileName);
    }

    private bool Open(byte[] data, string? fileName)
    {
        if (!ConfirmClose())
            return false;
        string? password = null;
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                PdfDocument document = PdfDocument.Load(data, password, fileName);
                SetDocument(document, owns: true);
                return true;
            }
            catch (PdfPasswordException)
            {
                password = PdfDialogs.Prompt(this, "Password", attempt == 0
                    ? $"{System.IO.Path.GetFileName(fileName ?? "The document")} is protected. Enter its password:"
                    : "The password is wrong. Enter the password:", password: true);
                if (password == null)
                    return false;
            }
            catch (PdfException e)
            {
                PdfDialogs.Show(this, Strings.Get("Menu.Open", "Open"), e.Message);
                return false;
            }
        }
    }

    /// <summary>Shows a document. With <paramref name="owns"/>, the viewer disposes it when another one is shown or on <see cref="Close"/>.</summary>
    public void SetDocument(PdfDocument? document, bool owns = false)
    {
        PdfDocument? old = Controller.Document;
        bool ownedOld = _ownsDocument;
        if (old != null)
        {
            old.ModifiedChanged -= OnModifiedChanged;
            old.AttachmentsChanged -= OnAttachmentsChanged;
        }
        Controller.Document = document;
        _ownsDocument = owns && document != null;
        if (document != null)
        {
            document.ModifiedChanged += OnModifiedChanged;
            document.AttachmentsChanged += OnAttachmentsChanged;
        }
        if (ownedOld && old != null && old != document)
            old.Dispose();
    }

    /// <summary>Closes the document (asks to save changes).</summary>
    public bool Close()
    {
        if (!ConfirmClose())
            return false;
        SetDocument(null);
        return true;
    }

    /// <summary>Saves the document to its file (or asks for one). Returns false when not saved.</summary>
    public bool Save()
    {
        if (Document == null)
            return false;
        if (Document.FileName == null)
            return SaveAs();
        return SaveTo(Document.FileName);
    }

    /// <summary>Saves the document to a file chosen by the user.</summary>
    public bool SaveAs()
    {
        if (Document == null)
            return false;
        string? path = PdfDialogs.SaveFile(this, "Save as", Document.FileName ?? "document.pdf");
        return path != null && SaveTo(path);
    }

    /// <summary>Saves the document to a file.</summary>
    public bool SaveTo(string path)
    {
        if (Document == null)
            return false;
        try
        {
            Document.Save(path);
            UpdateTitle();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PdfException)
        {
            PdfDialogs.Show(this, Strings.Get("Menu.Save", "Save"), e.Message);
            return false;
        }
    }

    /// <summary>Prints the document with the print dialog (where the platform prints).</summary>
    public void Print()
    {
        if (Document == null)
            return;
        if (!Document.CanPrint)
        {
            PdfDialogs.Show(this, Strings.Get("Menu.Print", "Print"), Strings.Get("Print.NotAllowed", "The document does not allow printing."));
            return;
        }
        try
        {
            var dialog = new PrintDialog { UserPageRangeEnabled = true };
            if (dialog.ShowDialog() != true)
                return;
            var size = new Size(dialog.PrintableAreaWidth > 0 ? dialog.PrintableAreaWidth : 816, dialog.PrintableAreaHeight > 0 ? dialog.PrintableAreaHeight : 1056);
            dialog.PrintDocument(new PdfDocumentPaginator(Document, size), System.IO.Path.GetFileName(Document.FileName ?? "PDF document"));
        }
        catch (Exception e) when (e is NotSupportedException or NotImplementedException or InvalidOperationException or PlatformNotSupportedException)
        {
            PdfDialogs.Show(this, Strings.Get("Menu.Print", "Print"), Strings.Get("Print.NotAvailable", "Printing is not available on this platform."));
        }
    }

    private bool ConfirmClose()
    {
        if (Document is not { IsModified: true } doc)
            return true;
        bool? answer = PdfDialogs.Show(this, "PDF viewer",
            $"Save the changes to {System.IO.Path.GetFileName(doc.FileName ?? "the document")}?", PdfDialogButtons.YesNoCancel);
        return answer switch
        {
            true => Save(),
            false => true,
            _ => false,
        };
    }

    // ---- document state ----

    private void OnDocumentChanged()
    {
        PdfDocument? doc = Document;
        EmptyText.Visibility = doc == null ? Visibility.Visible : Visibility.Collapsed;
        _thumbnails.Clear();
        _pageTexts.Clear();
        double scale = 1;
        try
        {
            scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        }
        catch (InvalidOperationException)
        {
        }
        if (doc != null)
        {
            for (int i = 0; i < doc.PageCount; i++)
                _thumbnails.Add(new ThumbnailItem(Controller, i, doc.GetPage(i).Label, doc.GetPageSize(i)) { DeviceScale = scale });
        }
        BuildOutline();
        _commentsDirty = _attachmentsDirty = true;
        RefreshPanels();
        ClearSearchBox();
        LayoutPanes();
        UpdatePage();
        UpdateZoom();
        UpdateCommands();
        UpdateScrollBars();
        UpdateTitle();
        DocumentChanged?.Invoke(this, EventArgs.Empty);
    }

    // The visible panels follow the document's changes.
    private void RefreshPanels()
    {
        if (_rightPanel == PdfRightPanel.Comments && _commentsDirty)
            RefreshComments();
        if (_sidebarPanel == PdfSidebarPanel.Attachments && _attachmentsDirty)
            RefreshAttachments();
    }

    private void OnModifiedChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(() =>
    {
        UpdateTitle();
        UpdateCommands();
    }));

    private void OnAttachmentsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(() =>
    {
        _attachmentsDirty = true;
        RefreshAttachments();
    }));

    /// <summary>A title for the window: the document's title or file name, with an asterisk when modified.</summary>
    public string DocumentTitle
    {
        get
        {
            if (Document == null)
                return string.Empty;
            string title = Document.Title;
            if (string.IsNullOrWhiteSpace(title))
                title = System.IO.Path.GetFileName(Document.FileName ?? "Untitled");
            return Document.IsModified ? title + " *" : title;
        }
    }

    /// <summary>Raised when <see cref="DocumentTitle"/> changes.</summary>
    public event EventHandler? DocumentTitleChanged;

    private void UpdateTitle() => DocumentTitleChanged?.Invoke(this, EventArgs.Empty);

    private void UpdatePage()
    {
        int count = Controller.PageCount;
        int current = Controller.CurrentPageIndex;
        PageCountText.Text = string.Format(CultureInfo.CurrentCulture, Strings["Page.Of"], count);
        if (!PageBox.IsKeyboardFocused)
            PageBox.Text = count == 0 ? string.Empty : Document!.GetPage(Math.Clamp(current, 0, count - 1)).Label;
        if (count > 0 && current < _thumbnails.Count && ThumbnailList.SelectedIndex != current)
        {
            _updating = true;
            ThumbnailList.SelectedIndex = current;
            ThumbnailList.ScrollIntoView(_thumbnails[current]);
            _updating = false;
        }
        PreviousButton.IsEnabled = count > 0 && current > 0;
        NextButton.IsEnabled = count > 0 && current < count - 1;
        if (Controller.ZoomMode == PdfZoomMode.FitPage)
            UpdateZoom();
    }

    private void UpdateCommands()
    {
        UpdatePage();
        UpdateAttachmentButtons();
        UpdateChromeState();
    }

    private void UpdateScrollBars()
    {
        bool open = Document != null;
        double viewW = Controller.ViewportSize.Width, viewH = Controller.ViewportSize.Height;
        double maxY = Math.Max(0, Controller.ExtentHeight - viewH), maxX = Math.Max(0, Controller.ExtentWidth - viewW);
        VerticalBar.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        VerticalBar.Maximum = maxY;
        VerticalBar.ViewportSize = viewH;
        VerticalBar.LargeChange = Math.Max(1, viewH * 0.9);
        VerticalBar.SmallChange = Controller.LineSize;
        VerticalBar.Value = Controller.ScrollY;
        VerticalBar.IsEnabled = maxY > 0;
        HorizontalBar.Visibility = open && maxX > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        HorizontalBar.Maximum = maxX;
        HorizontalBar.ViewportSize = viewW;
        HorizontalBar.LargeChange = Math.Max(1, viewW * 0.9);
        HorizontalBar.SmallChange = Controller.LineSize;
        HorizontalBar.Value = Controller.ScrollX;
    }

    private void OnScrollBar(object sender, ScrollEventArgs e) => Controller.SetScroll(HorizontalBar.Value, VerticalBar.Value);

    // ---- bar actions ----

    private void OnShowSidebarChanged(bool show)
    {
        if (show && _phone && _rightPanel != PdfRightPanel.None)
            _rightPanel = PdfRightPanel.None;
        LayoutPanes();
        UpdateChromeState();
    }

    private void OnAllowEditingChanged(bool allow)
    {
        Controller.AllowAnnotationDeletion = allow;
        if (!allow)
            Controller.Mode = PdfViewerMode.View;
        RebuildChrome();
    }

    private void OpenWithDialog()
    {
        string? path = PdfDialogs.OpenFile(this, Strings.Get("Menu.Open", "Open"));
        if (path != null)
            Open(path);
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => Controller.PreviousPage();
    private void OnNext(object sender, RoutedEventArgs e) => Controller.NextPage();

    private void OnPageBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            GoToPageBox();
            PageView.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PageView.Focus();
            UpdatePage();
            e.Handled = true;
        }
    }

    private void OnPageBoxLostFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdatePage();

    private void GoToPageBox()
    {
        if (Document == null)
            return;
        string text = PageBox.Text.Trim();
        // A page label ("iv", "A-3"), else a page number.
        for (int i = 0; i < Document.PageCount; i++)
        {
            if (string.Equals(Document.GetPage(i).Label, text, StringComparison.CurrentCultureIgnoreCase))
            {
                Controller.GoToPage(i);
                return;
            }
        }
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int number))
            Controller.GoToPage(Math.Clamp(number - 1, 0, Document.PageCount - 1));
        UpdatePage();
    }

    private void AskCustomStamp()
    {
        string? text = PdfDialogs.Prompt(this, Strings.Get("Stamp.CustomTitle", "Custom stamp"), Strings.Get("Stamp.CustomText", "Text of the stamp:"), Controller.CustomStampText);
        if (!string.IsNullOrWhiteSpace(text))
            Controller.CustomStampText = text.Trim().ToUpper(CultureInfo.CurrentCulture);
    }

    private void NewSignature()
    {
        PdfSignature? signature = PdfDialogs.SignaturePad(this);
        if (signature == null)
            return;
        Controller.Signature = signature;
        Controller.Tool = PdfTool.Signature;
    }

    private void OnSignatureRequested(object? sender, (int PageIndex, PdfRect Area) request)
    {
        PdfSignature? signature = PdfDialogs.SignaturePad(this);
        if (signature == null)
            return;
        Controller.Signature = signature;
        Controller.PlaceSignature(request.PageIndex, request.Area);
    }

    // ---- text input on the page (Text tool) and notes ----

    private void OnTextInputRequested(object? sender, PdfTextInputRequest request)
    {
        if (request.Kind == PdfTextInputKind.Note)
        {
            string? text = PdfDialogs.Prompt(this, "Comment", "Text of the comment:", multiline: true);
            Controller.CompleteTextInput(request, text);
            return;
        }
        CloseInlineEditor(commit: false);
        var editor = new TextBox
        {
            AcceptsReturn = true,
            MinWidth = request.Bounds.Width,
            MinHeight = request.Bounds.Height,
            FontSize = Math.Max(6, request.FontSize),
            Foreground = new SolidColorBrush(PdfPageView.ToColor(Controller.TextColor)),
            Background = new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
            Padding = new Thickness(0),
            Tag = request,
            ToolTip = "Enter: done; Shift+Enter: new line; Esc: cancel",
        };
        Canvas.SetLeft(editor, request.Bounds.X - 2);
        Canvas.SetTop(editor, request.Bounds.Y - 2);
        editor.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CloseInlineEditor(commit: false);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                CloseInlineEditor(commit: true);
                e.Handled = true;
            }
        };
        editor.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_inlineEditor == editor)
                CloseInlineEditor(commit: true);
        }));
        _inlineEditor = editor;
        EditorLayer.Children.Add(editor);
        Dispatcher.BeginInvoke(new Action(() => editor.Focus()), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void CloseInlineEditor(bool commit)
    {
        TextBox? editor = _inlineEditor;
        if (editor == null)
            return;
        _inlineEditor = null;
        EditorLayer.Children.Remove(editor);
        Controller.CompleteTextInput((PdfTextInputRequest)editor.Tag, commit ? editor.Text : null);
        PageView.Focus();
    }

    // ---- form fields on touch devices: the input proxy brings up the on-screen keyboard ----

    private void OnTextFieldFocusChanged(object? sender, PdfTextFieldFocusEventArgs e)
    {
        if (e.Focused)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (Controller.IsTextFieldFocused)
                    InputProxy.Focus();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }
        else if (InputProxy.IsKeyboardFocused)
        {
            PageView.Focus();
        }
    }

    // ---- links ----

    private void OnLinkClicked(object? sender, PdfLinkClickedEventArgs e)
    {
        LinkClicked?.Invoke(this, e);
        if (e.Handled)
            return;
        e.Handled = true;
        if (PdfDialogs.Show(this, Strings.Get("Link.Open", "Open link"), string.Format(CultureInfo.CurrentCulture, Strings.Get("Link.Confirm", "Open {0}?"), e.Uri), PdfDialogButtons.OkCancel) != true)
            return;
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException or FileNotFoundException)
        {
            PdfDialogs.Show(this, Strings.Get("Link.Open", "Open link"), ex.Message);
        }
    }

    // ---- keyboard shortcuts ----

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Windows)) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Escape && _popups.Count > 0) { ClosePopups(); e.Handled = true; }
        else if (key == Key.Escape && _rightPanel != PdfRightPanel.None && RightPane.IsKeyboardFocusWithin) { ShowRightPanel(PdfRightPanel.None); e.Handled = true; }
        else if (ctrl && key == Key.O && Toolbar.Has(PdfFeatures.Open)) { OpenWithDialog(); e.Handled = true; }
        else if (ctrl && key == Key.S && Document != null && Toolbar.Has(PdfFeatures.Save)) { if (shift) SaveAs(); else Save(); e.Handled = true; }
        else if (ctrl && key == Key.P && Document != null && Toolbar.Has(PdfFeatures.Print)) { Print(); e.Handled = true; }
        else if (ctrl && key == Key.F && Document != null && Toolbar.Has(PdfFeatures.Search)) { FocusSearch(); e.Handled = true; }
        else if (key == Key.F3 && Document != null) { if (shift) Controller.FindPrevious(); else Controller.FindNext(); e.Handled = true; }
        else if (key == Key.F4 && HasSidebar) { ShowSidebar = !ShowSidebar; e.Handled = true; }
        else if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 && key == Key.Left) { Controller.GoBack(); e.Handled = true; }
        else if ((Keyboard.Modifiers & ModifierKeys.Alt) != 0 && key == Key.Right) { Controller.GoForward(); e.Handled = true; }
    }

    // ---- search ----

    private void FocusSearch()
    {
        ShowRightPanel(PdfRightPanel.Search);
        UpdateLayout();
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.SelectAll();
    }

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (Controller.SearchText != SearchBox.Text)
                StartSearch();
            else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
                Controller.FindPrevious();
            else
                Controller.FindNext();
            e.Handled = true;
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        SearchPlaceholder.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (SearchBox.Text.Length == 0)
            Controller.ClearSearch();
    }

    private void OnSearchOption(object sender, RoutedEventArgs e)
    {
        if (sender is PdfChromeButton b)
            b.IsChecked = b.IsChecked != true;
        if (SearchBox.Text.Length > 0)
            StartSearch();
    }

    private void StartSearch() => Controller.Search(SearchBox.Text, MatchCaseBox.IsChecked == true, WholeWordBox.IsChecked == true);

    /// <summary>Searches the document and shows the first result (an empty text clears the search).</summary>
    public void Search(string text, bool matchCase = false, bool wholeWord = false)
    {
        SearchBox.Text = text;
        MatchCaseBox.IsChecked = matchCase;
        WholeWordBox.IsChecked = wholeWord;
        if (text.Length > 0)
            StartSearch();
        else
            Controller.ClearSearch();
    }

    /// <summary>Shows or hides the search panel.</summary>
    public bool ShowSearch
    {
        get => _rightPanel == PdfRightPanel.Search;
        set => ShowRightPanel(value ? PdfRightPanel.Search : _rightPanel == PdfRightPanel.Search ? PdfRightPanel.None : _rightPanel);
    }

    private void OnFindNext(object sender, RoutedEventArgs e)
    {
        if (Controller.SearchText != SearchBox.Text)
            StartSearch();
        else
            Controller.FindNext();
    }

    private void OnFindPrevious(object sender, RoutedEventArgs e)
    {
        if (Controller.SearchText != SearchBox.Text)
            StartSearch();
        else
            Controller.FindPrevious();
    }

    private void ClearSearchBox()
    {
        SearchBox.Text = string.Empty;
        Controller.ClearSearch();
        UpdateSearchStatus();
        RefreshSearchResults();
    }

    private void UpdateSearchStatus()
    {
        int count = Controller.SearchResults.Count;
        if (Controller.SearchText.Length == 0)
            SearchStatus.Text = string.Empty;
        else if (count == 0)
            SearchStatus.Text = Controller.IsSearching ? "…" : Strings["Search.None"];
        else
            SearchStatus.Text = string.Format(CultureInfo.CurrentCulture, Strings["Search.Count"], Controller.CurrentSearchIndex + 1, count) + (Controller.IsSearching ? "…" : string.Empty);
        FindNextButton.IsEnabled = FindPreviousButton.IsEnabled = count > 0;
        if (SearchResultList.Items.Count > 0 && Controller.CurrentSearchIndex >= 0 && Controller.CurrentSearchIndex < SearchResultList.Items.Count
            && SearchResultList.SelectedIndex != Controller.CurrentSearchIndex)
        {
            _updating = true;
            SearchResultList.SelectedIndex = Controller.CurrentSearchIndex;
            SearchResultList.ScrollIntoView(SearchResultList.SelectedItem);
            _updating = false;
        }
    }

    private string PageText(int page)
    {
        if (!_pageTexts.TryGetValue(page, out string? text))
            _pageTexts[page] = text = Document!.GetPage(page).GetText();
        return text;
    }

    // The results: the page and the words around each hit (at most 500).
    private void RefreshSearchResults()
    {
        if (_rightPanel != PdfRightPanel.Search || Document == null)
        {
            if (SearchResultList.Items.Count > 0)
                SearchResultList.ItemsSource = null;
            return;
        }
        IReadOnlyList<PdfSearchResult> results = Controller.SearchResults;
        if (SearchResultList.ItemsSource is List<SearchResultItem> shown && shown.Count == Math.Min(500, results.Count))
        {
            UpdateSearchStatus();
            return;
        }
        var items = new List<SearchResultItem>();
        string pageFormat = Strings.Get("Search.Page", "Page {0}");
        for (int i = 0; i < results.Count && i < 500; i++)
        {
            PdfSearchResult r = results[i];
            string text = PageText(r.PageIndex);
            int start = Math.Clamp(r.Start, 0, text.Length), end = Math.Clamp(r.Start + r.Count, start, text.Length);
            int from = Math.Max(0, start - 32), to = Math.Min(text.Length, end + 60);
            static string Clean(string s) => s.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ');
            string before = (from > 0 ? "…" : string.Empty) + Clean(text[from..start]).TrimStart();
            string after = Clean(text[end..to]).TrimEnd() + (to < text.Length ? "…" : string.Empty);
            items.Add(new SearchResultItem(i, string.Format(CultureInfo.CurrentCulture, pageFormat, Document.GetPage(r.PageIndex).Label),
                before, Clean(text[start..end]), after));
        }
        _updating = true;
        SearchResultList.ItemsSource = items;
        _updating = false;
        UpdateSearchStatus();
    }

    private void OnSearchResultSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || SearchResultList.SelectedItem is not SearchResultItem item)
            return;
        Controller.ShowSearchResult(item.Index);
        if (_phone)
            ShowRightPanel(PdfRightPanel.None);
    }

    // ---- sidebar ----

    private void OnThumbnailSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || ThumbnailList.SelectedItem is not ThumbnailItem item)
            return;
        if (item.PageIndex != Controller.CurrentPageIndex)
            Controller.GoToPage(item.PageIndex);
        if (_phone && ThumbnailList.IsMouseOver)
            ShowSidebar = false;
    }

    private void BuildOutline()
    {
        OutlineTree.Items.Clear();
        if (Document == null)
            return;
        void Add(ItemsControl parent, IReadOnlyList<PdfBookmark> items)
        {
            foreach (PdfBookmark b in items)
            {
                var item = new TreeViewItem { Header = b.Title, Tag = b, IsExpanded = b.IsOpen, ToolTip = b.Uri, Padding = new Thickness(2, 3, 2, 3) };
                item.SetResourceReference(ForegroundProperty, PdfViewerBrushes.Foreground);
                Add(item, b.Children);
                parent.Items.Add(item);
            }
        }
        Add(OutlineTree, Document.Bookmarks);
        if (Document.Bookmarks.Count == 0)
        {
            var none = new TreeViewItem { Header = Strings.Get("Sidebar.NoOutline", "No outline"), IsEnabled = false };
            none.SetResourceReference(ForegroundProperty, PdfViewerBrushes.Muted);
            OutlineTree.Items.Add(none);
        }
    }

    private void OnOutlineSelected(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem { Tag: PdfBookmark bookmark })
            return;
        if (bookmark.Destination != null)
            Controller.GoTo(bookmark.Destination);
        else if (bookmark.Uri != null)
            OnLinkClicked(this, new PdfLinkClickedEventArgs(bookmark.Uri));
    }

    private void RefreshComments()
    {
        _commentsDirty = false;
        CommentList.Items.Clear();
        if (Document == null)
            return;
        string pageFormat = Strings.Get("Search.Page", "Page {0}");
        for (int p = 0; p < Document.PageCount; p++)
        {
            IReadOnlyList<PdfAnnotation> annotations = Document.GetPage(p).Annotations;
            var comments = annotations.Where(a => a.IsComment).ToList();
            if (comments.Count == 0)
                continue;
            CommentList.Items.Add(new CommentPageHeader(p, string.Format(CultureInfo.CurrentCulture, pageFormat, Document.GetPage(p).Label)));
            // Threads: a comment, then its replies (In Reply To) indented.
            var byParent = comments.Where(a => a.InReplyToIndex >= 0).ToLookup(a => a.InReplyToIndex);
            void AddThread(PdfAnnotation a, int depth)
            {
                CommentList.Items.Add(new CommentItem(a, depth));
                if (depth < 8)
                {
                    foreach (PdfAnnotation reply in byParent[a.Index])
                        AddThread(reply, depth + 1);
                }
            }
            foreach (PdfAnnotation a in comments.Where(a => a.InReplyToIndex < 0 || !comments.Any(c => c.Index == a.InReplyToIndex)))
                AddThread(a, 0);
        }
        if (CommentList.Items.Count == 0)
            CommentList.Items.Add(new CommentPageHeader(-1, Strings["Comments.None"]));
        UpdateChromeState();
    }

    private void OnCommentSelected(object sender, SelectionChangedEventArgs e)
    {
        if (CommentList.SelectedItem is CommentItem item)
            Controller.ShowAnnotation(item.Annotation);
        else if (CommentList.SelectedItem is CommentPageHeader { PageIndex: >= 0 } header)
            Controller.GoToPage(header.PageIndex);
        UpdateChromeState();
    }

    private void OnCommentDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CommentList.SelectedItem is CommentItem item)
            EditAnnotation(item.Annotation);
    }

    private void OnEditComment(object sender, RoutedEventArgs e)
    {
        if (CommentList.SelectedItem is CommentItem item)
            EditAnnotation(item.Annotation);
    }

    private void OnDeleteComment(object sender, RoutedEventArgs e)
    {
        if (CommentList.SelectedItem is not CommentItem item || !AllowEditing)
            return;
        if (PdfDialogs.Show(this, Strings["Delete"], string.Format(CultureInfo.CurrentCulture, Strings.Get("Comments.DeleteConfirm", "Delete this {0}?"),
                item.Annotation.TypeName.ToLower(CultureInfo.CurrentCulture)), PdfDialogButtons.OkCancel) != true)
            return;
        Controller.SelectedAnnotation = item.Annotation;
        Controller.DeleteSelectedAnnotation();
    }

    private void EditAnnotation(PdfAnnotation annotation)
    {
        string header = string.IsNullOrEmpty(annotation.Author) ? annotation.TypeName : $"{annotation.TypeName} · {annotation.Author}";
        if (!AllowEditing)
        {
            PdfDialogs.Show(this, header, string.IsNullOrEmpty(annotation.Contents) ? "(no text)" : annotation.Contents);
            return;
        }
        string? text = PdfDialogs.Prompt(this, Strings["Comments"], header + ":", annotation.Contents, multiline: true);
        if (text != null && text != annotation.Contents)
            Controller.SetAnnotationContents(annotation, text);
    }

    private void RefreshAttachments()
    {
        _attachmentsDirty = false;
        var rows = new List<AttachmentRow>();
        if (Document != null)
        {
            rows.AddRange(Document.Attachments.Select(a => new AttachmentRow(a)));
            for (int p = 0; p < Document.PageCount; p++)
            {
                foreach (PdfAnnotation a in Document.GetPage(p).Annotations)
                {
                    if (a.Attachment != null)
                        rows.Add(new AttachmentRow(a.Attachment));
                }
            }
        }
        AttachmentList.ItemsSource = rows;
        UpdateAttachmentButtons();
    }

    private void UpdateAttachmentButtons()
    {
        bool attachment = AttachmentList.SelectedItem is AttachmentRow;
        if (_openAttachmentButton != null)
            _openAttachmentButton.IsEnabled = attachment;
        if (_saveAttachmentButton != null)
            _saveAttachmentButton.IsEnabled = attachment;
        if (_addAttachmentButton != null)
            _addAttachmentButton.IsEnabled = Document != null && AllowEditing;
        if (_removeAttachmentButton != null)
            _removeAttachmentButton.IsEnabled = AllowEditing && AttachmentList.SelectedItem is AttachmentRow { Attachment.PageIndex: < 0 };
    }

    private void OnAttachmentSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateAttachmentButtons();

    private void SaveAttachment()
    {
        if (AttachmentList.SelectedItem is not AttachmentRow row)
            return;
        string title = Strings.Get("Attachments.SaveAs", "Save as…");
        string? path = PdfDialogs.SaveFile(this, title, row.Name, "All files (*.*)|*.*");
        if (path == null)
            return;
        try
        {
            row.Attachment.SaveTo(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PdfDialogs.Show(this, title, ex.Message);
        }
    }

    private void OnAttachmentDoubleClick(object sender, MouseButtonEventArgs e) => OpenAttachment();

    private void OpenAttachment()
    {
        if (AttachmentList.SelectedItem is not AttachmentRow row)
            return;
        string title = Strings.Get("Attachments.Open", "Open");
        if (PdfDialogs.Show(this, title, string.Format(CultureInfo.CurrentCulture, Strings.Get("Attachments.OpenConfirm",
                "Open {0}? Files from documents can be harmful: open only those you trust."), row.Name), PdfDialogButtons.OkCancel) != true)
            return;
        try
        {
            string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PdfViewer", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string path = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(row.Name));
            row.Attachment.SaveTo(path);
            if (string.Equals(System.IO.Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
                Open(path);
            else
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            PdfDialogs.Show(this, title, ex.Message);
        }
    }

    private void AddAttachment()
    {
        if (Document == null)
            return;
        string title = Strings.Get("Attachments.Add", "Attach a file…");
        string? path = PdfDialogs.OpenFile(this, title, "All files (*.*)|*.*");
        if (path == null)
            return;
        try
        {
            Document.AddAttachment(System.IO.Path.GetFileName(path), File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfException)
        {
            PdfDialogs.Show(this, title, ex.Message);
        }
    }

    private void RemoveAttachment()
    {
        if (Document == null || AttachmentList.SelectedItem is not AttachmentRow { Attachment.PageIndex: < 0 } row)
            return;
        string title = Strings.Get("Attachments.Remove", "Remove");
        if (PdfDialogs.Show(this, title, string.Format(CultureInfo.CurrentCulture, Strings.Get("Attachments.RemoveConfirm", "Remove {0} from the document?"), row.Name),
                PdfDialogButtons.OkCancel) != true)
            return;
        try
        {
            Document.RemoveAttachment(row.Attachment);
        }
        catch (PdfException ex)
        {
            PdfDialogs.Show(this, title, ex.Message);
        }
    }
}

/// <summary>The panels: pages, outline and attachments in the sidebar; comments on the right.</summary>
public enum PdfSidebarPanel
{
    Thumbnails, Outline, Attachments, Comments,
}
