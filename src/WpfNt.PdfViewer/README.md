[![WPF-NT.PdfViewer: PDF in your WPF app. View, sign, redact. Built on PDFium.](https://raw.githubusercontent.com/iceteagroup/WPF-NT.PdfViewer/main/docs/images/banner/banner-dark.svg)](https://wpf-nt.org)

# WpfNt.PdfViewer

**A modern PDF viewer and editor control for [WPF-NT](https://wpf-nt.org): one WPF control for Windows, Linux, macOS,
Android and iOS, built on Google's PDFium.**

![The PDF viewer in Annotate mode, with the comments panel](../../docs/images/package-hero.png)

Everything is in the package, including the PDFium native library for each platform: nothing is downloaded at run time.

## Features

| | |
|---|---|
| **View** | Sharp tile rendering at any zoom, continuous and two-page layouts, rotation, zoom slider and fit, back and forward |
| **Navigate** | Page thumbnails, outline (bookmarks), attachments, links, page numbers and labels |
| **Search** | Find with match case and whole words; the results listed with their context |
| **Comments** | The annotations of the document in a panel: notes, replies, authors and dates; edit and delete |
| **Fill & Sign** | PDF forms (text, check boxes, radio buttons, combo and list boxes) and drawn or typed signatures |
| **Annotate** | Highlight, underline, strikeout, freehand drawing, typed text, sticky notes and stamps, with undo and redo |
| **Redact** | Mark text or areas, then remove the content for good: text, images and annotations under the marks |
| **Save & print** | Save or save as (full or incremental), flatten, print with `PrintDialog` |
| **Touch** | A phone layout under 600 pixels, touch scrolling, pinch zoom, the on-screen keyboard in form fields |
| **Your look** | Tabs, tools and features as dependency properties, your own buttons and modes in XAML, theme colors, vector icons and texts |

## Get started

```shell
dotnet add package IceTeaGroup.WPF-NT.PdfViewer --prerelease
```

```xml
<Window xmlns:pdf="clr-namespace:WpfNt.PdfViewer;assembly=WpfNt.PdfViewer" ...>
  <pdf:PdfViewer x:Name="Viewer" />
</Window>
```

```csharp
Viewer.Open("document.pdf");     // asks for the password of encrypted files
```

## Make it yours

```xml
<pdf:PdfViewer Modes="Annotate, FillAndSign" TabStyle="Icons">
  <pdf:PdfViewer.ToolbarItems>
    <pdf:PdfToolbarButton Zone="Right" ToolTip="Share" Command="{Binding ShareCommand}"
                          IconPath="M4 12v7a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-7M16 6l-4-4-4 4M12 2v13" />
  </pdf:PdfViewer.ToolbarItems>
  <pdf:PdfViewer.CustomModes>
    <pdf:PdfMode Id="review" Header="Review" IconPath="M9 11l3 3 8-8">
      <pdf:PdfToolItem Tool="Highlight" />
      <pdf:PdfToolItem Tool="Note" />
    </pdf:PdfMode>
  </pdf:PdfViewer.CustomModes>
</pdf:PdfViewer>
```

```csharp
Viewer.Theme.CopyFrom(PdfViewerTheme.Dark);                    // a preset...
Viewer.Theme.Accent = PdfColor.FromRgb(0xF5, 0x9E, 0x0B);      // ...and your accent
Viewer.Icons[PdfIcon.Search] = PdfIconData.FromSvgPath("M10 4a6 6 0 1 0 0 12 6 6 0 0 0 0-12zM20 20l-5.6-5.6");
Viewer.Strings["Mode.Annotate"] = "Kommentieren";             // or Strings.Load(translation)
```

![Dark theme with an orange accent, and the phone layout](../../docs/images/package-desktop.png)

## On phones and tablets

The same control on Android and iOS: the mode tabs become a drop-down and the tools a row under the bar.

![The viewer on Android: the phone layout, and the mode drop-down](../../docs/images/package-mobile.png)

## Learn more

- [Documentation and samples](../../README.md): configuration, the engine, building for Android and iOS
- [WPF-NT](https://wpf-nt.org): WPF on every platform
- The same viewer for WinForms-NT: [WinFormsNT.PdfViewer](https://github.com/iceteagroup/WinForms-NT.PdfViewer)
- The engine underneath comes with the package (`PdfViewer.Core.dll`, the `PdfEngine` namespace) and works without the
  control too: load, render, extract text, fill forms, annotate, redact and save. Its source:
  [PdfViewer-NT.Core](https://github.com/iceteagroup/PdfViewer-NT.Core)

PDFium (BSD-3-Clause and Apache-2.0) and the `bblanchon.PDFium` packages (Apache-2.0) keep their own licenses.

Created by Gianluca Pivato (Ice Tea Group), developed together with Claude (Anthropic's AI model). Copyright (c) Ice Tea Group LLC, MIT license.
