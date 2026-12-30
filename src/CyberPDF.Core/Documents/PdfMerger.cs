using System.Buffers;
using System.Runtime.InteropServices;
using CyberPDF.Core.Interop;

namespace CyberPDF.Core.Documents;

/// <summary>One input PDF file, optional password, and optional 1-based page range for a merge operation.</summary>
public sealed record PdfMergeSource(string FilePath, string? Password = null, string? PageRange = null);

/// <summary>Result of merging one or more PDF files into a single output file.</summary>
public sealed record PdfMergeResult(
    bool Success,
    string? OutputPath,
    int TotalPages,
    string? FailedFilePath,
    PdfOpenError OpenError,
    string? ErrorMessage)
{
    internal static PdfMergeResult Ok(string outputPath, int totalPages)
        => new(true, outputPath, totalPages, null, PdfOpenError.None, null);

    public static PdfMergeResult Fail(string? failedFilePath, PdfOpenError error, string? message = null)
        => new(false, null, 0, failedFilePath, error, message);
}

/// <summary>Result of reordering pages in an open PDF into a new temporary file.</summary>
public sealed record PdfReorderResult(
    bool Success,
    string? OutputPath,
    PdfDocument? Document,
    string? ErrorMessage)
{
    internal static PdfReorderResult Ok(string outputPath, PdfDocument document)
        => new(true, outputPath, document, null);

    public static PdfReorderResult Fail(string? message = null)
        => new(false, null, null, message);
}

/// <summary>
/// Merges PDFs and reorders pages natively through PDFium. Must run exclusively
/// on the dedicated <see cref="Rendering.PdfEngine"/> thread because PDFium is
/// not thread-safe.
/// </summary>
/// <remarks>
/// <c>FPDF_ImportPages</c> preserves vector content, fonts, images, page sizes
/// and page rotations, but does not merge document outline trees (bookmarks)
/// or external annotation stores such as <c>annotations.json</c>.
/// </remarks>
internal static class PdfMerger
{
    internal static PdfMergeResult Merge(IReadOnlyList<PdfMergeSource> sources, string outputPath)
    {
        if (sources is null || sources.Count == 0)
        {
            return PdfMergeResult.Fail(null, PdfOpenError.InvalidFormat, "No source PDF files provided.");
        }
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return PdfMergeResult.Fail(null, PdfOpenError.Unknown, "Output path is empty.");
        }

        string fullOutputPath;
        string? destDir;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            destDir = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return PdfMergeResult.Fail(outputPath, PdfOpenError.AccessDenied, ex.Message);
        }

        if (sources.Any(source => source is not null && IsSamePath(source.FilePath, fullOutputPath)))
        {
            return PdfMergeResult.Fail(
                fullOutputPath,
                PdfOpenError.InvalidFormat,
                "Output path must differ from every source PDF.");
        }

        try
        {
            PdfiumLibrary.EnsureInitialized();
            var destRaw = PdfiumNative.FPDF_CreateNewDocument();
            using var destDoc = new SafePdfDocument(destRaw);
            if (destDoc.IsInvalid)
            {
                return PdfMergeResult.Fail(null, PdfOpenError.Unknown, "Could not create destination PDF document.");
            }

            foreach (var source in sources)
            {
                if (string.IsNullOrWhiteSpace(source.FilePath))
                {
                    return PdfMergeResult.Fail(source.FilePath, PdfOpenError.NotFound);
                }

                var openResult = PdfDocument.Open(source.FilePath, source.Password);
                if (!openResult.Success || openResult.Document is null)
                {
                    return PdfMergeResult.Fail(source.FilePath, openResult.Error);
                }

                using (openResult.Document)
                {
                    var parsedRange = PdfPageRangeParser.Parse(source.PageRange, openResult.Document.PageCount);
                    if (!parsedRange.IsValid)
                    {
                        return PdfMergeResult.Fail(
                            source.FilePath,
                            PdfOpenError.InvalidFormat,
                            $"Invalid page range '{source.PageRange}' for '{Path.GetFileName(source.FilePath)}'.");
                    }

                    var insertAt = PdfiumNative.FPDF_GetPageCount(destRaw);
                    if (insertAt == 0)
                    {
                        _ = PdfiumNative.FPDF_CopyViewerPreferences(destRaw, openResult.Document.Handle);
                    }

                    var imported = PdfiumNative.FPDF_ImportPages(destRaw, openResult.Document.Handle, parsedRange.NormalizedRange, insertAt);
                    var expectedPages = parsedRange.SelectedPageCount ?? openResult.Document.PageCount;
                    var importedPages = PdfiumNative.FPDF_GetPageCount(destRaw) - insertAt;
                    if (imported == 0 || importedPages != expectedPages)
                    {
                        return PdfMergeResult.Fail(
                            source.FilePath,
                            PdfOpenError.Unsupported,
                            $"PDFium imported {importedPages} of {expectedPages} requested page(s) from '{Path.GetFileName(source.FilePath)}'.");
                    }
                }
            }

            var totalPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (totalPages <= 0)
            {
                return PdfMergeResult.Fail(null, PdfOpenError.InvalidFormat, "Merged document contains no pages.");
            }

            var (saved, saveError) = SaveDocumentToFile(destRaw, fullOutputPath);
            if (!saved)
            {
                return PdfMergeResult.Fail(
                    fullOutputPath,
                    PdfOpenError.AccessDenied,
                    saveError ?? "PDFium failed to write merged document.");
            }

            return PdfMergeResult.Ok(fullOutputPath, totalPages);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PdfMergeResult.Fail(fullOutputPath, PdfOpenError.AccessDenied, ex.Message);
        }
        catch (Exception ex)
        {
            return PdfMergeResult.Fail(fullOutputPath, PdfOpenError.Unknown, ex.Message);
        }
    }

    internal static PdfReorderResult ReorderPages(PdfDocument sourceDocument, int fromIndex, int toIndex, string outputPath)
    {
        if (sourceDocument is null || sourceDocument.IsDisposed)
        {
            return PdfReorderResult.Fail("Source document is no longer available.");
        }
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return PdfReorderResult.Fail("Output path is empty.");
        }

        string fullOutputPath;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            var destDir = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return PdfReorderResult.Fail(ex.Message);
        }

        if (IsSamePath(sourceDocument.FilePath, fullOutputPath))
        {
            return PdfReorderResult.Fail("Output path must differ from the source document.");
        }

        var outputExistedBefore = File.Exists(fullOutputPath);
        var createdOutput = false;
        try
        {
            var order = PdfPageOrder.BuildReorderedIndices(sourceDocument.PageCount, fromIndex, toIndex);
            var range = PdfPageOrder.ToPdfiumPageRange(order);
            if (range.Length == 0)
            {
                return PdfReorderResult.Fail("Document contains no pages.");
            }

            PdfiumLibrary.EnsureInitialized();
            var destRaw = PdfiumNative.FPDF_CreateNewDocument();
            using var destDoc = new SafePdfDocument(destRaw);
            if (destDoc.IsInvalid)
            {
                return PdfReorderResult.Fail("Could not create destination PDF document.");
            }

            _ = PdfiumNative.FPDF_CopyViewerPreferences(destRaw, sourceDocument.Handle);
            var imported = PdfiumNative.FPDF_ImportPages(destRaw, sourceDocument.Handle, range, 0);
            var importedPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (imported == 0 || importedPages != order.Length)
            {
                return PdfReorderResult.Fail(
                    $"PDFium imported {importedPages} of {order.Length} reordered page(s).");
            }

            var (saved, saveError) = SaveDocumentToFile(destRaw, fullOutputPath);
            if (!saved)
            {
                return PdfReorderResult.Fail(saveError ?? "PDFium failed to write reordered document.");
            }
            createdOutput = !outputExistedBefore;

            var openResult = PdfDocument.Open(fullOutputPath);
            if (!openResult.Success || openResult.Document is null)
            {
                TryDeleteCreatedOutput(fullOutputPath, createdOutput);
                return PdfReorderResult.Fail("Failed to reopen reordered document.");
            }

            return PdfReorderResult.Ok(fullOutputPath, openResult.Document);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or IOException or UnauthorizedAccessException)
        {
            TryDeleteCreatedOutput(fullOutputPath, createdOutput);
            return PdfReorderResult.Fail(ex.Message);
        }
        catch (Exception ex)
        {
            TryDeleteCreatedOutput(fullOutputPath, createdOutput);
            return PdfReorderResult.Fail(ex.Message);
        }
    }

    internal static PdfReorderResult RotatePage(PdfDocument sourceDocument, int pageIndex, int deltaQuarterTurns, string outputPath)
    {
        if (sourceDocument is null || sourceDocument.IsDisposed)
        {
            return PdfReorderResult.Fail("Source document is no longer available.");
        }
        if ((uint)pageIndex >= (uint)sourceDocument.PageCount)
        {
            return PdfReorderResult.Fail("Page index is out of range.");
        }
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return PdfReorderResult.Fail("Output path is empty.");
        }

        string fullOutputPath;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            var destDir = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return PdfReorderResult.Fail(ex.Message);
        }

        if (IsSamePath(sourceDocument.FilePath, fullOutputPath))
        {
            return PdfReorderResult.Fail("Output path must differ from the source document.");
        }

        var outputExistedBefore = File.Exists(fullOutputPath);
        var createdOutput = false;
        try
        {
            PdfiumLibrary.EnsureInitialized();
            var destRaw = PdfiumNative.FPDF_CreateNewDocument();
            using var destDoc = new SafePdfDocument(destRaw);
            if (destDoc.IsInvalid)
            {
                return PdfReorderResult.Fail("Could not create destination PDF document.");
            }

            _ = PdfiumNative.FPDF_CopyViewerPreferences(destRaw, sourceDocument.Handle);
            var imported = PdfiumNative.FPDF_ImportPages(destRaw, sourceDocument.Handle, null, 0);
            var importedPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (imported == 0 || importedPages != sourceDocument.PageCount)
            {
                return PdfReorderResult.Fail(
                    $"PDFium imported {importedPages} of {sourceDocument.PageCount} page(s).");
            }

            var page = PdfiumNative.FPDF_LoadPage(destRaw, pageIndex);
            if (page == 0)
            {
                return PdfReorderResult.Fail("PDFium failed to load target page.");
            }
            try
            {
                var currentRotation = PdfiumNative.FPDFPage_GetRotation(page);
                var nextRotation = ((currentRotation + deltaQuarterTurns) % 4 + 4) % 4;
                PdfiumNative.FPDFPage_SetRotation(page, nextRotation);
            }
            finally
            {
                PdfiumNative.FPDF_ClosePage(page);
            }

            var (saved, saveError) = SaveDocumentToFile(destRaw, fullOutputPath);
            if (!saved)
            {
                return PdfReorderResult.Fail(saveError ?? "PDFium failed to write rotated document.");
            }
            createdOutput = !outputExistedBefore;

            var openResult = PdfDocument.Open(fullOutputPath);
            if (!openResult.Success || openResult.Document is null)
            {
                TryDeleteCreatedOutput(fullOutputPath, createdOutput);
                return PdfReorderResult.Fail("Failed to reopen rotated document.");
            }

            return PdfReorderResult.Ok(fullOutputPath, openResult.Document);
        }
        catch (Exception ex)
        {
            TryDeleteCreatedOutput(fullOutputPath, createdOutput);
            return PdfReorderResult.Fail(ex.Message);
        }
    }

    internal static PdfReorderResult DeletePage(PdfDocument sourceDocument, int pageIndex, string outputPath)
    {
        if (sourceDocument is null || sourceDocument.IsDisposed)
        {
            return PdfReorderResult.Fail("Source document is no longer available.");
        }
        if (sourceDocument.PageCount <= 1)
        {
            return PdfReorderResult.Fail("A document must keep at least one page.");
        }
        if ((uint)pageIndex >= (uint)sourceDocument.PageCount)
        {
            return PdfReorderResult.Fail("Page index is out of range.");
        }
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return PdfReorderResult.Fail("Output path is empty.");
        }

        string fullOutputPath;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            var destDir = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return PdfReorderResult.Fail(ex.Message);
        }

        if (IsSamePath(sourceDocument.FilePath, fullOutputPath))
        {
            return PdfReorderResult.Fail("Output path must differ from the source document.");
        }

        var outputExistedBefore = File.Exists(fullOutputPath);
        var createdOutput = false;
        try
        {
            var keepOrder = PdfPageOrder.BuildWithoutPage(sourceDocument.PageCount, pageIndex);
            var range = PdfPageOrder.ToPdfiumPageRange(keepOrder);
            if (range.Length == 0)
            {
                return PdfReorderResult.Fail("Document must keep at least one page.");
            }

            PdfiumLibrary.EnsureInitialized();
            var destRaw = PdfiumNative.FPDF_CreateNewDocument();
            using var destDoc = new SafePdfDocument(destRaw);
            if (destDoc.IsInvalid)
            {
                return PdfReorderResult.Fail("Could not create destination PDF document.");
            }

            _ = PdfiumNative.FPDF_CopyViewerPreferences(destRaw, sourceDocument.Handle);
            var imported = PdfiumNative.FPDF_ImportPages(destRaw, sourceDocument.Handle, range, 0);
            var importedPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (imported == 0 || importedPages != keepOrder.Length)
            {
                return PdfReorderResult.Fail(
                    $"PDFium imported {importedPages} of {keepOrder.Length} remaining page(s).");
            }

            var (saved, saveError) = SaveDocumentToFile(destRaw, fullOutputPath);
            if (!saved)
            {
                return PdfReorderResult.Fail(saveError ?? "PDFium failed to write document.");
            }
            createdOutput = !outputExistedBefore;

            var openResult = PdfDocument.Open(fullOutputPath);
            if (!openResult.Success || openResult.Document is null)
            {
                TryDeleteCreatedOutput(fullOutputPath, createdOutput);
                return PdfReorderResult.Fail("Failed to reopen modified document.");
            }

            return PdfReorderResult.Ok(fullOutputPath, openResult.Document);
        }
        catch (Exception ex)
        {
            TryDeleteCreatedOutput(fullOutputPath, createdOutput);
            return PdfReorderResult.Fail(ex.Message);
        }
    }

    internal static PdfMergeResult ExtractPages(PdfDocument sourceDocument, string? pageRange, string outputPath)
    {
        if (sourceDocument is null || sourceDocument.IsDisposed)
        {
            return PdfMergeResult.Fail(null, PdfOpenError.Unknown, "Source document is no longer available.");
        }
        if (string.IsNullOrWhiteSpace(pageRange))
        {
            return PdfMergeResult.Fail(null, PdfOpenError.InvalidFormat, "No page range specified.");
        }
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            return PdfMergeResult.Fail(null, PdfOpenError.Unknown, "Output path is empty.");
        }

        var parsedRange = PdfPageRangeParser.Parse(pageRange, sourceDocument.PageCount);
        if (!parsedRange.IsValid || string.IsNullOrWhiteSpace(parsedRange.NormalizedRange))
        {
            return PdfMergeResult.Fail(
                null,
                PdfOpenError.InvalidFormat,
                $"Invalid page range '{pageRange}'.");
        }

        string fullOutputPath;
        try
        {
            fullOutputPath = Path.GetFullPath(outputPath);
            var destDir = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(destDir))
            {
                Directory.CreateDirectory(destDir);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return PdfMergeResult.Fail(outputPath, PdfOpenError.AccessDenied, ex.Message);
        }

        if (IsSamePath(sourceDocument.FilePath, fullOutputPath))
        {
            return PdfMergeResult.Fail(
                fullOutputPath,
                PdfOpenError.InvalidFormat,
                "Output path must differ from the source document.");
        }

        try
        {
            PdfiumLibrary.EnsureInitialized();
            var destRaw = PdfiumNative.FPDF_CreateNewDocument();
            using var destDoc = new SafePdfDocument(destRaw);
            if (destDoc.IsInvalid)
            {
                return PdfMergeResult.Fail(null, PdfOpenError.Unknown, "Could not create destination PDF document.");
            }

            _ = PdfiumNative.FPDF_CopyViewerPreferences(destRaw, sourceDocument.Handle);
            var imported = PdfiumNative.FPDF_ImportPages(destRaw, sourceDocument.Handle, parsedRange.NormalizedRange, 0);
            var expectedPages = parsedRange.SelectedPageCount ?? sourceDocument.PageCount;
            var totalPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (imported == 0 || totalPages != expectedPages)
            {
                return PdfMergeResult.Fail(
                    fullOutputPath,
                    PdfOpenError.Unsupported,
                    $"PDFium imported {totalPages} of {expectedPages} requested page(s).");
            }

            var (saved, saveError) = SaveDocumentToFile(destRaw, fullOutputPath);
            if (!saved)
            {
                return PdfMergeResult.Fail(
                    fullOutputPath,
                    PdfOpenError.AccessDenied,
                    saveError ?? "PDFium failed to write extracted document.");
            }

            return PdfMergeResult.Ok(fullOutputPath, totalPages);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return PdfMergeResult.Fail(fullOutputPath, PdfOpenError.AccessDenied, ex.Message);
        }
        catch (Exception ex)
        {
            return PdfMergeResult.Fail(fullOutputPath, PdfOpenError.Unknown, ex.Message);
        }
    }

    private static (bool Success, string? ErrorMessage) SaveDocumentToFile(nint docHandle, string fullOutputPath)
    {
        var destDir = Path.GetDirectoryName(fullOutputPath);
        var tempPath = Path.Combine(
            string.IsNullOrEmpty(destDir) ? Path.GetTempPath() : destDir,
            $".cyberpdf-merge-{Guid.NewGuid():N}.tmp");

        try
        {
            Exception? writeError = null;
            using (var outputStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                PdfiumNative.FpdfWriteBlockCallback callback = (_, dataPtr, size) =>
                {
                    if (size == 0)
                    {
                        return 1;
                    }
                    try
                    {
                        var length = checked((int)size);
                        var rented = ArrayPool<byte>.Shared.Rent(length);
                        try
                        {
                            Marshal.Copy(dataPtr, rented, 0, length);
                            outputStream.Write(rented, 0, length);
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(rented);
                        }
                        return 1;
                    }
                    catch (Exception ex)
                    {
                        // Anything escaping a native callback would unwind
                        // through PDFium without a managed handler and crash
                        // the process. A failed save is a result, not a crash.
                        writeError = ex;
                        return 0;
                    }
                };

                var fileWrite = new PdfiumNative.FpdfFileWrite
                {
                    Version = 1,
                    WriteBlock = Marshal.GetFunctionPointerForDelegate(callback),
                };

                var saved = PdfiumNative.FPDF_SaveAsCopy(docHandle, ref fileWrite, PdfiumNative.SaveNoIncremental);
                GC.KeepAlive(callback);

                if (saved == 0 || writeError is not null)
                {
                    return (false, writeError?.Message);
                }
            }

            File.Move(tempPath, fullOutputPath, overwrite: true);
            return (true, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, ex.Message);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup of temp file.
            }
        }
    }

    private static bool IsSamePath(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }
        try
        {
            return string.Equals(
                Path.GetFullPath(left),
                Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    private static void TryDeleteCreatedOutput(string fullOutputPath, bool createdOutput)
    {
        if (!createdOutput)
        {
            return;
        }
        try
        {
            if (File.Exists(fullOutputPath))
            {
                File.Delete(fullOutputPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The caller already receives the original failure.
        }
    }
}
