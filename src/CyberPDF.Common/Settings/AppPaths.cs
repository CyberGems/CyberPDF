namespace CyberPDF.Common.Settings;

/// <summary>
/// File-system locations used by the app. Installed builds keep everything
/// under the user's local application data folder, so installing or updating
/// never needs administrator rights and an uninstall can remove the whole tree.
/// Portable builds (an empty <c>portable.marker</c> beside the executable,
/// written by the publish script) keep the same data in the app folder instead,
/// so the folder can travel on a USB drive. The layout is resolved once per
/// process on first use; callers that need a different profile must set the
/// override before anything reads these properties.
/// </summary>
public static class AppPaths
{
    public const string AppFolderName = "CyberPDF";

    public const string PortableMarkerName = "portable.marker";

    /// <summary>
    /// Overrides the data folder. The desktop end-to-end test sets it to a
    /// throwaway directory so a run never touches the real profile.
    /// </summary>
    public const string UserDataDirEnvVar = "CYBERPDF_USER_DATA_DIR";

    public static string DataDirectory { get; }

    public static bool IsPortable { get; }

    static AppPaths()
    {
        (DataDirectory, IsPortable) = ResolveDataDirectory();
    }

    private static (string Directory, bool Portable) ResolveDataDirectory()
    {
        // An explicit override wins over both layouts: tests need a profile they
        // own, independent of where the executable happens to live.
        var overridden = Environment.GetEnvironmentVariable(UserDataDirEnvVar);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return (Path.GetFullPath(overridden), false);
        }

        // The marker decides the layout once, when this type initializes: the
        // app folder is writable by construction for a portable build, and a
        // marker there never exists for an installed build because the
        // installer never ships one, so the answer cannot change mid-process.
        if (File.Exists(Path.Combine(AppContext.BaseDirectory, PortableMarkerName)))
        {
            return (AppContext.BaseDirectory, true);
        }
        return (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppFolderName), false);
    }

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string LogDirectory => Path.Combine(DataDirectory, "logs");

    /// <summary>
    /// Directory that holds pdfium.dll at runtime. In development it is the
    /// fetched native folder; in a published build the DLL sits next to the exe.
    /// </summary>
    public static IEnumerable<string> NativeLibraryProbes()
    {
        yield return AppContext.BaseDirectory;

        // Development layout: <repo>/native/pdfium/bin, five parents up from
        // src/CyberPDF.UI/bin/<config>/<tfm>/; six probe iterations cover the
        // binary folder itself plus those five parents.
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 6 && current is not null; i++)
        {
            var candidate = Path.Combine(current.FullName, "native", "pdfium", "bin");
            if (Directory.Exists(candidate))
            {
                yield return candidate;
            }
            current = current.Parent;
        }
    }
}
