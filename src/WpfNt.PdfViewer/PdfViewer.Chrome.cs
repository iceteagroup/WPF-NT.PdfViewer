// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using PdfEngine;

namespace WpfNt.PdfViewer;

// The chrome: the bar (menu, sidebar, zoom, tools | mode tabs | search, comments), the tool row of the active mode,
// menus and drop-downs (drawn in the overlay layer), the theme brushes and the phone layout.
public partial class PdfViewer
{
    /// <summary>Below this width the viewer uses its phone layout.</summary>
    public const double PhoneWidth = 600;

    private static readonly (string Key, string English, Color Color)[] s_palette =
    [
        ("Color.Red", "Red", Color.FromRgb(220, 38, 38)), ("Color.Orange", "Orange", Color.FromRgb(234, 88, 12)),
        ("Color.Yellow", "Yellow", Color.FromRgb(255, 221, 0)), ("Color.Green", "Green", Color.FromRgb(22, 163, 74)),
        ("Color.Blue", "Blue", Color.FromRgb(37, 99, 235)), ("Color.Purple", "Purple", Color.FromRgb(147, 51, 234)),
        ("Color.Black", "Black", Color.FromRgb(0, 0, 0)), ("Color.Navy", "Navy", Color.FromRgb(23, 37, 84)),
    ];

    private static readonly double[] s_inkWidths = [0.5, 1, 2, 3, 5, 8, 12];
    private static readonly double[] s_fontSizes = [8, 9, 10, 11, 12, 14, 16, 18, 24, 36, 48];

    private readonly List<(PdfChromeButton Button, PdfTool Tool)> _toolButtons = new();
    private readonly List<PdfModeTab> _tabs = new();
    private readonly List<(Border Card, FrameworkElement? Owner)> _popups = new();
    private readonly List<PdfToolbarItem> _xamlItems = new();
    private readonly List<PdfCustomMode> _xamlModes = new();
    private PdfChromeButton? _menuButton, _sidebarButton, _fitButton, _searchButton, _commentsButton, _moreButton;
    private PdfChromeButton? _undoButton, _redoButton, _deleteButton, _colorButton, _sizeButton, _formFieldsButton;
    private PdfChromeButton? _markAreaButton, _markTextButton, _clearMarksButton, _applyButton;
    private TextBlock? _sizeText, _markedText;
    private Ellipse? _colorDot;
    private PdfZoomSlider? _zoomSlider;
    private Border? _zoomBubble;
    private double _fitWidthZoom = 1, _fitPageZoom = 1;
    private bool _phone, _markText, _rebuildPosted, _syncingOptions;
    private PdfRightPanel _rightPanel;
    private PdfSidebarPanel _sidebarPanel = PdfSidebarPanel.Thumbnails;

    private enum PdfRightPanel
    {
        None, Search, Comments,
    }

    // ---- public API: options, theme, icons, texts ----

    /// <summary>What the toolbar offers: modes, tools, features, tab style, application items and modes (shared with the WinForms viewer).</summary>
    public PdfToolbarOptions Toolbar => Controller.Toolbar;

    /// <summary>The colors of the chrome. Brushes with the keys of <see cref="PdfViewerBrushes"/> in the application's resources override them.</summary>
    public PdfViewerTheme Theme => Controller.Theme;

    /// <summary>The icons (replace any: <c>viewer.Icons[PdfIcon.Search] = PdfIconData.FromSvgPath("...")</c>).</summary>
    public PdfIconSet Icons => Controller.Icons;

    /// <summary>The texts (translate any: <c>viewer.Strings["Mode.Annotate"] = "Kommentieren"</c>).</summary>
    public PdfViewerStrings Strings => Controller.Strings;

    public static readonly DependencyProperty ModesProperty = DependencyProperty.Register(nameof(Modes), typeof(PdfModes), typeof(PdfViewer),
        new PropertyMetadata(PdfModes.All, (d, e) => ((PdfViewer)d).SyncOption(v => v.Toolbar.Modes = (PdfModes)e.NewValue)));

    public static readonly DependencyProperty FeaturesProperty = DependencyProperty.Register(nameof(Features), typeof(PdfFeatures), typeof(PdfViewer),
        new PropertyMetadata(PdfFeatures.All, (d, e) => ((PdfViewer)d).SyncOption(v => v.Toolbar.Features = (PdfFeatures)e.NewValue)));

    public static readonly DependencyProperty TabStyleProperty = DependencyProperty.Register(nameof(TabStyle), typeof(PdfTabStyle), typeof(PdfViewer),
        new PropertyMetadata(PdfTabStyle.Text, (d, e) => ((PdfViewer)d).SyncOption(v => v.Toolbar.TabStyle = (PdfTabStyle)e.NewValue)));

    /// <summary>The modes offered as tabs (<see cref="PdfToolbarOptions.Modes"/>); XAML: <c>Modes="Annotate, FillAndSign"</c>.</summary>
    public PdfModes Modes
    {
        get => (PdfModes)GetValue(ModesProperty);
        set => SetValue(ModesProperty, value);
    }

    /// <summary>The parts of the viewer shown (<see cref="PdfToolbarOptions.Features"/>); XAML: <c>Features="All"</c>.</summary>
    public PdfFeatures Features
    {
        get => (PdfFeatures)GetValue(FeaturesProperty);
        set => SetValue(FeaturesProperty, value);
    }

    /// <summary>Text or icon tabs (<see cref="PdfToolbarOptions.TabStyle"/>).</summary>
    public PdfTabStyle TabStyle
    {
        get => (PdfTabStyle)GetValue(TabStyleProperty);
        set => SetValue(TabStyleProperty, value);
    }

    private static readonly DependencyPropertyKey ToolbarItemsPropertyKey = DependencyProperty.RegisterReadOnly(nameof(ToolbarItems),
        typeof(FreezableCollection<PdfToolbarButton>), typeof(PdfViewer), new PropertyMetadata(null));

    private static readonly DependencyPropertyKey CustomModesPropertyKey = DependencyProperty.RegisterReadOnly(nameof(CustomModes),
        typeof(FreezableCollection<PdfMode>), typeof(PdfViewer), new PropertyMetadata(null));

    public static readonly DependencyProperty ToolbarItemsProperty = ToolbarItemsPropertyKey.DependencyProperty;
    public static readonly DependencyProperty CustomModesProperty = CustomModesPropertyKey.DependencyProperty;

    /// <summary>The application's buttons, for XAML (they join <see cref="PdfToolbarOptions.Items"/>); bindings see the viewer's data context.</summary>
    public FreezableCollection<PdfToolbarButton> ToolbarItems => (FreezableCollection<PdfToolbarButton>)GetValue(ToolbarItemsProperty);

    /// <summary>The application's modes, for XAML (they join <see cref="PdfToolbarOptions.CustomModes"/>).</summary>
    public FreezableCollection<PdfMode> CustomModes => (FreezableCollection<PdfMode>)GetValue(CustomModesProperty);

    private void SyncOption(Action<PdfViewer> set)
    {
        if (_syncingOptions)
            return;
        _syncingOptions = true;
        try
        {
            set(this);
        }
        finally
        {
            _syncingOptions = false;
        }
    }

    // The options changed in code: the dependency properties follow.
    private void SyncOptionsBack()
    {
        if (_syncingOptions)
            return;
        _syncingOptions = true;
        try
        {
            if (Modes != Toolbar.Modes)
                SetCurrentValue(ModesProperty, Toolbar.Modes);
            if (Features != Toolbar.Features)
                SetCurrentValue(FeaturesProperty, Toolbar.Features);
            if (TabStyle != Toolbar.TabStyle)
                SetCurrentValue(TabStyleProperty, Toolbar.TabStyle);
        }
        finally
        {
            _syncingOptions = false;
        }
    }

    // The XAML collections become core items and modes (replacing the ones made before).
    private void SyncXamlItems()
    {
        foreach (PdfToolbarItem item in _xamlItems)
            Toolbar.Items.Remove(item);
        foreach (PdfCustomMode mode in _xamlModes)
            Toolbar.CustomModes.Remove(mode);
        _xamlItems.Clear();
        _xamlModes.Clear();
        foreach (PdfToolbarButton button in ToolbarItems)
        {
            PdfToolbarItem item = button is PdfToolItem t ? PdfToolbarItem.ForTool(t.Tool) : button.ToItem();
            _xamlItems.Add(item);
            Toolbar.Items.Add(item);
        }
        foreach (PdfMode mode in CustomModes)
        {
            PdfCustomMode custom = mode.ToMode();
            _xamlModes.Add(custom);
            Toolbar.CustomModes.Add(custom);
        }
    }

    // ---- setup ----

    private void InitializeChrome()
    {
        // The default colors follow the WPF NT theme (light or dark); the application changes them afterwards.
        if (IsDarkTheme())
            Theme.CopyFrom(PdfViewerTheme.Dark);
        ApplyThemeBrushes();
        Theme.Changed += (_, _) => ApplyThemeBrushes();
        Toolbar.Changed += (_, _) =>
        {
            SyncOptionsBack();
            RequestRebuild();
        };
        Icons.Changed += (_, _) => RequestRebuild();
        Strings.Changed += (_, _) => RequestRebuild();
        Controller.ModeChanged += (_, _) =>
        {
            if (Controller.Mode != PdfViewerMode.Redact)
                _markText = false;
            RebuildChrome();
        };
        SetValue(ToolbarItemsPropertyKey, new FreezableCollection<PdfToolbarButton>());
        SetValue(CustomModesPropertyKey, new FreezableCollection<PdfMode>());
        ((System.Collections.Specialized.INotifyCollectionChanged)ToolbarItems).CollectionChanged += (_, _) => SyncXamlItems();
        ((System.Collections.Specialized.INotifyCollectionChanged)CustomModes).CollectionChanged += (_, _) => SyncXamlItems();
        Loaded += (_, _) =>
        {
            ApplyThemeBrushes();
            SyncXamlItems();
            RebuildChrome();
        };
        SizeChanged += (_, _) =>
        {
            bool phone = ActualWidth > 0 && ActualWidth < PhoneWidth;
            if (phone != _phone)
            {
                _phone = phone;
                RebuildChrome();
            }
            LayoutPanes();
            UpdateZoom();
        };
        Root.PreviewMouseDown += OnRootPreviewMouseDown;
        PageView.PreviewMouseLeftButtonUp += (_, _) => MarkSelectionLater();
        PageView.PreviewTouchUp += (_, _) => MarkSelectionLater();
        RebuildChrome();
    }

#pragma warning disable WPF0001 // ThemeMode: the theme of WPF NT (light or dark)
    private static bool IsDarkTheme()
    {
        try
        {
            if (Application.Current?.ThemeMode == ThemeMode.Dark)
                return true;
            if (Application.Current?.ThemeMode == ThemeMode.Light)
                return false;
            Color c = SystemColors.WindowColor;
            return 0.299 * c.R + 0.587 * c.G + 0.114 * c.B < 128;
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException)
        {
            return false;
        }
    }
#pragma warning restore WPF0001

    // The brushes of the theme as resources of the control, unless the application defines them (it then overrides them).
    private void ApplyThemeBrushes()
    {
        foreach (string key in PdfViewerBrushes.All)
        {
            Resources.Remove(key);
            if (TryFindResource(key) != null)
                continue;
            PdfColor c = PdfViewerBrushes.ColorOf(Theme, key);
            var brush = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
            brush.Freeze();
            Resources[key] = brush;
        }
    }

    private string Text(string key) => Strings[key];

    private PdfIconView IconOf(PdfIcon icon, double size = 20) => new(Icons[icon], size);

    private Style StyleOf(string key) => (Style)Resources[key];

    private PdfChromeButton Button(PdfIcon icon, string tip, Action click) => Button(Icons[icon], tip, click);

    private PdfChromeButton Button(PdfIconData? icon, string tip, Action click)
    {
        var b = new PdfChromeButton { Style = StyleOf("ChromeButton"), Content = new PdfIconView(icon), ToolTip = tip };
        b.Click += (_, _) => click();
        return b;
    }

    private PdfChromeButton TextButton(string text, Action click, string style = "ChromeTextButton")
    {
        var b = new PdfChromeButton { Style = StyleOf(style), Content = new TextBlock { Text = text } };
        b.Click += (_, _) => click();
        return b;
    }

    private Border Separator(double height = 20)
    {
        var line = new Border { Width = 1, Height = height, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        line.SetResourceReference(Border.BackgroundProperty, PdfViewerBrushes.Line);
        return line;
    }

    private static PdfIcon IconOfTool(PdfTool tool) => tool switch
    {
        PdfTool.Pan => PdfIcon.Hand,
        PdfTool.Highlight => PdfIcon.Highlight,
        PdfTool.Underline => PdfIcon.Underline,
        PdfTool.StrikeOut => PdfIcon.StrikeOut,
        PdfTool.Ink => PdfIcon.Draw,
        PdfTool.Text => PdfIcon.Text,
        PdfTool.Note => PdfIcon.Note,
        PdfTool.Stamp => PdfIcon.Stamp,
        PdfTool.Signature => PdfIcon.Signature,
        PdfTool.Redact => PdfIcon.RedactArea,
        _ => PdfIcon.Select,
    };

    private static string KeyOfTool(PdfTool tool) => tool switch
    {
        PdfTool.Pan => "Tool.Hand",
        PdfTool.Ink => "Tool.Draw",
        PdfTool.Redact => "Tool.RedactArea",
        _ => "Tool." + tool,
    };

    private PdfChromeButton ToolButton(PdfTool tool, PdfIconData? icon = null, string? tip = null)
    {
        PdfChromeButton b = Button(icon ?? Icons[IconOfTool(tool)], tip ?? Text(KeyOfTool(tool)), () => OnToolButton(tool));
        _toolButtons.Add((b, tool));
        return b;
    }

    private void OnToolButton(PdfTool tool)
    {
        CloseInlineEditor(commit: true);
        _markText = false;
        // A second click on an editing tool goes back to selecting.
        Controller.Tool = Controller.Tool == tool && tool is not (PdfTool.Select or PdfTool.Pan) ? PdfTool.Select : tool;
        if (tool == PdfTool.Stamp && Controller.StampKind == PdfStampKind.Custom && Controller.Tool == PdfTool.Stamp)
            AskCustomStamp();
        UpdateChromeState();
        PageView.Focus();
    }

    private bool HasModes => AllowEditing && Toolbar.HasModes;

    private bool HasSidebar => Toolbar.Has(PdfFeatures.Sidebar) &&
        (Toolbar.Has(PdfFeatures.Pages) || Toolbar.Has(PdfFeatures.Outline) || Toolbar.Has(PdfFeatures.Attachments));

    private void RequestRebuild()
    {
        if (_rebuildPosted)
            return;
        _rebuildPosted = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _rebuildPosted = false;
            RebuildChrome();
        }));
    }

    // ---- the bar and the tool row ----

    private void RebuildChrome()
    {
        ClosePopups();
        _toolButtons.Clear();
        _tabs.Clear();
        LeftZone.Children.Clear();
        TabsZone.Children.Clear();
        RightZone.Children.Clear();
        _menuButton = _sidebarButton = _fitButton = _searchButton = _commentsButton = _moreButton = null;
        _zoomSlider = null;

        // A mode that is no longer offered: back to View.
        if (Controller.Mode != PdfViewerMode.View && !IsModeOffered(Controller.Mode, Controller.CustomModeId))
        {
            Controller.Mode = PdfViewerMode.View;
            return; // ModeChanged rebuilt the chrome
        }

        Bar.Visibility = ShowToolbar ? Visibility.Visible : Visibility.Collapsed;
        BuildLeftZone();
        BuildTabs();
        BuildRightZone();
        BuildToolRow();
        BuildSidebarChrome();
        BuildPanelsChrome();
        LayoutPanes();
        UpdateZoom();
        UpdatePage();
        UpdateChromeState();
    }

    private bool IsModeOffered(PdfViewerMode mode, string? customId)
    {
        if (!HasModes)
            return false;
        return mode switch
        {
            PdfViewerMode.Annotate => (Toolbar.Modes & PdfModes.Annotate) != 0,
            PdfViewerMode.FillAndSign => (Toolbar.Modes & PdfModes.FillAndSign) != 0,
            PdfViewerMode.Redact => (Toolbar.Modes & PdfModes.Redact) != 0,
            PdfViewerMode.Custom => Toolbar.CustomModes.Any(m => m.Id == customId),
            _ => true,
        };
    }

    private void BuildLeftZone()
    {
        if (Toolbar.Has(PdfFeatures.Menu))
        {
            _menuButton = Button(PdfIcon.Menu, Text("Menu"), () => TogglePopup(_menuButton!, BuildMenu));
            LeftZone.Children.Add(_menuButton);
        }
        if (HasSidebar)
        {
            _sidebarButton = Button(PdfIcon.Sidebar, Text("Sidebar") + " (F4)", () => ShowSidebar = !ShowSidebar);
            LeftZone.Children.Add(_sidebarButton);
        }
        if (_phone)
            return;
        if (Toolbar.Has(PdfFeatures.Zoom))
        {
            LeftZone.Children.Add(Separator());
            _fitButton = Button(PdfIcon.FitWidth, Text("Zoom.FitWidth"), OnFitButton);
            LeftZone.Children.Add(_fitButton);
            _zoomSlider = new PdfZoomSlider { Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = Text("Zoom") };
            _zoomSlider.SetResourceReference(PdfZoomSlider.AccentProperty, PdfViewerBrushes.Accent);
            _zoomSlider.SetResourceReference(PdfZoomSlider.TrackProperty, PdfViewerBrushes.Line);
            _zoomSlider.SetResourceReference(PdfZoomSlider.ThumbProperty, PdfViewerBrushes.Background);
            _zoomSlider.ZoomPicked += (_, _) => OnZoomPicked();
            _zoomSlider.DraggingChanged += (_, _) => UpdateZoomBubble();
            LeftZone.Children.Add(_zoomSlider);
        }
        if (Toolbar.Has(PdfFeatures.Tools))
        {
            LeftZone.Children.Add(Separator());
            LeftZone.Children.Add(ToolButton(PdfTool.Pan));
            LeftZone.Children.Add(ToolButton(PdfTool.Select));
        }
        AddItems(LeftZone, Toolbar.Items.Where(i => i.Zone == PdfToolbarZone.Left), separator: true);
    }

    private void AddItems(Panel panel, IEnumerable<PdfToolbarItem> items, bool separator)
    {
        bool first = true;
        foreach (PdfToolbarItem item in items)
        {
            if (first && separator && panel.Children.Count > 0)
                panel.Children.Add(Separator());
            first = false;
            panel.Children.Add(ItemButton(item));
        }
    }

    private PdfChromeButton ItemButton(PdfToolbarItem item)
    {
        if (item.Tool is PdfTool tool)
        {
            PdfChromeButton t = ToolButton(tool, item.Icon, string.IsNullOrEmpty(item.Text) ? null : item.Text);
            t.IsEnabled = item.IsEnabled;
            return t;
        }
        PdfChromeButton b = Button(item.Icon ?? Icons[PdfIcon.More], item.Text, () => item.Click?.Invoke(Controller));
        b.IsEnabled = item.IsEnabled;
        return b;
    }

    private IEnumerable<(PdfViewerMode Mode, string? Id, string Header, PdfIconData? Icon)> OfferedModes()
    {
        yield return (PdfViewerMode.View, null, Text("Mode.View"), Icons[PdfIcon.Select]);
        if ((Toolbar.Modes & PdfModes.Annotate) != 0)
            yield return (PdfViewerMode.Annotate, null, Text("Mode.Annotate"), Icons[PdfIcon.Highlight]);
        if ((Toolbar.Modes & PdfModes.FillAndSign) != 0)
            yield return (PdfViewerMode.FillAndSign, null, Text("Mode.FillAndSign"), Icons[PdfIcon.Signature]);
        if ((Toolbar.Modes & PdfModes.Redact) != 0)
            yield return (PdfViewerMode.Redact, null, Text("Mode.Redact"), Icons[PdfIcon.RedactArea]);
        foreach (PdfCustomMode m in Toolbar.CustomModes)
            yield return (PdfViewerMode.Custom, m.Id, m.Header, m.Icon ?? Icons[PdfIcon.More]);
    }

    private void SetMode(PdfViewerMode mode, string? id)
    {
        CloseInlineEditor(commit: true);
        if (mode == PdfViewerMode.Custom && id != null)
            Controller.SetCustomMode(id);
        else
            Controller.Mode = mode;
    }

    private bool IsCurrent(PdfViewerMode mode, string? id) =>
        Controller.Mode == mode && (mode != PdfViewerMode.Custom || Controller.CustomModeId == id);

    private void BuildTabs()
    {
        TabsZone.Visibility = HasModes ? Visibility.Visible : Visibility.Collapsed;
        if (!HasModes)
            return;
        if (_phone)
        {
            // The modes as a drop-down showing the current one.
            var current = OfferedModes().FirstOrDefault(m => IsCurrent(m.Mode, m.Id));
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock { Text = current.Header ?? Text("Mode.View"), FontSize = 13.5, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new PdfIconView(Icons[PdfIcon.ChevronDown], 16) { Margin = new Thickness(4, 0, 0, 0) });
            var dropDown = new PdfChromeButton { Style = StyleOf("ChromeTextButton"), Content = content, Margin = new Thickness(0, 8, 0, 0), ToolTip = current.Header };
            dropDown.Click += (_, _) => TogglePopup(dropDown, BuildModeList);
            TabsZone.Children.Add(dropDown);
            return;
        }
        foreach (var m in OfferedModes())
        {
            var tab = new PdfModeTab { Mode = m.Mode, CustomModeId = m.Id, Style = StyleOf("ModeTab") };
            if (Toolbar.TabStyle == PdfTabStyle.Icons)
            {
                tab.Content = new PdfIconView(m.Icon);
                tab.ToolTip = m.Header;
                tab.Padding = new Thickness(10, 0, 10, 0);
            }
            else
            {
                tab.Content = new TextBlock { Text = m.Header };
            }
            (PdfViewerMode mode, string? id) = (m.Mode, m.Id);
            tab.Click += (_, _) => SetMode(mode, id);
            _tabs.Add(tab);
            TabsZone.Children.Add(tab);
        }
    }

    private UIElement BuildModeList()
    {
        var panel = new StackPanel();
        foreach (var m in OfferedModes())
        {
            (PdfViewerMode mode, string? id) = (m.Mode, m.Id);
            panel.Children.Add(MenuRow(m.Icon, m.Header, () => SetMode(mode, id), isChecked: IsCurrent(mode, id)));
        }
        return panel;
    }

    private void BuildRightZone()
    {
        if (!_phone)
            AddItems(RightZone, Toolbar.Items.Where(i => i.Zone == PdfToolbarZone.Right), separator: false);
        if (!_phone && RightZone.Children.Count > 0 && (Toolbar.Has(PdfFeatures.Search) || Toolbar.Has(PdfFeatures.Comments)))
            RightZone.Children.Add(Separator());
        if (Toolbar.Has(PdfFeatures.Search))
        {
            _searchButton = Button(PdfIcon.Search, Text("Search") + " (Ctrl+F)", () => ToggleRightPanel(PdfRightPanel.Search));
            RightZone.Children.Add(_searchButton);
        }
        if (!_phone && Toolbar.Has(PdfFeatures.Comments))
        {
            _commentsButton = Button(PdfIcon.Comments, Text("Comments"), () => ToggleRightPanel(PdfRightPanel.Comments));
            RightZone.Children.Add(_commentsButton);
        }
        if (_phone && (Toolbar.Has(PdfFeatures.Comments) || Toolbar.Has(PdfFeatures.Tools) || Toolbar.Items.Any(i => i.Zone is PdfToolbarZone.Left or PdfToolbarZone.Right)))
        {
            _moreButton = Button(PdfIcon.More, Text("More"), () => TogglePopup(_moreButton!, BuildMoreMenu));
            RightZone.Children.Add(_moreButton);
        }
    }

    private void BuildToolRow()
    {
        ToolRowPanel.Children.Clear();
        _undoButton = _redoButton = _deleteButton = _colorButton = _sizeButton = _formFieldsButton = null;
        _markAreaButton = _markTextButton = _clearMarksButton = _applyButton = null;
        _sizeText = _markedText = null;
        _colorDot = null;
        PdfViewerMode mode = Controller.Mode;
        bool show = ShowToolbar && HasModes && mode != PdfViewerMode.View;
        ToolRow.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show)
            return;
        UIElementCollection row = ToolRowPanel.Children;
        void Group(params UIElement?[] elements)
        {
            var items = elements.Where(e => e != null).ToList();
            if (items.Count == 0)
                return;
            if (row.Count > 0)
                row.Add(Separator());
            foreach (UIElement? e in items)
                row.Add(e!);
        }
        PdfChromeButton? Tool(bool offered, PdfTool tool) => offered ? ToolButton(tool) : null;

        switch (mode)
        {
            case PdfViewerMode.Annotate:
            {
                PdfAnnotateTools t = Toolbar.AnnotateTools;
                Group(Tool((t & PdfAnnotateTools.Highlight) != 0, PdfTool.Highlight), Tool((t & PdfAnnotateTools.Underline) != 0, PdfTool.Underline),
                    Tool((t & PdfAnnotateTools.StrikeOut) != 0, PdfTool.StrikeOut));
                Group(Tool((t & PdfAnnotateTools.Draw) != 0, PdfTool.Ink), Tool((t & PdfAnnotateTools.Text) != 0, PdfTool.Text),
                    Tool((t & PdfAnnotateTools.Note) != 0, PdfTool.Note));
                Group(ColorButton(), SizeButton());
                Group(UndoButtons());
                break;
            }
            case PdfViewerMode.FillAndSign:
            {
                PdfSignTools t = Toolbar.SignTools;
                if ((t & PdfSignTools.FormFieldHighlight) != 0)
                {
                    _formFieldsButton = Button(PdfIcon.FormFields, Text("Tool.FormFields"), () =>
                    {
                        if (Document != null)
                            Document.Form.HighlightFields = !Document.Form.HighlightFields;
                        PageView.InvalidateVisual();
                        UpdateChromeState();
                    });
                    Group(_formFieldsButton);
                }
                UIElement? stamp = null;
                if ((t & PdfSignTools.Stamp) != 0)
                {
                    var split = new StackPanel { Orientation = Orientation.Horizontal };
                    PdfChromeButton stampButton = ToolButton(PdfTool.Stamp);
                    stampButton.Margin = new Thickness(2, 0, 0, 0);
                    PdfChromeButton chevron = Button(PdfIcon.ChevronDown, Text("Tool.Stamp"), () => { });
                    chevron.Width = 18;
                    chevron.Margin = new Thickness(0, 0, 2, 0);
                    ((PdfIconView)chevron.Content).Width = ((PdfIconView)chevron.Content).Height = 14;
                    chevron.Click += (_, _) => TogglePopup(chevron, BuildStampList);
                    split.Children.Add(stampButton);
                    split.Children.Add(chevron);
                    stamp = split;
                }
                Group(Tool((t & PdfSignTools.Signature) != 0, PdfTool.Signature), stamp, Tool((t & PdfSignTools.Text) != 0, PdfTool.Text));
                if ((t & PdfSignTools.Signature) != 0)
                    Group(TextButton(Text("Tool.ChangeSignature"), NewSignature));
                Group(UndoButtons());
                break;
            }
            case PdfViewerMode.Redact:
            {
                _markAreaButton = Button(PdfIcon.RedactArea, Text("Tool.RedactArea"), () =>
                {
                    _markText = false;
                    Controller.Tool = PdfTool.Redact;
                    UpdateChromeState();
                });
                _markTextButton = Button(PdfIcon.RedactText, Text("Tool.RedactText"), OnMarkText);
                Group(_markAreaButton, _markTextButton);
                _markedText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 13, Margin = new Thickness(6, 0, 6, 0) };
                _markedText.SetResourceReference(TextBlock.ForegroundProperty, PdfViewerBrushes.Muted);
                _clearMarksButton = TextButton(Text("Redact.Clear"), () => Controller.ClearPendingRedactions());
                _applyButton = TextButton(Text("Redact.Apply"), ApplyRedactions, "DangerButton");
                _applyButton.Margin = new Thickness(6, 0, 2, 0);
                Group(_markedText, _clearMarksButton, _applyButton);
                break;
            }
            case PdfViewerMode.Custom:
            {
                PdfCustomMode? custom = Toolbar.CustomModes.FirstOrDefault(m => m.Id == Controller.CustomModeId);
                if (custom != null)
                    Group(custom.Items.Select(i => (UIElement?)ItemButton(i)).ToArray());
                break;
            }
        }
        if (mode != PdfViewerMode.Custom)
            Group(Toolbar.Items.Where(i => i.Zone == PdfToolbarZone.ToolRow && i.Mode == mode).Select(i => (UIElement?)ItemButton(i)).ToArray());
    }

    private UIElement?[] UndoButtons()
    {
        _undoButton = Button(PdfIcon.Undo, Text("Undo"), () => Controller.Undo());
        _redoButton = Button(PdfIcon.Redo, Text("Redo"), () => Controller.Redo());
        _deleteButton = Button(PdfIcon.Delete, Text("Delete") + " (Del)", () => Controller.DeleteSelectedAnnotation());
        return [_undoButton, _redoButton, _deleteButton];
    }

    private UIElement? ColorButton()
    {
        _colorDot = new Ellipse { Width = 18, Height = 18, StrokeThickness = 1 };
        _colorDot.SetResourceReference(Shape.StrokeProperty, PdfViewerBrushes.Line);
        _colorButton = new PdfChromeButton { Style = StyleOf("ChromeButton"), Content = _colorDot, ToolTip = Text("Tool.Color") };
        _colorButton.Click += (_, _) => TogglePopup(_colorButton, BuildPalette);
        return _colorButton;
    }

    private UIElement? SizeButton()
    {
        if ((Toolbar.AnnotateTools & (PdfAnnotateTools.Draw | PdfAnnotateTools.Text)) == 0)
            return null;
        _sizeText = new TextBlock { FontSize = 13, VerticalAlignment = VerticalAlignment.Center, MinWidth = 30, TextAlignment = TextAlignment.Right };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(_sizeText);
        content.Children.Add(new PdfIconView(Icons[PdfIcon.ChevronDown], 14) { Margin = new Thickness(4, 0, 0, 0) });
        _sizeButton = new PdfChromeButton { Style = StyleOf("ChromeTextButton"), Content = content, Padding = new Thickness(6, 0, 6, 0) };
        _sizeButton.Click += (_, _) => TogglePopup(_sizeButton, BuildSizeList);
        return _sizeButton;
    }

    private PdfColor? ToolColor => Controller.Tool switch
    {
        PdfTool.Ink => Controller.InkColor,
        PdfTool.Text => Controller.TextColor,
        PdfTool.Highlight => Controller.HighlightColor,
        PdfTool.Underline => Controller.UnderlineColor,
        PdfTool.StrikeOut => Controller.StrikeOutColor,
        PdfTool.Signature => Controller.SignatureColor,
        _ => null,
    };

    private void SetToolColor(PdfColor c)
    {
        switch (Controller.Tool)
        {
            case PdfTool.Ink: Controller.InkColor = c; break;
            case PdfTool.Text: Controller.TextColor = c; break;
            case PdfTool.Highlight: Controller.HighlightColor = c; break;
            case PdfTool.Underline: Controller.UnderlineColor = c; break;
            case PdfTool.StrikeOut: Controller.StrikeOutColor = c; break;
            case PdfTool.Signature: Controller.SignatureColor = c; break;
        }
        UpdateChromeState();
    }

    private UIElement BuildPalette()
    {
        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(2) };
        PdfColor? current = ToolColor;
        foreach ((string key, string english, Color color) in s_palette)
        {
            var dot = new Grid();
            dot.Children.Add(new Ellipse { Width = 22, Height = 22, Fill = new SolidColorBrush(color) });
            if (current is PdfColor c && c.R == color.R && c.G == color.G && c.B == color.B)
            {
                var ring = new Ellipse { Width = 28, Height = 28, StrokeThickness = 2 };
                ring.SetResourceReference(Shape.StrokeProperty, PdfViewerBrushes.Accent);
                dot.Children.Add(ring);
            }
            var b = new PdfChromeButton { Style = StyleOf("ChromeButton"), Width = 34, Height = 34, Content = dot, ToolTip = Strings.Get(key, english) };
            Color pick = color;
            b.Click += (_, _) =>
            {
                ClosePopups();
                SetToolColor(PdfPageView.FromColor(pick));
            };
            grid.Children.Add(b);
        }
        return grid;
    }

    private UIElement BuildSizeList()
    {
        var panel = new StackPanel();
        bool ink = Controller.Tool == PdfTool.Ink;
        double current = ink ? Controller.InkWidth : Controller.TextSize;
        foreach (double size in ink ? s_inkWidths : s_fontSizes)
        {
            double pick = size;
            string label = size.ToString(CultureInfo.CurrentCulture) + " pt";
            UIElement? sample = ink ? new Rectangle { Width = 28, Height = Math.Max(1, Math.Min(size, 10)), RadiusX = 1, RadiusY = 1, Fill = Foreground } : null;
            panel.Children.Add(MenuRow(null, label, () =>
            {
                if (ink)
                    Controller.InkWidth = pick;
                else
                    Controller.TextSize = pick;
                UpdateChromeState();
            }, isChecked: Math.Abs(size - current) < 0.01, minWidth: 120, extra: sample));
        }
        return panel;
    }

    private UIElement BuildStampList()
    {
        var panel = new StackPanel();
        foreach (PdfStampKind kind in Enum.GetValues<PdfStampKind>())
        {
            PdfStampKind pick = kind;
            string text = kind == PdfStampKind.Custom ? Strings.Get("Stamp.Custom", "Custom…") : PdfPage.GetStampText(kind);
            panel.Children.Add(MenuRow(null, text, () =>
            {
                Controller.StampKind = pick;
                if (pick == PdfStampKind.Custom)
                    AskCustomStamp();
                Controller.Tool = PdfTool.Stamp;
                UpdateChromeState();
            }, isChecked: Controller.StampKind == kind, minWidth: 170));
        }
        return panel;
    }

    private void OnMarkText()
    {
        _markText = !_markText;
        if (_markText)
        {
            if (Controller.HasSelection)
                Controller.MarkSelectionForRedaction();
            Controller.Tool = PdfTool.Select;
        }
        else
        {
            Controller.Tool = PdfTool.Redact;
        }
        UpdateChromeState();
    }

    // In "mark text", the text selected with the mouse or a finger is marked when the button is released.
    private void MarkSelectionLater()
    {
        if (!_markText || Controller.Mode != PdfViewerMode.Redact)
            return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_markText && Controller.HasSelection)
                Controller.MarkSelectionForRedaction();
        }), System.Windows.Threading.DispatcherPriority.Input);
    }

    private void ApplyRedactions()
    {
        int count = Controller.PendingRedactions.Count;
        if (count == 0)
            return;
        if (PdfDialogs.Show(this, Text("Mode.Redact"), string.Format(CultureInfo.CurrentCulture,
                Strings.Get("Redact.Confirm", "Remove the content under {0} marked area(s) for good? This cannot be undone; the document is changed when it is saved."), count),
                PdfDialogButtons.OkCancel) == true)
            Controller.ApplyRedactions();
    }

    // ---- state ----

    private void UpdateChromeState()
    {
        PdfTool tool = Controller.Tool;
        bool open = Document != null;
        foreach ((PdfChromeButton b, PdfTool t) in _toolButtons)
        {
            b.IsChecked = t == tool && !(_markText && t == PdfTool.Select && Controller.Mode == PdfViewerMode.Redact);
            b.IsEnabled = open;
        }
        foreach (PdfModeTab tab in _tabs)
            tab.IsChecked = IsCurrent(tab.Mode, tab.CustomModeId);
        if (_sidebarButton != null)
            _sidebarButton.IsChecked = ShowSidebar;
        if (_searchButton != null)
            _searchButton.IsChecked = _rightPanel == PdfRightPanel.Search;
        if (_commentsButton != null)
            _commentsButton.IsChecked = _rightPanel == PdfRightPanel.Comments;
        if (_fitButton != null)
        {
            _fitButton.IsEnabled = open;
            _fitButton.IsChecked = Controller.ZoomMode is PdfZoomMode.FitWidth or PdfZoomMode.FitPage;
            _fitButton.Content = IconOf(Controller.ZoomMode == PdfZoomMode.FitPage ? PdfIcon.FitPage : PdfIcon.FitWidth);
            _fitButton.ToolTip = Text(Controller.ZoomMode == PdfZoomMode.FitWidth ? "Zoom.FitPage" : "Zoom.FitWidth");
        }
        if (_zoomSlider != null)
            _zoomSlider.IsEnabled = open;
        if (_undoButton != null)
        {
            _undoButton.IsEnabled = Controller.CanUndo;
            _undoButton.ToolTip = (Controller.UndoDescription is string u ? $"{Text("Undo")}: {u}" : Text("Undo")) + " (Ctrl+Z)";
        }
        if (_redoButton != null)
        {
            _redoButton.IsEnabled = Controller.CanRedo;
            _redoButton.ToolTip = (Controller.RedoDescription is string r ? $"{Text("Redo")}: {r}" : Text("Redo")) + " (Ctrl+Y)";
        }
        if (_deleteButton != null)
            _deleteButton.IsEnabled = Controller.SelectedAnnotation != null;
        if (_colorButton != null && _colorDot != null)
        {
            PdfColor? color = ToolColor;
            _colorButton.IsEnabled = color != null;
            PdfColor shown = color ?? Controller.HighlightColor;
            _colorDot.Fill = new SolidColorBrush(Color.FromRgb(shown.R, shown.G, shown.B));
        }
        if (_sizeButton != null && _sizeText != null)
        {
            bool ink = tool == PdfTool.Ink, text = tool == PdfTool.Text;
            _sizeButton.Visibility = ink || text ? Visibility.Visible : Visibility.Collapsed;
            _sizeButton.ToolTip = Text(ink ? "Tool.Thickness" : "Tool.FontSize");
            _sizeText.Text = (ink ? Controller.InkWidth : Controller.TextSize).ToString(CultureInfo.CurrentCulture) + " pt";
        }
        if (_formFieldsButton != null)
        {
            _formFieldsButton.IsEnabled = open;
            _formFieldsButton.IsChecked = Document?.Form.HighlightFields == true;
        }
        if (_markAreaButton != null)
        {
            _markAreaButton.IsChecked = tool == PdfTool.Redact && !_markText;
            _markAreaButton.IsEnabled = open;
        }
        if (_markTextButton != null)
        {
            _markTextButton.IsChecked = _markText;
            _markTextButton.IsEnabled = open;
        }
        int pending = Controller.PendingRedactions.Count;
        if (_markedText != null)
            _markedText.Text = string.Format(CultureInfo.CurrentCulture, Text("Redact.Marked"), pending);
        if (_clearMarksButton != null)
            _clearMarksButton.IsEnabled = pending > 0;
        if (_applyButton != null)
            _applyButton.IsEnabled = pending > 0;
        bool comment = CommentList.SelectedItem is CommentItem && AllowEditing;
        EditCommentButton.IsEnabled = DeleteCommentButton.IsEnabled = comment;
        EditCommentButton.Visibility = DeleteCommentButton.Visibility = AllowEditing ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- zoom ----

    private void OnFitButton()
    {
        Controller.ZoomMode = Controller.ZoomMode == PdfZoomMode.FitWidth ? PdfZoomMode.FitPage : PdfZoomMode.FitWidth;
        PageView.Focus();
    }

    // The zooms of fit width and fit page (the slider snaps to them): the controller computes them as it lays pages out.
    private void ComputeFitZooms()
    {
        if (Document == null || Controller.ViewportSize.Width <= 0)
            return;
        _fitWidthZoom = Controller.GetFitZoom(PdfZoomMode.FitWidth);
        _fitPageZoom = Controller.GetFitZoom(PdfZoomMode.FitPage);
    }

    private void UpdateZoom()
    {
        if (_zoomSlider == null)
            return;
        ComputeFitZooms();
        _zoomSlider.SnapZooms = [1, _fitWidthZoom, _fitPageZoom];
        if (!_zoomSlider.Dragging)
            _zoomSlider.Zoom = Document == null ? 1 : Controller.Zoom;
        UpdateZoomBubble();
        UpdateChromeState();
    }

    private void OnZoomPicked()
    {
        if (_zoomSlider == null || Document == null)
            return;
        double zoom = _zoomSlider.Zoom;
        if (zoom == _fitWidthZoom && zoom != 1)
            Controller.ZoomMode = PdfZoomMode.FitWidth;
        else if (zoom == _fitPageZoom && zoom != 1)
            Controller.ZoomMode = PdfZoomMode.FitPage;
        else
            Controller.Zoom = zoom;
        UpdateZoomBubble();
    }

    private void UpdateZoomBubble()
    {
        if (_zoomSlider is not { Dragging: true } slider || !slider.IsVisible)
        {
            if (_zoomBubble != null)
            {
                OverlayLayer.Children.Remove(_zoomBubble);
                _zoomBubble = null;
            }
            return;
        }
        if (_zoomBubble == null)
        {
            _zoomBubble = new Border
            {
                Style = StyleOf("Card"), CornerRadius = new CornerRadius(6), Padding = new Thickness(8, 3, 8, 3), IsHitTestVisible = false,
                Child = new TextBlock { FontSize = 12.5, FontWeight = FontWeights.SemiBold },
            };
            OverlayLayer.Children.Add(_zoomBubble);
        }
        ((TextBlock)_zoomBubble.Child).Text = Math.Round(slider.Zoom * 100).ToString(CultureInfo.CurrentCulture) + "%";
        _zoomBubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Point p = slider.TranslatePoint(new Point(slider.ThumbX, slider.ActualHeight + 6), OverlayLayer);
        Canvas.SetLeft(_zoomBubble, p.X - _zoomBubble.DesiredSize.Width / 2);
        Canvas.SetTop(_zoomBubble, p.Y);
    }

    // ---- menus ----

    private ToggleButton MenuRow(PdfIconData? icon, string text, Action click, bool isChecked = false, bool submenu = false,
        bool enabled = true, double minWidth = 220, UIElement? extra = null)
    {
        var dock = new DockPanel { LastChildFill = true };
        var lead = new PdfIconView(icon, 18) { Margin = new Thickness(0, 0, 10, 0), Visibility = icon == null ? Visibility.Collapsed : Visibility.Visible };
        DockPanel.SetDock(lead, Dock.Left);
        dock.Children.Add(lead);
        if (submenu || isChecked)
        {
            var trail = new PdfIconView(Icons[submenu ? PdfIcon.Next : PdfIcon.Apply], 16) { Margin = new Thickness(12, 0, 0, 0) };
            DockPanel.SetDock(trail, Dock.Right);
            dock.Children.Add(trail);
        }
        if (extra != null)
        {
            if (extra is FrameworkElement fe)
            {
                fe.VerticalAlignment = VerticalAlignment.Center;
                fe.Margin = new Thickness(12, 0, 0, 0);
            }
            DockPanel.SetDock(extra, Dock.Right);
            dock.Children.Add(extra);
        }
        dock.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        var row = new PdfChromeButton { Style = StyleOf("MenuRow"), Content = dock, IsEnabled = enabled, MinWidth = minWidth, IsChecked = isChecked };
        row.Click += (_, _) =>
        {
            if (!submenu)
                ClosePopups();
            click();
        };
        return row;
    }

    private Border MenuSeparator()
    {
        var line = new Border { Height = 1, Margin = new Thickness(6, 4, 6, 4) };
        line.SetResourceReference(Border.BackgroundProperty, PdfViewerBrushes.Line);
        return line;
    }

    // Separators only between groups.
    private static StackPanel Tidy(StackPanel panel)
    {
        for (int i = panel.Children.Count - 1; i >= 0; i--)
        {
            bool sep = panel.Children[i] is Border;
            bool prevSep = i == 0 || panel.Children[i - 1] is Border;
            bool last = i == panel.Children.Count - 1;
            if (sep && (prevSep || last))
                panel.Children.RemoveAt(i);
        }
        return panel;
    }

    private UIElement BuildMenu()
    {
        var panel = new StackPanel();
        bool open = Document != null;
        if (Toolbar.Has(PdfFeatures.Open))
            panel.Children.Add(MenuRow(Icons[PdfIcon.Open], Text("Menu.Open"), OpenWithDialog));
        if (Toolbar.Has(PdfFeatures.Save))
        {
            panel.Children.Add(MenuRow(Icons[PdfIcon.Save], Text("Menu.Save"), () => Save(), enabled: open));
            panel.Children.Add(MenuRow(Icons[PdfIcon.SaveAs], Text("Menu.SaveAs"), () => SaveAs(), enabled: open));
        }
        if (Toolbar.Has(PdfFeatures.Print))
            panel.Children.Add(MenuRow(Icons[PdfIcon.Print], Text("Menu.Print"), Print, enabled: open));
        panel.Children.Add(MenuSeparator());
        if (_phone && Toolbar.Has(PdfFeatures.Zoom))
        {
            panel.Children.Add(MenuRow(Icons[PdfIcon.FitWidth], Text("Zoom.FitWidth"), () => Controller.ZoomMode = PdfZoomMode.FitWidth,
                isChecked: Controller.ZoomMode == PdfZoomMode.FitWidth, enabled: open));
            panel.Children.Add(MenuRow(Icons[PdfIcon.FitPage], Text("Zoom.FitPage"), () => Controller.ZoomMode = PdfZoomMode.FitPage,
                isChecked: Controller.ZoomMode == PdfZoomMode.FitPage, enabled: open));
        }
        if (Toolbar.Has(PdfFeatures.PageLayout))
        {
            ToggleButton? layout = null;
            layout = MenuRow(Icons[PdfIcon.TwoPages], Text("Menu.PageLayout"), () => TogglePopup(layout!, BuildLayoutMenu, level: 1, beside: true), submenu: true);
            panel.Children.Add(layout);
        }
        if (Toolbar.Has(PdfFeatures.Rotate))
            panel.Children.Add(MenuRow(Icons[PdfIcon.Rotate], Text("Menu.RotateView"), () => Controller.RotateClockwise(), enabled: open));
        panel.Children.Add(MenuSeparator());
        if (AllowEditing && HasModes)
            panel.Children.Add(MenuRow(Icons[PdfIcon.Flatten], Text("Menu.Flatten"), Flatten, enabled: open));
        if (Toolbar.Has(PdfFeatures.Properties))
            panel.Children.Add(MenuRow(Icons[PdfIcon.Properties], Text("Menu.Properties"), ShowProperties, enabled: open));
        var items = Toolbar.Items.Where(i => i.Zone == PdfToolbarZone.Menu).ToList();
        if (items.Count > 0)
        {
            panel.Children.Add(MenuSeparator());
            foreach (PdfToolbarItem item in items)
                panel.Children.Add(MenuRow(item.Icon, item.Text, () => item.Click?.Invoke(Controller), enabled: item.IsEnabled));
        }
        return Tidy(panel);
    }

    private UIElement BuildLayoutMenu()
    {
        var panel = new StackPanel();
        void Add(PdfIcon icon, string key, PdfPageLayout layout) =>
            panel.Children.Add(MenuRow(Icons[icon], Text(key), () => Controller.Layout = layout, isChecked: Controller.Layout == layout, minWidth: 230));
        Add(PdfIcon.SinglePage, "Menu.SinglePage", PdfPageLayout.SinglePage);
        Add(PdfIcon.Pages, "Menu.Continuous", PdfPageLayout.Continuous);
        Add(PdfIcon.TwoPages, "Menu.TwoPages", PdfPageLayout.TwoPage);
        Add(PdfIcon.TwoPages, "Menu.TwoPagesContinuous", PdfPageLayout.TwoPageContinuous);
        panel.Children.Add(MenuSeparator());
        panel.Children.Add(MenuRow(Icons[PdfIcon.Outline], Text("Menu.CoverPage"), () => Controller.ShowCoverPage = !Controller.ShowCoverPage,
            isChecked: Controller.ShowCoverPage, minWidth: 230));
        return panel;
    }

    private UIElement BuildMoreMenu()
    {
        var panel = new StackPanel();
        if (Toolbar.Has(PdfFeatures.Comments))
            panel.Children.Add(MenuRow(Icons[PdfIcon.Comments], Text("Comments"), () => ToggleRightPanel(PdfRightPanel.Comments), isChecked: _rightPanel == PdfRightPanel.Comments));
        if (Toolbar.Has(PdfFeatures.Tools))
        {
            panel.Children.Add(MenuSeparator());
            panel.Children.Add(MenuRow(Icons[PdfIcon.Hand], Text("Tool.Hand"), () => OnToolButton(PdfTool.Pan), isChecked: Controller.Tool == PdfTool.Pan));
            panel.Children.Add(MenuRow(Icons[PdfIcon.Select], Text("Tool.Select"), () => OnToolButton(PdfTool.Select), isChecked: Controller.Tool == PdfTool.Select));
        }
        var items = Toolbar.Items.Where(i => i.Zone is PdfToolbarZone.Left or PdfToolbarZone.Right).ToList();
        if (items.Count > 0)
        {
            panel.Children.Add(MenuSeparator());
            foreach (PdfToolbarItem item in items)
            {
                if (item.Tool is PdfTool tool)
                    panel.Children.Add(MenuRow(item.Icon ?? Icons[IconOfTool(tool)], item.Text, () => OnToolButton(tool), isChecked: Controller.Tool == tool));
                else
                    panel.Children.Add(MenuRow(item.Icon, item.Text, () => item.Click?.Invoke(Controller), enabled: item.IsEnabled));
            }
        }
        return Tidy(panel);
    }

    private void Flatten()
    {
        if (Document == null)
            return;
        if (PdfDialogs.Show(this, Text("Menu.Flatten"), Strings.Get("Menu.Flatten.Confirm",
                "The annotations and form fields of every page become part of the page content and can no longer be edited. Flatten the document?"),
                PdfDialogButtons.OkCancel) != true)
            return;
        for (int i = 0; i < Document.PageCount; i++)
            Document.GetPage(i).Flatten();
        _commentsDirty = _attachmentsDirty = true;
        RefreshPanels();
    }

    private void ShowProperties()
    {
        if (Document != null)
            PdfDialogs.Properties(this, Document, Strings);
    }

    // ---- popups (in the overlay layer, so that they work on every platform and in snapshots) ----

    private void TogglePopup(FrameworkElement owner, Func<UIElement> build, int level = 0, bool beside = false)
    {
        int existing = _popups.FindIndex(p => p.Owner == owner);
        if (existing >= 0)
        {
            ClosePopups(existing);
            return;
        }
        ShowPopup(owner, build(), level, beside);
    }

    private void ShowPopup(FrameworkElement owner, UIElement content, int level, bool beside)
    {
        ClosePopups(level);
        var card = new Border { Style = StyleOf("Card"), Padding = new Thickness(4), Child = content };
        OverlayLayer.Children.Add(card);
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size size = card.DesiredSize;
        Point p = beside
            ? owner.TranslatePoint(new Point(owner.ActualWidth + 6, -5), OverlayLayer)
            : owner.TranslatePoint(new Point(0, owner.ActualHeight + 6), OverlayLayer);
        double maxX = Math.Max(4, OverlayLayer.ActualWidth - size.Width - 4);
        if (beside && p.X > maxX)
            p.X = owner.TranslatePoint(new Point(0, 0), OverlayLayer).X - size.Width - 6;
        Canvas.SetLeft(card, Math.Clamp(p.X, 4, maxX));
        Canvas.SetTop(card, Math.Clamp(p.Y, 4, Math.Max(4, OverlayLayer.ActualHeight - size.Height - 4)));
        _popups.Add((card, owner));
        if (owner is PdfChromeButton { Style: var s } b && s != StyleOf("MenuRow"))
            b.IsChecked = true;
    }

    /// <summary>Closes the popups from a level up (0: all).</summary>
    private void ClosePopups(int level = 0)
    {
        for (int i = _popups.Count - 1; i >= level && i >= 0; i--)
        {
            (Border card, FrameworkElement? owner) = _popups[i];
            OverlayLayer.Children.Remove(card);
            _popups.RemoveAt(i);
            if (owner is PdfChromeButton b && b.Style != StyleOf("MenuRow"))
                b.IsChecked = false;
        }
        if (level == 0)
            UpdateChromeState();
    }

    private bool IsWithin(DependencyObject? element, DependencyObject ancestor)
    {
        for (DependencyObject? e = element; e != null; e = e is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(e) : LogicalTreeHelper.GetParent(e))
        {
            if (e == ancestor)
                return true;
        }
        return false;
    }

    private void OnRootPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_popups.Count == 0)
            return;
        var source = e.OriginalSource as DependencyObject;
        if (_popups.Any(p => IsWithin(source, p.Card)))
            return;
        // A click on the button that opened the menu closes it (and does not open it again).
        bool onOwner = _popups[0].Owner is FrameworkElement owner && IsWithin(source, owner);
        ClosePopups();
        if (onOwner)
            e.Handled = true;
    }

    // ---- panes: sidebar and right panel (side by side, or over the pages on phones) ----

    private void LayoutPanes()
    {
        bool sidebar = ShowSidebar && HasSidebar;
        SidebarPane.Visibility = sidebar ? Visibility.Visible : Visibility.Collapsed;
        bool right = _rightPanel != PdfRightPanel.None && (_rightPanel == PdfRightPanel.Search ? Toolbar.Has(PdfFeatures.Search) : Toolbar.Has(PdfFeatures.Comments));
        RightPane.Visibility = right ? Visibility.Visible : Visibility.Collapsed;
        SearchPanel.Visibility = _rightPanel == PdfRightPanel.Search ? Visibility.Visible : Visibility.Collapsed;
        CommentsPanel.Visibility = _rightPanel == PdfRightPanel.Comments ? Visibility.Visible : Visibility.Collapsed;
        double width = ActualWidth > 0 ? ActualWidth : 1000;
        if (_phone)
        {
            Grid.SetColumn(SidebarPane, 1);
            Grid.SetColumn(RightPane, 1);
            SidebarPane.HorizontalAlignment = HorizontalAlignment.Left;
            RightPane.HorizontalAlignment = HorizontalAlignment.Right;
            SidebarPane.Width = Math.Min(280, width * 0.82);
            RightPane.Width = Math.Min(340, width * 0.9);
            var shadow = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 0, Opacity = 0.25, Color = Colors.Black };
            SidebarPane.Effect = shadow;
            RightPane.Effect = shadow;
        }
        else
        {
            Grid.SetColumn(SidebarPane, 0);
            Grid.SetColumn(RightPane, 2);
            SidebarPane.HorizontalAlignment = RightPane.HorizontalAlignment = HorizontalAlignment.Stretch;
            SidebarPane.Width = 232;
            RightPane.Width = width < 900 ? 280 : 320;
            SidebarPane.Effect = RightPane.Effect = null;
        }
        PageNavigator.Visibility = Toolbar.Has(PdfFeatures.PageNavigator) && Document != null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToggleRightPanel(PdfRightPanel panel) => ShowRightPanel(_rightPanel == panel ? PdfRightPanel.None : panel);

    private void ShowRightPanel(PdfRightPanel panel)
    {
        _rightPanel = panel;
        if (_phone && panel != PdfRightPanel.None && ShowSidebar)
            ShowSidebar = false;
        if (panel == PdfRightPanel.Comments && _commentsDirty)
            RefreshComments();
        if (panel == PdfRightPanel.Search)
            RefreshSearchResults();
        LayoutPanes();
        UpdateChromeState();
        if (panel == PdfRightPanel.None && RightPane.IsKeyboardFocusWithin)
            PageView.Focus();
    }

    private void OnClosePanel(object sender, RoutedEventArgs e) => ShowRightPanel(PdfRightPanel.None);

    private void BuildSidebarChrome()
    {
        Segments.Children.Clear();
        var panels = new List<(PdfSidebarPanel Panel, string Key, PdfIcon Icon)>();
        if (Toolbar.Has(PdfFeatures.Pages))
            panels.Add((PdfSidebarPanel.Thumbnails, "Sidebar.Pages", PdfIcon.Pages));
        if (Toolbar.Has(PdfFeatures.Outline))
            panels.Add((PdfSidebarPanel.Outline, "Sidebar.Outline", PdfIcon.Outline));
        if (Toolbar.Has(PdfFeatures.Attachments))
            panels.Add((PdfSidebarPanel.Attachments, "Sidebar.Attachments", PdfIcon.Attachment));
        if (panels.Count > 0 && !panels.Any(p => p.Panel == _sidebarPanel))
            _sidebarPanel = panels[0].Panel;
        // Icon segments (the names as tooltips): no truncated texts in any language.
        foreach ((PdfSidebarPanel panel, string key, PdfIcon icon) in panels)
        {
            var b = new PdfChromeButton { Style = StyleOf("Segment"), Content = IconOf(icon, 18), ToolTip = Text(key), Tag = panel };
            b.Click += (_, _) => SelectSidebarPanel(panel);
            Segments.Children.Add(b);
        }
        SegmentBox.Visibility = panels.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        SelectSidebarPanel(_sidebarPanel);

        AttachmentButtons.Children.Clear();
        _openAttachmentButton = Button(PdfIcon.Open, Strings.Get("Attachments.Open", "Open"), OpenAttachment);
        _saveAttachmentButton = Button(PdfIcon.SaveAs, Strings.Get("Attachments.SaveAs", "Save as…"), SaveAttachment);
        AttachmentButtons.Children.Add(_openAttachmentButton);
        AttachmentButtons.Children.Add(_saveAttachmentButton);
        _addAttachmentButton = _removeAttachmentButton = null;
        if (AllowEditing)
        {
            _addAttachmentButton = Button(PdfIcon.Add, Strings.Get("Attachments.Add", "Attach a file…"), AddAttachment);
            _removeAttachmentButton = Button(PdfIcon.Delete, Strings.Get("Attachments.Remove", "Remove"), RemoveAttachment);
            AttachmentButtons.Children.Add(Separator());
            AttachmentButtons.Children.Add(_addAttachmentButton);
            AttachmentButtons.Children.Add(_removeAttachmentButton);
        }
        UpdateAttachmentButtons();
    }

    private void SelectSidebarPanel(PdfSidebarPanel panel)
    {
        if (panel == PdfSidebarPanel.Comments)
            return;
        _sidebarPanel = panel;
        foreach (PdfChromeButton b in Segments.Children.OfType<PdfChromeButton>())
            b.IsChecked = b.Tag is PdfSidebarPanel p && p == panel;
        ThumbnailList.Visibility = panel == PdfSidebarPanel.Thumbnails ? Visibility.Visible : Visibility.Collapsed;
        OutlineTree.Visibility = panel == PdfSidebarPanel.Outline ? Visibility.Visible : Visibility.Collapsed;
        AttachmentsPanel.Visibility = panel == PdfSidebarPanel.Attachments ? Visibility.Visible : Visibility.Collapsed;
        if (panel == PdfSidebarPanel.Attachments && _attachmentsDirty)
            RefreshAttachments();
    }

    private void BuildPanelsChrome()
    {
        SearchTitle.Text = Text("Search");
        SearchPlaceholder.Text = Text("Search.Placeholder");
        SearchBoxIcon.Icon = Icons[PdfIcon.Search];
        CloseSearchButton.Content = IconOf(PdfIcon.Close, 18);
        CloseSearchButton.ToolTip = Text("Close") + " (Esc)";
        FindPreviousButton.Content = IconOf(PdfIcon.Up, 18);
        FindPreviousButton.ToolTip = Text("Search.Previous") + " (Shift+F3)";
        FindNextButton.Content = IconOf(PdfIcon.Down, 18);
        FindNextButton.ToolTip = Text("Search.Next") + " (F3)";
        MatchCaseBox.Content = new TextBlock { Text = Text("Search.MatchCase") };
        WholeWordBox.Content = new TextBlock { Text = Text("Search.WholeWords") };
        CommentsTitle.Text = Text("Comments");
        CloseCommentsButton.Content = IconOf(PdfIcon.Close, 18);
        CloseCommentsButton.ToolTip = Text("Close");
        EditCommentButton.Content = IconOf(PdfIcon.Draw, 18);
        EditCommentButton.ToolTip = Text("Comments.Edit");
        DeleteCommentButton.Content = IconOf(PdfIcon.Delete, 18);
        DeleteCommentButton.ToolTip = Text("Delete");
        PreviousButton.Content = IconOf(PdfIcon.Previous);
        PreviousButton.ToolTip = Text("Page.Previous");
        NextButton.Content = IconOf(PdfIcon.Next);
        NextButton.ToolTip = Text("Page.Next");
        EmptyText.Text = Strings.Get("Viewer.Empty", "Open a PDF document");
        UpdateSearchStatus();
    }
}
