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

/// <summary>
/// Merges PDFs natively through PDFium. Must run exclusively on the dedicated
/// <see cref="Rendering.PdfEngine"/> thread because PDFium is not thread-safe.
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

        var tempPath = Path.Combine(
            string.IsNullOrEmpty(destDir) ? Path.GetTempPath() : destDir,
            $".cyberpdf-merge-{Guid.NewGuid():N}.tmp");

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
                    if (imported == 0)
                    {
                        return PdfMergeResult.Fail(
                            source.FilePath,
                            PdfOpenError.Unsupported,
                            $"PDFium failed to import pages from '{Path.GetFileName(source.FilePath)}'.");
                    }
                }
            }

            var totalPages = PdfiumNative.FPDF_GetPageCount(destRaw);
            if (totalPages <= 0)
            {
                return PdfMergeResult.Fail(null, PdfOpenError.InvalidFormat, "Merged document contains no pages.");
            }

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
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OverflowException)
                    {
                        writeError = ex;
                        return 0;
                    }
                };

                var fileWrite = new PdfiumNative.FpdfFileWrite
                {
                    Version = 1,
                    WriteBlock = Marshal.GetFunctionPointerForDelegate(callback),
                };

                var saved = PdfiumNative.FPDF_SaveAsCopy(destRaw, ref fileWrite, PdfiumNative.SaveNoIncremental);
                GC.KeepAlive(callback);

                if (saved == 0 || writeError is not null)
                {
                    return PdfMergeResult.Fail(
                        fullOutputPath,
                        PdfOpenError.AccessDenied,
                        writeError?.Message ?? "PDFium failed to write merged document.");
                }
            }

            File.Move(tempPath, fullOutputPath, overwrite: true);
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
}
