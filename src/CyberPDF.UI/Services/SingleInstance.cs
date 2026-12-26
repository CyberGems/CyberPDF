using System.Runtime.InteropServices;

namespace CyberPDF.UI.Services;

/// <summary>
/// Keeps one CyberPDF process per session. The first launch owns a named mutex
/// for its whole lifetime; later launches hand their file to the running window
/// and exit without showing anything.
/// </summary>
/// <remarks>
/// This matters for a reader specifically: Windows starts a new process for every
/// double-clicked document, so without this, opening three PDFs would leave three
/// copies running with their own cache, recent files and settings writes.
///
/// Ownership is decided with <see cref="Mutex.WaitOne(int)"/> on a mutex created
/// without initial ownership. The <c>createdNew</c> out value is not enough: it
/// reports whether this process created the kernel object, not whether it holds
/// it, and stays true for a process that created the mutex and then died before
/// releasing it.
/// </remarks>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Mutex identity. Local to the session: one desktop user, one app.</summary>
    public const string MutexName = "CyberPDF_SingleInstance";

    internal const string MergePayloadPrefix = "merge:";

    private const string ActivationMessageName = "CyberPDF_OpenDocument";

    /// <summary>WM_COPYDATA: the documented way to pass data to another process.</summary>
    internal const int WmCopyData = 0x004A;

    private readonly Mutex _mutex;
    private readonly bool _owned;
    private IntPtr _hwnd;
    private Action<string>? _onOpenRequested;
    private Action? _onActivationRequested;
    private Action<IReadOnlyList<string>>? _onMergeRequested;

    public SingleInstance()
    {
        _mutex = new Mutex(initiallyOwned: false, MutexName);
        try
        {
            // WaitOne(0) succeeds for exactly one process: the one holding the
            // mutex at this instant. A crashed owner releases it automatically,
            // so a stale lock can never block the app from starting.
            _owned = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // The previous owner died without releasing. The mutex is ours now,
            // which is exactly what we want.
            _owned = true;
        }
    }

    /// <summary>True when this process is the one that should show a window.</summary>
    public bool IsFirstInstance => _owned;

    /// <summary>
    /// Starts listening for "open this file" messages from later launches.
    /// </summary>
    /// <remarks>
    /// The window is subclassed because WinForms only forwards messages it
    /// recognizes; a registered message would otherwise never reach any handler
    /// and a second launch would appear to do nothing.
    /// </remarks>
    public void Listen(
        Control window,
        Action<string> onOpenRequested,
        Action? onActivationRequested = null,
        Action<IReadOnlyList<string>>? onMergeRequested = null)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(onOpenRequested);

        _onOpenRequested = onOpenRequested;
        _onActivationRequested = onActivationRequested;
        _onMergeRequested = onMergeRequested;
        _hwnd = window.Handle;
    }

    internal static string EncodeMergePayload(IReadOnlyList<string> paths)
        => MergePayloadPrefix + string.Join('\n', paths.Where(p => !string.IsNullOrWhiteSpace(p)));

    internal static bool TryDecodeMergePayload(string? payload, out IReadOnlyList<string> paths)
    {
        paths = [];
        if (string.IsNullOrEmpty(payload) || !payload.StartsWith(MergePayloadPrefix, StringComparison.Ordinal))
        {
            return false;
        }
        var decoded = payload[MergePayloadPrefix.Length..]
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (decoded.Length == 0)
        {
            return false;
        }
        paths = decoded;
        return true;
    }

    public static void SendMergeToRunningInstance(IReadOnlyList<string> filePaths)
    {
        if (filePaths is null || filePaths.Count == 0)
        {
            SendToRunningInstance(null);
            return;
        }
        SendToRunningInstance(EncodeMergePayload(filePaths));
    }

    /// <summary>
    /// Processes a WM_COPYDATA sent by another instance. The window calls this
    /// from its own WndProc override, which is the one place a Form reliably sees
    /// messages before the class handler consumes them.
    /// </summary>
    /// <returns>True when the message was ours and has been handled.</returns>
    public bool TryHandleCopyData(ref Message message)
        => HandleMessage((uint)message.Msg, message.WParam, message.LParam);

    /// <summary>
    /// Hands a file to the running instance, or just activates it when no path
    /// was passed. A secondary process has no window of its own, so the message
    /// targets the owner window found by its WinForms class name.
    /// </summary>
    public static void SendToRunningInstance(string? filePath)
    {
        // The first instance owns the mutex before it has a listening window:
        // the listener is registered in Shown, so a double-clicked file launched
        // in that gap must poll until the payload is actually accepted instead
        // of dropping the handoff on the floor.
        var delivered = false;
        for (var attempt = 0; attempt < 25 && !delivered; attempt++)
        {
            var destination = FindOwnerWindow();
            if (destination != IntPtr.Zero)
            {
                delivered = TryDeliver(destination, filePath);
            }
            if (!delivered)
            {
                Thread.Sleep(100);
            }
        }
        if (!delivered)
        {
            Core.Diagnostics.AppLog.Error(
                "SingleInstance: no running instance accepted the handoff within the poll window.", null);
        }
        // A bare second launch has no file, but still has to bring the running
        // window back: an empty payload is a valid activation-only handoff.
        var hasFile = !string.IsNullOrWhiteSpace(filePath);
        Core.Diagnostics.AppLog.Info(hasFile
            ? $"SingleInstance: handing '{filePath}' to the running window."
            : "SingleInstance: activating the running window.");
    }

    /// <summary>
    /// Sends one WM_COPYDATA handoff. Returns true only when the target window
    /// confirmed it processed our payload.
    /// </summary>
    private static bool TryDeliver(IntPtr destination, string? filePath)
    {
        // A bare second launch has no file, but still has to bring the running
        // window back: an empty payload is a valid activation-only handoff.
        var hasFile = !string.IsNullOrWhiteSpace(filePath);
        var bytes = System.Text.Encoding.Unicode.GetBytes(hasFile ? filePath! : string.Empty);
        var buffer = Marshal.AllocHGlobal(bytes.Length + sizeof(int));
        try
        {
            Marshal.WriteInt32(buffer, bytes.Length);
            Marshal.Copy(bytes, 0, buffer + sizeof(int), bytes.Length);

            var header = new CopyDataStruct
            {
                DwData = CopyDataMagic,
                CbData = bytes.Length + sizeof(int),
                LpData = buffer,
            };
            var headerPtr = Marshal.AllocHGlobal(Marshal.SizeOf<CopyDataStruct>());
            try
            {
                Marshal.StructureToPtr(header, headerPtr, false);
                _ = SendMessageTimeout(
                    destination,
                    WmCopyData,
                    IntPtr.Zero,
                    headerPtr,
                    SmtoAbortIfHung,
                    3000,
                    out var result);
                return result != IntPtr.Zero;
            }
            finally
            {
                Marshal.FreeHGlobal(headerPtr);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>
    /// Finds the running instance's window so a secondary process can post to it
    /// directly. Broadcasting is unreliable here: a registered message is dropped
    /// for windows that have not subscribed to it.
    /// </summary>
    private static IntPtr FindOwnerWindow()
    {
        var found = IntPtr.Zero;
        var className = new char[256];
        EnumWindows((hwnd, _) =>
        {
            // Match the window class, not the title: another application (an
            // editor with this project's AGENTS.md open, for instance) can have
            // "CyberPDF" in its title, and posting the handoff to it would lose
            // the file silently.
            Array.Clear(className);
            var length = GetClassName(hwnd, className, className.Length);
            if (length == 0)
            {
                return true;
            }
            if (!new ReadOnlySpan<char>(className, 0, length).StartsWith(WindowClassNamePrefix, StringComparison.Ordinal))
            {
                return true;
            }

            // Skip processes that are gone but whose window outlives them. A
            // zero thread id means the window has no owning thread any more.
            var threadId = GetWindowThreadProcessId(hwnd, out var pid);
            if (threadId == 0 || pid == 0)
            {
                return true;
            }

            // The WinForms class prefix is shared by every WinForms app, so the
            // owning process decides. Only the main window listens; a zero main
            // window handle means a tray-hidden form, which still listens.
            try
            {
                using var process = System.Diagnostics.Process.GetProcessById((int)pid);
                if (!string.Equals(process.ProcessName, "CyberPDF", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                if (process.MainWindowHandle != IntPtr.Zero && process.MainWindowHandle != hwnd)
                {
                    return true;
                }
            }
            catch (Exception)
            {
                // Gone before it could be inspected: not our owner.
                return true;
            }

            found = hwnd;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetClassNameW")]
    private static extern int GetClassName(IntPtr hwnd, [Out] char[] className, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    /// <summary>
    /// Called from the window hook for every message. Returns true when the
    /// message was ours and must not reach the default handling.
    /// </summary>
    internal bool HandleMessage(uint message, IntPtr wParam, IntPtr lParam)
    {
        if (message != WmCopyData || lParam == IntPtr.Zero)
        {
            return false;
        }

        var header = Marshal.PtrToStructure<CopyDataStruct>(lParam);
        if (header.DwData != CopyDataMagic || header.LpData == IntPtr.Zero || header.CbData < sizeof(int))
        {
            return false;
        }

        var length = Marshal.ReadInt32(header.LpData);
        if (length < 0 || length > header.CbData - sizeof(int))
        {
            return false;
        }
        if (length == 0)
        {
            _onActivationRequested?.Invoke();
            return true;
        }

        var bytes = new byte[length];
        Marshal.Copy(header.LpData + sizeof(int), bytes, 0, length);
        var payload = System.Text.Encoding.Unicode.GetString(bytes);
        if (TryDecodeMergePayload(payload, out var mergePaths))
        {
            _onMergeRequested?.Invoke(mergePaths);
        }
        else if (!string.IsNullOrWhiteSpace(payload))
        {
            _onOpenRequested?.Invoke(payload);
        }
        return true;
    }

    public void Dispose()
    {
        if (_owned)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not held by this thread; nothing to release.
            }
        }
        _mutex.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CopyDataStruct
    {
        public IntPtr DwData;
        public int CbData;
        public IntPtr LpData;
    }

    /// <summary>Identifies our payload so a stray WM_COPYDATA is ignored.</summary>
    private const int CopyDataMagic = 0x43504446; // "CPDF"

    private const int SmtoAbortIfHung = 0x0002;

    /// <summary>WinForms' top-level window class, used to identify our own window.</summary>
    private const string WindowClassNamePrefix = "WindowsForms10.Window";

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, int flags, int timeout, out IntPtr result);
}
