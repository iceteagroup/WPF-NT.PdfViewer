// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfEngine;
using PdfEngine.Rendering;

namespace WpfNt.PdfViewer;

/// <summary>Pages of a PDF document for printing: each page rendered by PDFium (for printing) and fitted to the paper.</summary>
public sealed class PdfDocumentPaginator : DocumentPaginator
{
    private readonly PdfDocument _document;

    public PdfDocumentPaginator(PdfDocument document, Size pageSize, double dpi = 200)
    {
        _document = document;
        PageSize = pageSize;
        Dpi = dpi;
    }

    /// <summary>The resolution of the page images.</summary>
    public double Dpi { get; }

    public override bool IsPageCountValid => true;
    public override int PageCount => _document.PageCount;
    public override Size PageSize { get; set; }
    public override IDocumentPaginatorSource? Source => null;

    public override DocumentPage GetPage(int pageNumber)
    {
        PdfPage page = _document.GetPage(pageNumber);
        PdfSize size = page.Size;
        // Landscape pages on portrait paper are turned a quarter.
        bool turn = size.Width > size.Height != PageSize.Width > PageSize.Height;
        int rotation = turn ? 1 : 0;
        double scale = Dpi / 72;
        (int w, int h) = PdfRenderer.GetPixelSize(page, scale, rotation);
        PdfBitmap bitmap = PdfRenderer.Render(page, scale, rotation, 0, 0, w, h, PdfRenderFlags.Default | PdfRenderFlags.Printing);
        BitmapSource image = BitmapSource.Create(w, h, Dpi, Dpi, PixelFormats.Bgra32, null, bitmap.Pixels, bitmap.Stride);
        image.Freeze();
        double fit = Math.Min(PageSize.Width / (w * 96 / Dpi), PageSize.Height / (h * 96 / Dpi));
        double dw = w * 96 / Dpi * fit, dh = h * 96 / Dpi * fit;
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
            dc.DrawImage(image, new Rect((PageSize.Width - dw) / 2, (PageSize.Height - dh) / 2, dw, dh));
        return new DocumentPage(visual, PageSize, new Rect(PageSize), new Rect(PageSize));
    }
}
