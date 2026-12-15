# WPF-NT.PdfViewer

A PDF viewer control for [WPF NT](https://github.com/iceteagroup/WPF-NT) (WPF on Linux, macOS, Windows, Android and
iOS), built on [PDFium](https://pdfium.googlesource.com/pdfium/) through the bblanchon.PDFium packages. The same
viewer for WinForms-NT is in [WinForms-NT.PdfViewer](https://github.com/iceteagroup/WinForms-NT.PdfViewer); both share
the engine, PdfViewer.Core, from [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core) (the core/ submodule).

It is the PDF viewer used in [WPF-NT](https://wpf-nt.org).

![The viewer in Annotate mode, with the comments panel](docs/images/toolbar.png)

## Features

- **One bar, three zones**: on the left the menu, the sidebar, a fit button (fit width / fit page) with a zoom slider
  (10%–800%, snaps to 100% and to the fits, double click for 100%), hand and select; in the center the modes as tabs
  (View, Annotate, Fill & Sign, Redact, and the application's own); on the right search and comments.
- **Modes**: only the active mode shows its tool row. Annotate: highlight, underline, strikeout, drawing, typed text
  (inline editor), sticky notes, color, thickness or font size, undo, redo, delete. Fill & Sign: form field
  highlighting, signatures (drawn on a pad or typed), stamps (APPROVED, DRAFT, CONFIDENTIAL... or custom), text.
  Redact: mark areas or text, then apply (the content is removed, not covered). See [EDITING.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/EDITING.md).
- **Menu**: open, save, save as, print; page layout (single page, continuous, two pages, two pages continuous, cover
  page); rotate; flatten annotations; document properties.
- **Sidebar**: page thumbnails, the outline, attachments (document attachments and file attachment annotations: open,
  save as, add, remove).
- **Panels** (right): search (match case, whole words, every result with its page and the words around it; Ctrl+F,
  F3, Shift+F3, Esc) and comments (by page, replies indented; select, edit, delete).
- **Page navigator**: floating over the pages (previous, page number or label, next).
- **Pages**: rendered in tiles on a background thread at the screen's resolution, sharp at any zoom; text selection
  and copy; links inside the document and to web sites; tooltips with the text of comments.
- **Forms**: text fields, multi-line fields, check boxes, radio buttons, combo boxes and list boxes are filled in
  place (PDFium's form filler), with copy, cut, paste and undo; the values are saved with the document.
- **Configurable**: modes, tools, every part of the viewer, text or icon tabs, the application's own buttons and modes.
- **Themable**: light and dark (after the WPF NT theme), every color replaceable, in code or with resources; every icon
  and every text replaceable.
- **Phones** (narrower than 600 pixels): the modes become a drop-down, zoom is pinched, rare items go into a ⋯ menu,
  the tool row scrolls, the sidebar and the panels slide over the pages.
- **Touch**: one finger uses the tool (scrolls with the select tool), two fingers pan and pinch-zoom; the on-screen
  keyboard for form fields.

<p><img src="docs/images/toolbar-dark.png" width="520" alt="Dark theme with an orange accent"> <img src="docs/images/toolbar-phone.png" width="200" alt="The phone layout"></p>

## Using it

```xml
<Window xmlns:pdf="clr-namespace:WpfNt.PdfViewer;assembly=WpfNt.PdfViewer" ...>
  <pdf:PdfViewer x:Name="Viewer" />
</Window>
```

```csharp
Viewer.Open("document.pdf");     // asks for the password of encrypted files
```

| Member | |
|---|---|
| Open(path), Open(stream), SetDocument(document), Close() | Opens a document (the file is read into memory) |
| Save(), SaveAs(), SaveTo(path) | Saves form values, annotations and edits |
| Print() | Prints with PrintDialog and a paginator of rendered pages |
| Modes, Features, TabStyle | Dependency properties: the tabs, the parts shown, text or icon tabs |
| ShowToolbar, ShowSidebar, AllowEditing | Dependency properties: the bar, the sidebar, editing (false: a pure viewer) |
| ToolbarItems, CustomModes | The application's buttons and modes, from XAML |
| Toolbar, Theme, Icons, Strings | The options, colors, icons and texts, from code (shared with the WinForms viewer) |
| Search(text, matchCase, wholeWord), ShowSearch, SidebarPanel | Search; the panel shown |
| LinkClicked, DocumentChanged, DocumentTitleChanged | Events |
| Controller | The PdfViewController: zoom, layout, rotation, mode, tool, search, selection, navigation, undo, redaction... |
| Document | The PdfDocument: pages, text, outline, attachments, annotations, form, editing, Save |

ShowEditToolbar still works: true offers every mode (the default), false none.

### Configuring the toolbar

In XAML: the modes and the parts of the viewer, the application's buttons (with commands) and modes.

```xml
<pdf:PdfViewer Modes="Annotate, FillAndSign" Features="All" TabStyle="Icons">
  <pdf:PdfViewer.ToolbarItems>
    <pdf:PdfToolbarButton Zone="Right" ToolTip="Share" Command="{Binding ShareCommand}"
                          IconPath="M4 12v7a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-7M16 6l-4-4-4 4M12 2v13" />
    <pdf:PdfToolbarButton Zone="Menu" ToolTip="Send by e-mail" Click="OnSend" />
  </pdf:PdfViewer.ToolbarItems>
  <pdf:PdfViewer.CustomModes>
    <pdf:PdfMode Id="review" Header="Review" IconPath="M9 11l3 3 8-8">
      <pdf:PdfToolItem Tool="Highlight" />
      <pdf:PdfToolItem Tool="Note" />
      <pdf:PdfToolbarButton ToolTip="Approve" IconPath="M5 12l5 5 9-10" Command="{Binding ApproveCommand}" />
    </pdf:PdfMode>
  </pdf:PdfViewer.CustomModes>
</pdf:PdfViewer>
```

In code, through Toolbar (the same PdfToolbarOptions as the WinForms viewer's):

```csharp
Viewer.Toolbar.Modes = PdfModes.Annotate | PdfModes.Redact;            // PdfModes.None: no tabs
Viewer.Toolbar.AnnotateTools = PdfAnnotateTools.All & ~PdfAnnotateTools.Draw;
Viewer.Toolbar.Features = PdfFeatures.All & ~(PdfFeatures.Print | PdfFeatures.Attachments);
Viewer.Toolbar.TabStyle = PdfTabStyle.Icons;                          // no tab texts to translate
Viewer.Toolbar.Items.Add(new PdfToolbarItem
{
    Text = "Share", Zone = PdfToolbarZone.Right, Icon = PdfIconData.FromSvgPath("M4 12v7..."),
    Click = controller => Share(controller.Document),
});
Viewer.Toolbar.AddMode("review", "Review", PdfIconData.FromSvgPath("M9 11l3 3 8-8"),
    PdfToolbarItem.ForTool(PdfTool.Highlight), PdfToolbarItem.ForTool(PdfTool.Note));
Viewer.Controller.Mode = PdfViewerMode.Annotate;                       // or SetCustomMode("review")
```

### Colors, icons and texts

The colors start light or dark after the WPF NT theme. Change any of them in code, or define brushes with the keys of
PdfViewerBrushes (PdfViewer.Accent, PdfViewer.Background, PdfViewer.Canvas...) in the application's or the
window's resources: they win over the theme.

```csharp
Viewer.Theme.CopyFrom(PdfViewerTheme.Dark);
Viewer.Theme.Accent = PdfColor.FromRgb(0xF5, 0x9E, 0x0B);
Viewer.Icons[PdfIcon.Search] = PdfIconData.FromSvgPath("M10 4a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM20 20l-5.6-5.6");
Viewer.Strings["Mode.Annotate"] = "Kommentieren";                     // or Strings.Load(translation)
```

```xml
<Application.Resources>
  <SolidColorBrush x:Key="PdfViewer.Accent" Color="#0F766E" />
  <SolidColorBrush x:Key="PdfViewer.AccentSoft" Color="#CCFBF1" />
</Application.Resources>
```

Icons are SVG path data on a 24×24 grid (stroked, or filled with PdfIconPaint.Fill; layers may have a fixed color);
PdfViewerStrings.English lists every text key.

The engine can be used without the control (PdfEngine namespace): PdfDocument.Load, PdfRenderer.Render,
PdfPage.GetText, PdfPage.AddMarkup, PdfPage.Redact, PdfDocument.Save...

<p><img src="docs/images/android-view.png" width="260" alt="The demo on Android, phone layout"> <img src="docs/images/android-modes.png" width="260" alt="The mode menu on Android"></p>

## Building

The library and the demo use the WPF-NT project SDK (version in global.json). NuGet.config takes it from the
local feed of a WPF NT checkout next to this one (../wpf-nt/artifacts/packages, written by
eng/WPF-NT/make-prebuilt.sh and eng/WPF-NT/pack-sdk.sh); to use a release from nuget.org
instead, add `IceTeaGroup.WPF-NT` to the nuget.org mapping in NuGet.config.

The packages are published under the IceTeaGroup.* prefix on nuget.org: this control is IceTeaGroup.WPF-NT.PdfViewer
(formerly WpfNt.PdfViewer), and the WPF-NT SDK is IceTeaGroup.WPF-NT (formerly WPF-NT; Sdk="IceTeaGroup.WPF-NT").

```bash
git clone https://github.com/iceteagroup/wpf-nt
(cd wpf-nt && eng/WPF-NT/make-prebuilt.sh /tmp/prebuilt-x64 && eng/WPF-NT/pack-sdk.sh --x64 /tmp/prebuilt-x64)
git clone --recursive https://github.com/iceteagroup/WPF-NT.PdfViewer
cd WPF-NT.PdfViewer
dotnet test core/tests/PdfViewer.Tests   # the engine and the view controller (34 tests)
tools/snapshot.sh                        # the demo, headless: drives the viewer, checks, writes PNGs
dotnet run --project samples/PdfViewerDemo [file.pdf]
dotnet pack src/WpfNt.PdfViewer -c Release   # the package IceTeaGroup.WPF-NT.PdfViewer (WpfNt.PdfViewer.nuspec)
```

The engine is the core/ submodule ([PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core)): clone with --recursive, or run
git submodule update --init in an existing checkout. To move to the latest engine: git submodule update --remote
core, then commit core.

PDFium comes from bblanchon.PDFium.Win32, .Linux and .macOS for desktop applications, bblanchon.PDFium.Android
and bblanchon.PDFium.iOS for mobile ones. The package carries the control and PdfViewer.Core.dll, and has a
dependency group per platform, so that each application gets the PDFium build of its platform (an Android application
must not get the Linux one); in iOS applications its build files embed the PDFium framework.

### Android and iOS

WPF-NT.PdfViewer.Mobile.slnx holds the Android and iOS demos (samples/PdfViewerDemo.Android,
samples/PdfViewerDemo.iOS): the desktop demo's App.xaml and MainWindow.xaml hosted by WPF NT's Android and iOS
backends, opening a copy of the bundled sample. They need an IceTeaGroup.WPF-NT package with those backends, and with the arm64
build of WPF NT for phones (arm64 RIDs take it; a package without it falls back to the x64 build, which is what the
emulator run below used):

```bash
eng/WPF-NT/make-prebuilt.sh /tmp/prebuilt-x64
WPFNT_PLATFORM=arm64 eng/WPF-NT/make-prebuilt.sh /tmp/prebuilt-arm64
eng/WPF-NT/pack-sdk.sh --x64 /tmp/prebuilt-x64 --arm64 /tmp/prebuilt-arm64 --android --ios-ref   # android workload, ANDROID_SDK_ROOT
```

```bash
dotnet workload install android
dotnet build samples/PdfViewerDemo.Android -p:AndroidSdkDirectory=<sdk>     # an APK for arm64 phones and x64 emulators
adb install -r samples/PdfViewerDemo.Android/bin/Debug/net10.0-android/org.wpfnt.pdfviewer-Signed.apk

dotnet build samples/PdfViewerDemo.iOS -r iossimulator-arm64               # macOS with Xcode and the ios workload
tools/ios-compile-check.sh                                                  # any OS: type-checks the iOS code
```

.github/workflows/ios.yml (started by hand: Actions > iOS > Run workflow) packs WPF-NT on a macOS runner, builds the iOS
demo, checks that the app embeds the PDFium framework, runs it on an iPhone simulator and uploads screenshots and its
log. It checks out iceteagroup/WPF-NT and the core/ submodule, both public: no token or secret is needed.

The demos reference the projects, not the package: core/build/PdfViewer.Pdfium.targets (imported by
Directory.Build.targets) gives them the PDFium build of their platform. Applications using the package need nothing.

WPF-NT.PdfViewer.slnx holds the library, the engine and its tests (from core/) and the demo: open it in Visual Studio (17.13 or later) or Rider, or dotnet build WPF-NT.PdfViewer.slnx / dotnet test WPF-NT.PdfViewer.slnx.

## Layout

| Path | |
|---|---|
| core | The engine, the [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core) submodule (shared with WinForms-NT.PdfViewer): src/PdfViewer.Core (PDFium bindings, document model, tile rendering, view controller), its tests, samples/files/sample.pdf, the PDFium build files, the docs |
| src/WpfNt.PdfViewer | The control: PdfViewer (XAML; its chrome in PdfViewer.Chrome.cs), chrome controls (icons, buttons, zoom slider), PdfPageView, dialogs, sidebar items, print paginator |
| samples/PdfViewerDemo | A window with the viewer; --snapshot &lt;folder&gt; runs it headless (its window is shared with the mobile demos) |
| samples/PdfViewerDemo.Android, samples/PdfViewerDemo.iOS | The demo on Android and iOS |
| src/WpfNt.PdfViewer/WpfNt.PdfViewer.nuspec | The package: the control, PdfViewer.Core.dll, a PDFium dependency group per platform |
| tools/ios-compile-check.sh | Type-checks the iOS demo without macOS |

[ARCHITECTURE.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/ARCHITECTURE.md) (in PdfViewer-NT.Core) explains how it works.

## Status

Verified on Linux with WPF NT's headless platform: every mode and its tool row, every panel, the menu, search, form
filling, the editing tools, redaction, saving, a configured toolbar, the dark theme, the phone layout, and real mouse
and keyboard input, with screenshots (tools/snapshot.sh). Android: the demo's APK builds (Debug and Release) and runs
on an Android 14 emulator (x86_64, software emulation): pages rendered sharp, a tap on a form field opens the on-screen
keyboard and scrolls the field above it, typed text and Backspace reach the field, a finger draws with the ink tool.
Not yet run on a phone. iOS: the demo's code is type-checked against the iOS reference assembly and WPF NT's iOS backend, and the PDFium
frameworks were checked (dynamic libraries for the device and both simulators, every function the engine binds, the
install name the engine loads); the app has not been built on macOS yet (.github/workflows/ios.yml does it, once its token secret is set). Not yet
run on a real desktop display.
Touch, pinch, the on-screen keyboard and the dialogs are written but untested. Printing builds the job, but WPF NT's
System.Printing does not print yet. Digital (certificate) signatures are planned, not done: see
[EDITING.md](https://github.com/iceteagroup/PdfViewer-NT.Core/blob/main/docs/EDITING.md).

WPF NT issues worked around here: GridView column headers fail off Windows (the attachments panel uses a ListBox), and the
space bar raises no TextInput (the view types the space into form fields itself). Off Windows WPF NT has no
MessageBox or file dialogs, so the viewer has its own.

## Code of conduct

This project follows the [Contributor Covenant](CODE_OF_CONDUCT.md).

## The NT family

| Project | What it is | Website | Source |
|---|---|---|---|
| SystemDrawing-NT | System.Drawing, fully managed: the drawing engine under the other three | [system-drawing.org](https://system-drawing.org) | [iceteagrouplab/System.Drawing.Managed](https://github.com/iceteagrouplab/System.Drawing.Managed) |
| WinForms-NT | Windows Forms on every platform | [winforms-nt.org](https://winforms-nt.org) | [iceteagroup/WinForms-NT](https://github.com/iceteagroup/WinForms-NT) |
| WPF-NT | WPF on every platform | [wpf-nt.org](https://wpf-nt.org) | [iceteagroup/WPF-NT](https://github.com/iceteagroup/WPF-NT) |
| MAUI-NT | .NET MAUI on every platform, every control drawn | [maui-nt.org](https://maui-nt.org) | [iceteagroup/MAUI-NT](https://github.com/iceteagroup/MAUI-NT) |

Tools for each framework:

| | WinForms-NT | WPF-NT | MAUI-NT |
|---|---|---|---|
| Visual designer | [WinForms-NT-Designer](https://github.com/iceteagroup/WinForms-NT-Designer) | [WPF-NT-Designer](https://github.com/iceteagroup/WPF-NT-Designer) | [MAUI-NT-Designer](https://github.com/iceteagroup/MAUI-NT-Designer) |
| PDF viewer | [WinForms-NT.PdfViewer](https://github.com/iceteagroup/WinForms-NT.PdfViewer) | **WPF-NT.PdfViewer** (this repository) | [MAUI-NT.PdfViewer](https://github.com/iceteagroup/MAUI-NT.PdfViewer) |

Benchmarks of the drawing engine: [SDM-Benchmarks](https://github.com/iceteagroup/SDM-Benchmarks).

## Authors

Created by **Gianluca Pivato** ([Ice Tea Group](https://iceteagroup.com)), developed together with **Claude**
(Anthropic's AI model). See [AUTHORS.md](AUTHORS.md).

## License

MIT, Copyright (c) Ice Tea Group LLC: see [LICENSE.txt](LICENSE.txt). PDFium (BSD-3-Clause and Apache-2.0) and the
bblanchon.PDFium packages (Apache-2.0): see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
