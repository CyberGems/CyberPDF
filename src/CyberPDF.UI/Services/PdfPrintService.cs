using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using CyberPDF.Common.I18n;
using CyberPDF.Core.Diagnostics;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;

namespace CyberPDF.UI.Services;

/// <summary>
/// Prints an open PDF document. Every requested page is rendered on the PDFium
/// worker thread before the print job starts, so a failed render aborts with an
/// error instead of emitting blank pages, and the PrintPage callback only
/// paints prerendered bitmaps without touching the engine again. The
/// prerender waits happen off the UI thread so the window keeps repainting
/// while the pages rasterize; the bitmaps live until the job is over and are
/// released once, in a finally, so spooler redraws and aborted jobs are safe.
/// </summary>
public static class PdfPrintService
{
    private const int MaxPrintPixelDimension = 4096;

    /// <summary>Print raster density in pixels per PDF point (200 DPI is 2 px/pt).</summary>
    private const float PrintPixelsPerPoint = 2f;

    private const int RenderTimeoutSeconds = 15;

    public static async Task PrintAsync(
        IWin32Window owner,
        PdfEngine engine,
        PdfDocument document,
        string? documentPath,
        int userRotation)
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

        List<Bitmap>? rendered = null;
        Exception? renderFailure = null;
        try
        {
            // The engine waits happen on a pool thread: the UI thread stays
            // free to repaint and answer input while the pages rasterize.
            rendered = await Task.Run(() => Prerender(engine, document, fromPage - 1, toPage - 1, userRotation));
        }
        catch (Exception ex)
        {
            renderFailure = ex;
        }

        if (rendered is null)
        {
            if (renderFailure is not null)
            {
                AppLog.Error("Print prerender threw", renderFailure);
            }
            ThemedMessageBox.Show(owner, Strings.Get("PrintError"), Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var cursor = new PrintPageCursor();
        printDoc.PrintPage += (_, e) => HandlePrintPage(rendered, cursor, e);

        try
        {
            printDoc.Print();
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            AppLog.Error("Printing failed", ex);
            ThemedMessageBox.Show(owner, Strings.Get("PrintError"), Strings.Get("ErrorTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            ReleasePrintBitmaps(rendered);
        }
    }

    /// <summary>
    /// The print job's page cursor, extracted from the lambda so the page
    /// handler can be unit-tested without a printer or a spooler.
    /// </summary>
    internal sealed class PrintPageCursor
    {
        public int Index;
    }

    /// <summary>
    /// Paints one page of a prerendered job. Drawn, not disposed: the spooler
    /// may redraw a page and an aborted job stops early, so
    /// <see cref="ReleasePrintBitmaps"/> owns the release, once, after the job.
    /// </summary>
    internal static void HandlePrintPage(List<Bitmap> rendered, PrintPageCursor cursor, PrintPageEventArgs e)
    {
        if (e.Graphics is null || cursor.Index >= rendered.Count)
        {
            e.HasMorePages = false;
            return;
        }

        var bitmap = rendered[cursor.Index];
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

        cursor.Index++;
        e.HasMorePages = cursor.Index < rendered.Count;
    }

    /// <summary>Releases every prerendered bitmap exactly once, after the job is over.</summary>
    internal static void ReleasePrintBitmaps(List<Bitmap> rendered)
    {
        foreach (var bitmap in rendered)
        {
            bitmap.Dispose();
        }
    }

    /// <summary>
    /// Renders every requested page once, honoring the viewer rotation. Returns
    /// the bitmaps in print order, or null when any render failed; the caller
    /// owns the error dialog. Runs on a pool thread: every wait here targets
    /// the engine, not the UI.
    /// </summary>
    internal static List<Bitmap>? Prerender(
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
            return null;
        }

        return rendered;
    }
}
