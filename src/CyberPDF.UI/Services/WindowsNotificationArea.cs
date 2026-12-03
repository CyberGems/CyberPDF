using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CyberPDF.UI.Services;

/// <summary>
/// Opens the Windows tray-icon settings page. On Windows 10, the Settings app
/// lands on the parent Taskbar page, so this invokes the nested "Select which
/// icons appear on the taskbar" hyperlink via Windows UI Automation COM.
/// </summary>
internal static class WindowsNotificationArea
{
    private const string TaskbarSettingsUri = "ms-settings:taskbar";
    private const string SettingsFrameClass = "ApplicationFrameWindow";
    private const string CoreWindowClass = "Windows.UI.Core.CoreWindow";

    private const int TreeScopeDescendants = 0x4;
    private const int UiaInvokePatternId = 10000;
    private const int UiaControlTypePropertyId = 30003;
    private const int UiaButtonControlTypeId = 50000;
    private const int UiaHyperlinkControlTypeId = 50005;

    private static readonly Guid ClsidCuiAutomation = new("ff48dba4-60ef-4201-aa87-54103eef594e");
    private static readonly Guid IidIuiAutomationInvokePattern = new("fb377fbe-8ea6-46d5-9c73-6499642d3059");

    private static readonly string[] IconListLinkFragments =
    [
        "icons appear on the taskbar",
        "iconos que aparecen",
        "iconos que aparecer",
        "seleccionar qué iconos",
        "seleccionar que iconos",
        "seleccionar los iconos",
        "symbole in der taskleiste",
        "icônes qui s'affichent",
        "icones qui s'affichent",
        "icone da visualizzare sulla barra",
        "ícones que aparecem na barra",
        "icones que aparecem na barra",
        "タスク",
        "选择哪些图标",
        "選擇哪些圖示",
    ];

    private static readonly string[] IconListPageFragments =
    [
        "always show all icons in the notification area",
        "mostrar siempre todos los iconos",
        "alle symbole im infobereich",
        "toujours afficher toutes les icônes",
        "toujours afficher toutes les icones",
        "mostra sempre tutte le icone nell'area di notifica",
        "sempre mostrar todos os ícones na área de notificação",
        "sempre mostrar todos os icones na area de notificacao",
        "通知領域",
        "始终在通知区域",
        "始終在通知區域",
    ];

    private static readonly string[] SettingsWindowTitles =
    [
        "Settings",
        "Configuración",
        "Einstellungen",
        "Paramètres",
        "Impostazioni",
        "Configurações",
        "設定",
        "设置",
    ];

    public static void OpenIconSettings(Action<string> openUri)
    {
        try
        {
            openUri(TaskbarSettingsUri);
            // Windows 11+ removed the nested notification-area page; ms-settings:taskbar is already final.
            if (GetWindowsBuildNumber() >= 22000)
            {
                return;
            }

            var worker = new Thread(TryOpenIconListPage)
            {
                IsBackground = true,
                Name = "cyberpdf-tray-icon-settings",
            };
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unable to open Windows tray icon settings: {ex}");
        }
    }

    internal static bool IsIconListLink(string? name) => ContainsAny(name, IconListLinkFragments);

    internal static bool IsIconListPage(string? name) => ContainsAny(name, IconListPageFragments);

    internal static bool IsSettingsWindowTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return false;
        foreach (var candidate in SettingsWindowTitles)
        {
            if (title.Contains(candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    internal static string? TryReadElementNameForTest(IntPtr hwnd)
    {
        string? resolvedName = null;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var automation = CreateAutomation();
                if (automation == null) return;

                if (automation.ElementFromHandle(hwnd, out var root) != 0 || root == null) return;
                if (root.get_CurrentName(out var rootName) == 0 && !string.IsNullOrWhiteSpace(rootName))
                {
                    resolvedName = rootName;
                }

                // Exercise CreateTrueCondition, CreatePropertyCondition, and FindAll so COM slots are verified.
                if (automation.CreateTrueCondition(out var trueCond) == 0 && trueCond != null
                    && root.FindAll(TreeScopeDescendants, trueCond, out var allNodes) == 0 && allNodes != null)
                {
                    _ = allNodes.get_Length(out _);
                }
                if (automation.CreatePropertyCondition(UiaControlTypePropertyId, UiaHyperlinkControlTypeId, out var linkCond) == 0
                    && linkCond != null
                    && root.FindAll(TreeScopeDescendants, linkCond, out var linkNodes) == 0
                    && linkNodes != null)
                {
                    _ = linkNodes.get_Length(out _);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        })
        {
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(5));

        if (failure != null) throw failure;
        return resolvedName;
    }

    private static IUIAutomation? CreateAutomation()
    {
        var type = Type.GetTypeFromCLSID(ClsidCuiAutomation);
        return type != null ? Activator.CreateInstance(type) as IUIAutomation : null;
    }

    private static void TryOpenIconListPage()
    {
        try
        {
            var automation = CreateAutomation();
            if (automation == null) return;

            var deadline = DateTime.UtcNow.AddSeconds(12);
            while (DateTime.UtcNow < deadline)
            {
                var window = FindSettingsWindow(automation);
                if (window != null)
                {
                    if (HasIconListPageFragment(automation, window))
                    {
                        return;
                    }
                    if (TryInvokeIconListLink(automation, window))
                    {
                        return;
                    }
                }

                Thread.Sleep(250);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Unable to navigate to tray icon list: {ex}");
        }
    }

    private static IUIAutomationElement? FindSettingsWindow(IUIAutomation automation)
    {
        var hwnd = FindSystemSettingsHwnd();
        if (hwnd == IntPtr.Zero) return null;

        var core = FindDescendantByClass(hwnd, CoreWindowClass);
        var target = core != IntPtr.Zero ? core : hwnd;
        return automation.ElementFromHandle(target, out var element) == 0 ? element : null;
    }

    private static IntPtr FindSystemSettingsHwnd()
    {
        foreach (var title in SettingsWindowTitles)
        {
            var hwnd = FindWindow(SettingsFrameClass, title);
            if (hwnd != IntPtr.Zero && IsWindowVisible(hwnd))
            {
                return hwnd;
            }
        }

        IntPtr found = IntPtr.Zero;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || !ClassNameEquals(hwnd, SettingsFrameClass))
            {
                return true;
            }
            if (IsSettingsWindowTitle(GetWindowTitle(hwnd)))
            {
                found = hwnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static IntPtr FindDescendantByClass(IntPtr parent, string className)
    {
        var direct = FindWindowEx(parent, IntPtr.Zero, className, null);
        if (direct != IntPtr.Zero) return direct;

        var child = IntPtr.Zero;
        while (true)
        {
            child = FindWindowEx(parent, child, null, null);
            if (child == IntPtr.Zero) break;
            var nested = FindDescendantByClass(child, className);
            if (nested != IntPtr.Zero) return nested;
        }
        return IntPtr.Zero;
    }

    private static bool TryInvokeIconListLink(IUIAutomation automation, IUIAutomationElement window)
    {
        if (InvokeMatching(automation, window, UiaHyperlinkControlTypeId)) return true;
        if (InvokeMatching(automation, window, UiaButtonControlTypeId)) return true;
        return InvokeMatching(automation, window, null);
    }

    private static bool InvokeMatching(IUIAutomation automation, IUIAutomationElement window, int? controlType)
    {
        IUIAutomationCondition? condition = null;
        var hr = controlType.HasValue
            ? automation.CreatePropertyCondition(UiaControlTypePropertyId, controlType.Value, out condition)
            : automation.CreateTrueCondition(out condition);
        if (hr != 0 || condition == null) return false;

        if (window.FindAll(TreeScopeDescendants, condition, out var nodes) != 0 || nodes == null) return false;
        if (nodes.get_Length(out var count) != 0) return false;

        var invokeIid = IidIuiAutomationInvokePattern;
        for (var i = 0; i < count; i++)
        {
            if (nodes.GetElement(i, out var node) != 0 || node == null) continue;
            if (node.get_CurrentName(out var name) != 0 || !IsIconListLink(name)) continue;

            if (node.GetCurrentPatternAs(UiaInvokePatternId, ref invokeIid, out var obj) == 0
                && obj is IUIAutomationInvokePattern invoke
                && invoke.Invoke() == 0)
            {
                return true;
            }
        }
        return false;
    }

    private static bool HasIconListPageFragment(IUIAutomation automation, IUIAutomationElement window)
    {
        if (automation.CreateTrueCondition(out var condition) != 0 || condition == null) return false;
        if (window.FindAll(TreeScopeDescendants, condition, out var nodes) != 0 || nodes == null) return false;
        if (nodes.get_Length(out var count) != 0) return false;

        for (var i = 0; i < count; i++)
        {
            if (nodes.GetElement(i, out var node) != 0 || node == null) continue;
            if (node.get_CurrentName(out var name) == 0 && IsIconListPage(name))
            {
                return true;
            }
        }
        return false;
    }

    private static bool ContainsAny(string? text, string[] fragments)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var fragment in fragments)
        {
            if (text.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static int GetWindowsBuildNumber()
    {
        try
        {
            var version = new RtlOsVersionInfoEx { Size = Marshal.SizeOf<RtlOsVersionInfoEx>() };
            if (RtlGetVersion(ref version) == 0)
            {
                return version.BuildNumber;
            }
        }
        catch
        {
            // Fall back to Environment.OSVersion below.
        }
        return Environment.OSVersion.Version.Build;
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        var buffer = new char[256];
        var len = GetWindowText(hwnd, buffer, buffer.Length);
        return len > 0 ? new string(buffer, 0, len) : string.Empty;
    }

    private static bool ClassNameEquals(IntPtr hwnd, string className)
    {
        var buffer = new char[256];
        var len = GetClassName(hwnd, buffer, buffer.Length);
        return len > 0 && MemoryExtensions.Equals(buffer.AsSpan(0, len), className.AsSpan(), StringComparison.Ordinal);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RtlOsVersionInfoEx
    {
        public int Size;
        public int MajorVersion;
        public int MinorVersion;
        public int BuildNumber;
        public int PlatformId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string ServicePack;
        public short ServicePackMajor;
        public short ServicePackMinor;
        public short SuiteMask;
        public byte ProductType;
        public byte Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("ntdll.dll")]
    private static extern int RtlGetVersion(ref RtlOsVersionInfoEx versionInfo);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, [Out] char[] lpClassName, int nMaxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, [Out] char[] lpString, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [ComImport]
    [Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomation
    {
        [PreserveSig] int CompareElements(IUIAutomationElement el1, IUIAutomationElement el2, out int areSame);
        [PreserveSig] int CompareRuntimeIds(IntPtr runtimeId1, IntPtr runtimeId2, out int areSame);
        [PreserveSig] int GetRootElement(out IUIAutomationElement? root);
        [PreserveSig] int ElementFromHandle(IntPtr hwnd, out IUIAutomationElement? element);
        [PreserveSig] int ElementFromPoint(NativePoint pt, out IUIAutomationElement? element);
        [PreserveSig] int GetFocusedElement(out IUIAutomationElement? element);
        [PreserveSig] int GetRootElementBuildCache(IntPtr cacheRequest, out IUIAutomationElement? root);
        [PreserveSig] int ElementFromHandleBuildCache(IntPtr hwnd, IntPtr cacheRequest, out IUIAutomationElement? element);
        [PreserveSig] int ElementFromPointBuildCache(NativePoint pt, IntPtr cacheRequest, out IUIAutomationElement? element);
        [PreserveSig] int GetFocusedElementBuildCache(IntPtr cacheRequest, out IUIAutomationElement? element);
        [PreserveSig] int CreateTreeWalker(IUIAutomationCondition condition, out IntPtr walker);
        [PreserveSig] int get_ControlViewWalker(out IntPtr walker);
        [PreserveSig] int get_ContentViewWalker(out IntPtr walker);
        [PreserveSig] int get_RawViewWalker(out IntPtr walker);
        [PreserveSig] int get_RawViewCondition(out IUIAutomationCondition? condition);
        [PreserveSig] int get_ControlViewCondition(out IUIAutomationCondition? condition);
        [PreserveSig] int get_ContentViewCondition(out IUIAutomationCondition? condition);
        [PreserveSig] int CreateCacheRequest(out IntPtr cacheRequest);
        [PreserveSig] int CreateTrueCondition(out IUIAutomationCondition? newCondition);
        [PreserveSig] int CreateFalseCondition(out IUIAutomationCondition? newCondition);
        [PreserveSig] int CreatePropertyCondition(int propertyId, [MarshalAs(UnmanagedType.Struct)] object value, out IUIAutomationCondition? newCondition);
    }

    [ComImport]
    [Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElement
    {
        [PreserveSig] int SetFocus();
        [PreserveSig] int GetRuntimeId(out IntPtr runtimeId);
        [PreserveSig] int FindFirst(int scope, IUIAutomationCondition condition, out IUIAutomationElement? found);
        [PreserveSig] int FindAll(int scope, IUIAutomationCondition condition, out IUIAutomationElementArray? found);
        [PreserveSig] int FindFirstBuildCache(int scope, IUIAutomationCondition condition, IntPtr cacheRequest, out IUIAutomationElement? found);
        [PreserveSig] int FindAllBuildCache(int scope, IUIAutomationCondition condition, IntPtr cacheRequest, out IUIAutomationElementArray? found);
        [PreserveSig] int BuildUpdatedCache(IntPtr cacheRequest, out IUIAutomationElement? updatedElement);
        [PreserveSig] int GetCurrentPropertyValue(int propertyId, out object retVal);
        [PreserveSig] int GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, out object retVal);
        [PreserveSig] int GetCachedPropertyValue(int propertyId, out object retVal);
        [PreserveSig] int GetCachedPropertyValueEx(int propertyId, int ignoreDefaultValue, out object retVal);
        [PreserveSig] int GetCurrentPatternAs(int patternId, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? patternObject);
        [PreserveSig] int GetCachedPatternAs(int patternId, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object? patternObject);
        [PreserveSig] int GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? patternObject);
        [PreserveSig] int GetCachedPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object? patternObject);
        [PreserveSig] int GetCachedParent(out IUIAutomationElement? parent);
        [PreserveSig] int GetCachedChildren(out IUIAutomationElementArray? children);
        [PreserveSig] int get_CurrentProcessId(out int retVal);
        [PreserveSig] int get_CurrentControlType(out int retVal);
        [PreserveSig] int get_CurrentLocalizedControlType([MarshalAs(UnmanagedType.BStr)] out string? retVal);
        [PreserveSig] int get_CurrentName([MarshalAs(UnmanagedType.BStr)] out string? retVal);
    }

    [ComImport]
    [Guid("14314595-b4bc-4055-95f2-58f2e42c9855")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationElementArray
    {
        [PreserveSig] int get_Length(out int length);
        [PreserveSig] int GetElement(int index, out IUIAutomationElement? element);
    }

    [ComImport]
    [Guid("352ffba8-0973-437c-a61f-f64cafd81df9")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationCondition
    {
    }

    [ComImport]
    [Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUIAutomationInvokePattern
    {
        [PreserveSig] int Invoke();
    }
}
