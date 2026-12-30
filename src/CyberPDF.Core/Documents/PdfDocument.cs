using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using CyberPDF.Core.Interop;

namespace CyberPDF.Core.Documents;

/// <summary>
/// An open PDF document. Owns the native document handle plus the file stream
/// used for streaming reads.
/// </summary>
/// <remarks>
/// Not thread-safe by itself: every method must be called from the render
/// thread. <see cref="Rendering.RenderQueue"/> is the designated owner.
/// </remarks>
public sealed class PdfDocument : IDisposable
{
    private static long _nextId;

    private readonly SafePdfDocument _document;
    private readonly FileStream? _stream;
    private readonly PageSize[] _sizes;
    private readonly int[] _rotations;
    private int _disposed;

    private PdfDocument(SafePdfDocument document, FileStream? stream, PageSize[] sizes, int[] rotations, string? path, uint permissions)
    {
        Id = Interlocked.Increment(ref _nextId);
        _document = document;
        _stream = stream;
        _sizes = sizes;
        _rotations = rotations;
        FilePath = path;
        Permissions = permissions;
    }

    /// <summary>Process-unique document identifier used to scope cached renders.</summary>
    public long Id { get; }

    /// <summary>Full path of the open file, or null when loaded from memory.</summary>
    public string? FilePath { get; }

    public int PageCount => _sizes.Length;

    /// <summary>Raw FPDF_GetDocPermissions bitmask.</summary>
    public uint Permissions { get; }

    /// <summary>
    /// The page's own /Rotate in degrees (0, 90, 180 or 270). The sizes from
    /// <see cref="GetPageSize"/> already include it, but PDFium reports text
    /// boxes and annotation rects in the unrotated user space, so anything
    /// mapping between the two needs this value.
    /// </summary>
    public int GetPageRotationDegrees(int pageIndex)
    {
        if ((uint)pageIndex >= (uint)_rotations.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }
        return _rotations[pageIndex];
    }

    private static int ReadPageRotationDegrees(nint docHandle, int pageIndex)
    {
        var page = PdfiumNative.FPDF_LoadPage(docHandle, pageIndex);
        if (page == IntPtr.Zero)
        {
            return 0;
        }
        try
        {
            var quarterTurns = PdfiumNative.FPDFPage_GetRotation(page);
            return quarterTurns is >= 0 and <= 3 ? quarterTurns * 90 : 0;
        }
        finally
        {
            PdfiumNative.FPDF_ClosePage(page);
        }
    }

    public PageSize GetPageSize(int pageIndex)
    {
        if ((uint)pageIndex >= (uint)_sizes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex));
        }
        return _sizes[pageIndex];
    }

    internal nint Handle => _document.DangerousGetHandle();

    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// Opens a document by streaming it, so a large file is not held in memory.
    /// Geometry for every page is resolved up front: this is what lets the UI
    /// lay out the scroll space without rendering anything.
    /// </summary>
    public static PdfOpenResult Open(string path, string? password = null)
    {
        PdfiumLibrary.EnsureInitialized();

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return PdfOpenResult.Fail(PdfOpenError.NotFound);
        }

        FileStream stream;
        try
        {
            // Full share so another reader (or a sync client) is not blocked.
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }
        catch (FileNotFoundException)
        {
            return PdfOpenResult.Fail(PdfOpenError.NotFound);
        }
        catch (DirectoryNotFoundException)
        {
            return PdfOpenResult.Fail(PdfOpenError.NotFound);
        }
        catch (UnauthorizedAccessException)
        {
            return PdfOpenResult.Fail(PdfOpenError.AccessDenied);
        }
        catch (IOException)
        {
            return PdfOpenResult.Fail(PdfOpenError.AccessDenied);
        }

        try
        {
            var result = LoadFromStream(stream, password, path);
            if (!result.Success)
            {
                stream.Dispose();
            }
            return result;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static PdfOpenResult LoadFromStream(FileStream stream, string? password, string? path)
    {
        var length = stream.Length;
        if (length == 0)
        {
            return PdfOpenResult.Fail(PdfOpenError.InvalidFormat);
        }
        if (length > uint.MaxValue)
        {
            // FPDF_FILEACCESS carries a 32-bit length.
            return PdfOpenResult.Fail(PdfOpenError.Unsupported);
        }

        var access = new FileAccessContext(stream);
        var callback = new FpdfGetBlockCallback(access.ReadBlock);
        var accessStruct = new FpdfFileAccess
        {
            FileLength = (uint)length,
            GetBlock = Marshal.GetFunctionPointerForDelegate(callback),
            Param = IntPtr.Zero,
        };

        var accessPtr = Marshal.AllocHGlobal(Marshal.SizeOf<FpdfFileAccess>());
        SafePdfDocument? safe = null;
        try
        {
            Marshal.StructureToPtr(accessStruct, accessPtr, false);
            var handle = PdfiumNative.FPDF_LoadCustomDocument(accessPtr, password);
            if (handle == IntPtr.Zero)
            {
                var code = PdfiumNative.FPDF_GetLastError();
                Marshal.FreeHGlobal(accessPtr);
                return PdfOpenResult.Fail(MapError(code, password), code);
            }

            safe = new SafePdfDocument(handle);
            var pageCount = PdfiumNative.FPDF_GetPageCount(safe.DangerousGetHandle());
            if (pageCount <= 0)
            {
                safe.Dispose();
                Marshal.FreeHGlobal(accessPtr);
                return PdfOpenResult.Fail(PdfOpenError.InvalidFormat, PdfiumNative.ErrorPage);
            }

            var sizes = new PageSize[pageCount];
            var rotations = new int[pageCount];
            var docHandle = safe.DangerousGetHandle();
            for (var i = 0; i < pageCount; i++)
            {
                if (PdfiumNative.FPDF_GetPageSizeByIndexF(docHandle, i, out var size) == 0
                    || !float.IsFinite(size.Width) || !float.IsFinite(size.Height)
                    || size.Width <= 0 || size.Height <= 0)
                {
                    // One broken page must not sink the whole document: keep a
                    // sane placeholder so navigation still works.
                    sizes[i] = new PageSize(595f, 842f);
                    rotations[i] = 0;
                    continue;
                }
                sizes[i] = new PageSize(size.Width, size.Height);
                rotations[i] = ReadPageRotationDegrees(docHandle, i);
            }

            var permissions = PdfiumNative.FPDF_GetDocPermissions(docHandle);
            var document = new PdfDocument(safe, stream, sizes, rotations, path, permissions);

            // The callback delegate and the access struct memory must outlive the
            // document: the constructor takes ownership of both, so the catch
            // below must not touch them again.
            safe = null;
            document.AttachNativeAccess(callback, accessPtr);
            accessPtr = IntPtr.Zero;
            return PdfOpenResult.Ok(document);
        }
        catch
        {
            // A failure between creating the native document and attaching the
            // access struct would otherwise leave the document alive, pointing
            // at freed memory, with its finalizer closing it later on a thread
            // PDFium never agreed to. Close it here, on the thread that owns
            // PDFium in both call paths, before releasing the struct.
            safe?.Dispose();
            if (accessPtr != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(accessPtr);
            }
            throw;
        }
    }

    private FpdfGetBlockCallback? _accessCallback;
    private IntPtr _accessPtr;

    private void AttachNativeAccess(FpdfGetBlockCallback callback, IntPtr accessPtr)
    {
        _accessCallback = callback;
        _accessPtr = accessPtr;
    }

    private static PdfOpenError MapError(int code, string? passwordSupplied) => code switch
    {
        PdfiumNative.ErrorPassword => string.IsNullOrEmpty(passwordSupplied)
            ? PdfOpenError.PasswordRequired
            : PdfOpenError.WrongPassword,
        PdfiumNative.ErrorSecurity => PdfOpenError.Security,
        PdfiumNative.ErrorFormat => PdfOpenError.InvalidFormat,
        PdfiumNative.ErrorFile => PdfOpenError.NotFound,
        PdfiumNative.ErrorPage => PdfOpenError.InvalidFormat,
        _ => PdfOpenError.Unknown,
    };

    public void Dispose()
    {
        // Disposal is reachable from the PDFium thread (CloseWorkItem) and from
        // a fallback path on the caller's thread. Only the winner releases the
        // native access struct; a second Dispose or a concurrent one is a no-op.
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Order matters: the document holds pointers into the access struct and
        // calls the callback while closing, so free them only after it is gone.
        _document.Dispose();

        var accessPtr = Interlocked.Exchange(ref _accessPtr, IntPtr.Zero);
        if (accessPtr != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(accessPtr);
        }
        _accessCallback = null;

        _stream?.Dispose();
    }

    /// <summary>
    /// Read callback handed to PDFium. Kept as a small class so the stream and
    /// its own lock travel together with the delegate.
    /// </summary>
    private sealed class FileAccessContext
    {
        private readonly FileStream _stream;
        private readonly object _lock = new();

        public FileAccessContext(FileStream stream) => _stream = stream;

        public int ReadBlock(IntPtr param, uint position, IntPtr buffer, uint size)
        {
            lock (_lock)
            {
                try
                {
                    if (_stream.Position != position)
                    {
                        _stream.Seek(position, SeekOrigin.Begin);
                    }

                    // PDFium hands a raw buffer; read through a pooled array to
                    // avoid allocating per block.
                    var rented = System.Buffers.ArrayPool<byte>.Shared.Rent((int)size);
                    try
                    {
                        // A short read must not succeed: PDFium would consume the
                        // uninitialized tail when the file shrinks concurrently.
                        var total = 0;
                        while (total < (int)size)
                        {
                            var read = _stream.Read(rented, total, (int)size - total);
                            if (read <= 0)
                            {
                                break;
                            }
                            total += read;
                        }

                        if (total > 0)
                        {
                            Marshal.Copy(rented, 0, buffer, total);
                        }
                        return total == (int)size ? 1 : 0;
                    }
                    finally
                    {
                        System.Buffers.ArrayPool<byte>.Shared.Return(rented);
                    }
                }
                catch (IOException)
                {
                    return 0;
                }
                catch (ObjectDisposedException)
                {
                    return 0;
                }
            }
        }
    }
}
