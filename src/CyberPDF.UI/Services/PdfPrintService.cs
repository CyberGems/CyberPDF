using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using CyberPDF.Common.I18n;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;

namespace CyberPDF.UI.Services;

/// <summary>
/// Prints an open PDF document. Every requested page is rendered on the PDFium
/// worker thread before the print job starts, so a failed render aborts with an
/// error instead of emitting blank pages, and the PrintPage callback only
/// paints prerendered bitmaps without touching the engine again.
/// </summary>
public static class PdfPrintService
{
    private const int MaxPrintPixelDimension = 4096;

    /// <summary>Print raster density in pixels per PDF point (200 DPI is 2 px/pt).</summary>
    private const float PrintPixelsPerPoint = 2f;

    private const int RenderTimeoutSeconds = 15;

    public static void Print(IWin32Window owner, PdfEngine engine, PdfDocument document, string? documentPath, int userRotation)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(document);
        if (document.PageCount <= 0)
        {
            return;
        }

        using var printDoc = new PrintDocument
        {
            DocumentName = string.IsNullOrWhiteSpace(documentPath)
                ? Strings.Get("AppTitle")
                : Path.GetFileName(documentPath),
        };
        printDoc.PrinterSettings.MinimumPage = 1;
        printDoc.PrinterSettings.MaximumPage = document.PageCount;
        printDoc.PrinterSettings.FromPage = 1;
        printDoc.PrinterSettings.ToPage = document.PageCount;

        // Suggest the orientation from the first page, but the dialog decides:
        // nothing overrides the user's choice once it is made.
        var firstSize = document.GetPageSize(0);
        printDoc.DefaultPageSettings.Landscape = firstSize.Width > firstSize.Height;

        using var dialog = new PrintDialog
        {
            Document = printDoc,
            UseEXDialog = true,
            AllowSomePages = true,
        };

        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return;
        }

        var fromPage = 1;
        var toPage = document.PageCount;
        if (printDoc.PrinterSettings.PrintRange == PrintRange.SomePages)
        {
            fromPage = Math.Clamp(printDoc.PrinterSettings.FromPage, 1, document.PageCount);
            toPage = Math.Clamp(printDoc.PrinterSettings.ToPage, fromPage, document.PageCount);
        }

        var rendered = Prerender(owner, engine, document, fromPage - 1, toPage - 1, userRotation);
        if (rendered is null)
        {
            return;
        }

        var pageIndex = 0;
        printDoc.PrintPage += (_, e) =>
        {
            if (e.Graphics is null || pageIndex >= rendered.Count)
            {
                e.HasMorePages = false;
                return;
            }

            using var bitmap = rendered[pageIndex];
            var target = e.MarginBounds.Width > 0 && e.MarginBounds.Height > 0
                ? e.MarginBounds
                : e.PageBounds;
            var fitRatio = Math.Min(
                target.Width / Math.Max(1f, bitmap.Width),
                target.Height / Math.Max(1f, bitmap.Height));
            var drawWidth = Math.Max(1f, bitmap.Width * fitRatio);
            var drawHeight = Math.Max(1f, bitmap.Height * fitRatio);
            var drawX = target.X + (target.Width - drawWidth) / 2f;
            var drawY = target.Y + (target.Height - drawHeight) / 2f;

            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            e.Graphics.DrawImage(bitmap, drawX, drawY, drawWidth, drawHeight);

            pageIndex++;
            e.HasMorePages = pageIndex < rendered.Count;
        };

        try
        {
            printDoc.Print();
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLog.Error("Printing failed", ex);
            MessageBox.Show(owner, Strings.Get("PrintError"), Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>
    /// Renders every requested page once, honoring the viewer rotation. Returns
    /// the bitmaps in print order, or null when any render failed, in which case
    /// the user has already seen the error and nothing is printed.
    /// </summary>
    private static List<Bitmap>? Prerender(
        IWin32Window owner,
        PdfEngine engine,
        PdfDocument document,
        int firstIndex,
        int lastIndex,
        int userRotation)
    {
        var rendered = new List<Bitmap>(lastIndex - firstIndex + 1);
        for (var pageIndex = firstIndex; pageIndex <= lastIndex; pageIndex++)
        {
            var size = document.GetPageSize(pageIndex);
            // Quarter turns swap the page axes for the raster size.
            var swap = userRotation is 90 or 270;
            var baseWidth = swap ? size.Height : size.Width;
            var baseHeight = swap ? size.Width : size.Height;
            var rasterWidth = Math.Clamp((int)Math.Round(baseWidth * PrintPixelsPerPoint), 1, MaxPrintPixelDimension);
            var rasterHeight = Math.Clamp((int)Math.Round(baseHeight * PrintPixelsPerPoint), 1, MaxPrintPixelDimension);

            Bitmap? bitmap = null;
            Exception? failure = null;
            using var done = new ManualResetEventSlim(false);
            var queued = engine.Render(
                document,
                pageIndex,
                rasterWidth,
                rasterHeight,
                rotation: userRotation,
                onSuccess: result =>
                {
                    try
                    {
                        bitmap = new Bitmap(result.Page.Bitmap);
                    }
                    finally
                    {
                        if (result.CallerOwns)
                        {
                            result.Page.Dispose();
                        }
                        done.Set();
                    }
                },
                onError: ex =>
                {
                    failure = ex;
                    done.Set();
                });

            if (queued)
            {
                done.Wait(TimeSpan.FromSeconds(RenderTimeoutSeconds));
            }

            if (bitmap is not null)
            {
                rendered.Add(bitmap);
                continue;
            }

            foreach (var pending in rendered)
            {
                pending.Dispose();
            }

            AppLog.Error($"Print render failed for page {pageIndex}", failure ?? new InvalidOperationException("render was not queued"));
            MessageBox.Show(owner, Strings.Get("PrintError"), Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        return rendered;
    }
}
