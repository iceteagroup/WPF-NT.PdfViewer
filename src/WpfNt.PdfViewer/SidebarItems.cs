// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PdfEngine;
using PdfEngine.Rendering;

namespace WpfNt.PdfViewer;

/// <summary>A page in the thumbnails panel; its image is asked for when the list shows it.</summary>
public sealed class ThumbnailItem : INotifyPropertyChanged
{
    internal const int Size = 120;
    private readonly PdfViewController _controller;
    private ImageSource? _image;

    internal ThumbnailItem(PdfViewController controller, int pageIndex, string label, PdfSize pageSize)
    {
        _controller = controller;
        PageIndex = pageIndex;
        Label = label;
        double scale = Size / Math.Max(pageSize.Width, pageSize.Height);
        Width = Math.Round(pageSize.Width * scale);
        Height = Math.Round(pageSize.Height * scale);
    }

    public int PageIndex { get; }
    public string Label { get; }
    public double Width { get; private set; }
    public double Height { get; private set; }

    /// <summary>The thumbnail (null while it is rendered; set when <see cref="Refresh"/> finds it).</summary>
    public ImageSource? Image
    {
        get
        {
            if (_image == null)
                Refresh(false);
            return _image;
        }
    }

    internal double DeviceScale { get; set; } = 1;

    internal void Refresh(bool notify)
    {
        PdfTile? tile = _controller.GetThumbnail(PageIndex, (int)Math.Round(Size * DeviceScale));
        if (tile == null)
            return;
        ImageSource image = tile.GetHostImage<ImageSource>(b =>
        {
            var source = System.Windows.Media.Imaging.BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Bgra32, null, b.Pixels, b.Stride);
            source.Freeze();
            return source;
        });
        if (ReferenceEquals(image, _image))
            return;
        _image = image;
        // Rotated views give the thumbnail the view's orientation.
        Width = tile.Width / DeviceScale;
        Height = tile.Height / DeviceScale;
        if (notify)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Width)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Height)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
        }
    }

    internal void Invalidate()
    {
        _image = null;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Image)));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Label;
}

/// <summary>The heading of a page's comments.</summary>
public sealed class CommentPageHeader(int pageIndex, string text)
{
    public int PageIndex { get; } = pageIndex;
    public string Text { get; } = text;
}

/// <summary>A comment (annotation) in the comments panel.</summary>
public sealed class CommentItem
{
    internal CommentItem(PdfAnnotation annotation, int depth)
    {
        Annotation = annotation;
        Indent = new Thickness(12 + depth * 16, 2, 0, 2);
        string author = string.IsNullOrEmpty(annotation.Author) ? string.Empty : " · " + annotation.Author;
        Header = annotation.TypeName + author;
        Date = annotation.ModificationDate?.ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;
        Text = string.IsNullOrWhiteSpace(annotation.Contents) ? "(no text)" : annotation.Contents;
        Color color = annotation.Color is PdfColor c ? Color.FromRgb(c.R, c.G, c.B) : Color.FromRgb(156, 163, 175);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        ColorBrush = brush;
    }

    public PdfAnnotation Annotation { get; }
    public Thickness Indent { get; }
    public string Header { get; }
    public string Date { get; }
    public string Text { get; }
    public Brush ColorBrush { get; }
}

/// <summary>A row of the attachments panel.</summary>
public sealed class AttachmentRow(PdfAttachment attachment)
{
    public PdfAttachment Attachment { get; } = attachment;
    public string Name => Attachment.Name;
    public string Size => FormatSize(Attachment.Size);
    public string Modified => (Attachment.ModificationDate ?? Attachment.CreationDate)?.ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;
    public string Page => Attachment.PageIndex >= 0 ? (Attachment.PageIndex + 1).ToString(CultureInfo.CurrentCulture) : string.Empty;
    public string Description => Attachment.Description;

    /// <summary>The second line: description, page, date.</summary>
    public string Details
    {
        get
        {
            var parts = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrEmpty(Description))
                parts.Add(Description);
            if (Page.Length > 0)
                parts.Add("page " + Page);
            if (Modified.Length > 0)
                parts.Add(Modified);
            return string.Join(" · ", parts);
        }
    }

    internal static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        _ => $"{bytes / (1024.0 * 1024):0.#} MB",
    };
}
