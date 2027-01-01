using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CyberPDF.Common.I18n;

namespace CyberPDF.Common.Settings;

/// <summary>
/// Loads and saves <see cref="AppSettings"/> as JSON under the user's local
/// application data folder. Reads never throw: a corrupt or unreadable file
/// falls back to defaults so the app always starts.
/// </summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // Keep accents readable in the file instead of escaping them.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = SettingsJsonContext.Default,
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        TypeInfoResolver = SettingsJsonContext.Default,
    };

    // Resolve the generated metadata once. Serializing through JsonTypeInfo is
    // what keeps the trimmer and the AOT compiler able to see every property;
    // the generic overloads are reflection based and warn under both analyzers.
    private static readonly JsonTypeInfo<AppSettings> WriteInfo =
        (JsonTypeInfo<AppSettings>)WriteOptions.GetTypeInfo(typeof(AppSettings));

    private static readonly JsonTypeInfo<AppSettings> ReadInfo =
        (JsonTypeInfo<AppSettings>)ReadOptions.GetTypeInfo(typeof(AppSettings));

    private static readonly HashSet<string> StickyTrayPinSeenPaths = new(StringComparer.OrdinalIgnoreCase);

    public SettingsStore(string? filePath = null)
    {
        FilePath = filePath ?? Path.Combine(AppPaths.DataDirectory, "settings.json");
    }

    public void MarkTrayPinTipSeen()
    {
        lock (StickyTrayPinSeenPaths)
        {
            StickyTrayPinSeenPaths.Add(Path.GetFullPath(FilePath));
        }
        var current = Load();
        if (!current.HasSeenTrayPinTip)
        {
            current.HasSeenTrayPinTip = true;
            Save(current);
        }
    }

    public string FilePath { get; }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }
            var json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return new AppSettings();
            }
            var settings = JsonSerializer.Deserialize(json, ReadInfo) ?? new AppSettings();
            ApplyLegacyOnboardingDefault(settings, json);
            Sanitize(settings);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            // Sanitize and mutate a copy: callers keep their in-memory object,
            // and invalid state never reaches disk even when it came from code
            // instead of a hand-edited file.
            var copy = Clone(settings);
            lock (StickyTrayPinSeenPaths)
            {
                if (StickyTrayPinSeenPaths.Contains(Path.GetFullPath(FilePath)))
                {
                    copy.HasSeenTrayPinTip = true;
                }
            }
            Sanitize(copy);
            var directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Write to a temporary file and replace, so a crash mid-write cannot
            // leave a truncated settings file behind. The temp name carries a
            // GUID: a fixed name interleaves between concurrent processes and
            // survives a failed write as debris in the settings folder.
            var temp = $"{FilePath}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(copy, WriteInfo));
                File.Move(temp, FilePath, overwrite: true);
            }
            catch
            {
                try
                {
                    File.Delete(temp);
                }
                catch (Exception)
                {
                    // The debris holds a half-written file nobody reads; never
                    // let cleanup mask the original write error.
                }
                throw;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing settings is not worth interrupting the reader.
        }
    }

    public static bool ApplyLegacyOnboardingDefault(AppSettings settings, string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (string.Equals(prop.Name, nameof(AppSettings.OnboardingCompleted), StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            settings.OnboardingCompleted = true;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void Sanitize(AppSettings settings)
    {
        if (!Enum.IsDefined(settings.Theme))
        {
            settings.Theme = AppTheme.Default;
        }
        if (!string.IsNullOrWhiteSpace(settings.Language))
        {
            // Canonicalize known spellings/cultures to the shipped code; an
            // unknown value becomes null so the app follows the OS instead of
            // re-persisting garbage forever.
            settings.Language = Languages.Find(settings.Language)?.Code;
        }
        if (settings.RenderCacheBudgetMb is < 32 or > 2048)
        {
            settings.RenderCacheBudgetMb = 64;
        }
        settings.AccentTint = AccentTints.Normalize(settings.AccentTint);
        settings.ColorIntensity = AccentTints.NormalizeIntensity(settings.ColorIntensity);
        settings.HighlightColor = HighlightColors.Normalize(settings.HighlightColor);
        settings.CloseBehavior = CloseBehaviors.Normalize(settings.CloseBehavior);
        settings.RecentFiles = SanitizePathList(settings.RecentFiles, AppSettings.MaxRecentFiles);
        settings.SessionDocuments = SanitizePathList(settings.SessionDocuments, int.MaxValue);
        if (string.IsNullOrWhiteSpace(settings.SessionActiveDocument))
        {
            settings.SessionActiveDocument = null;
        }
        else
        {
            settings.SessionActiveDocument = settings.SessionActiveDocument.Trim();
        }
        settings.ViewStates = SanitizeViewStates(settings.ViewStates);

        // A width outside the allowed range, or a tab that does not exist, comes
        // from a hand-edited file or an older build; fall back to the defaults
        // instead of opening a panel of zero width.
        if (settings.SidePanelWidth < AppSettings.MinSidePanelWidth
            || settings.SidePanelWidth > AppSettings.MaxSidePanelWidth)
        {
            settings.SidePanelWidth = 190;
        }
        if (settings.SidePanelTab is < 0 or > 1)
        {
            settings.SidePanelTab = 0;
        }

        // Window size must be positive; coordinates may be negative on a
        // secondary monitor, but absurd values are rejected rather than
        // handed to Win32.
        if (settings.WindowWidth is <= 0 or > MaxWindowDimension)
        {
            settings.WindowWidth = null;
        }
        if (settings.WindowHeight is <= 0 or > MaxWindowDimension)
        {
            settings.WindowHeight = null;
        }
        if (settings.WindowX is < -MaxWindowCoordinate or > MaxWindowCoordinate)
        {
            settings.WindowX = null;
        }
        if (settings.WindowY is < -MaxWindowCoordinate or > MaxWindowCoordinate)
        {
            settings.WindowY = null;
        }
    }

    private const int MaxWindowDimension = 100_000;
    private const int MaxWindowCoordinate = 1_000_000;

    private static List<string> SanitizePathList(List<string>? source, int maxCount)
    {
        var result = new List<string>();
        if (source is null)
        {
            return result;
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in source)
        {
            if (string.IsNullOrWhiteSpace(value) || result.Count >= maxCount)
            {
                continue;
            }
            var trimmed = value.Trim();
            if (seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }
        return result;
    }

    private static Dictionary<string, DocumentViewState> SanitizeViewStates(Dictionary<string, DocumentViewState>? source)
    {
        var result = new Dictionary<string, DocumentViewState>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
        {
            return result;
        }
        foreach (var pair in source)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null)
            {
                continue;
            }
            SanitizeViewState(pair.Value);
            result[pair.Key.Trim()] = pair.Value;
        }
        return result;
    }

    private static void SanitizeViewState(DocumentViewState state)
    {
        if (state.Page < 0)
        {
            state.Page = 0;
        }
        // The viewer supports 10%-800%; non-finite values would poison layout.
        state.Zoom = !float.IsFinite(state.Zoom) || state.Zoom <= 0
            ? 1f
            : Math.Clamp(state.Zoom, 0.1f, 8f);
        var rotation = ((state.Rotation % 360) + 360) % 360;
        state.Rotation = rotation % 90 == 0 ? rotation : 0;
        if (state.SidePanelTab is int tab && (tab < 0 || tab > 1))
        {
            state.SidePanelTab = 0;
        }
    }

    private static AppSettings Clone(AppSettings source)
    {
        return new AppSettings
        {
            Theme = source.Theme,
            AccentTint = source.AccentTint,
            ColorIntensity = source.ColorIntensity,
            Language = source.Language,
            RestoreSession = source.RestoreSession,
            RememberPagePosition = source.RememberPagePosition,
            AutoCheckForUpdates = source.AutoCheckForUpdates,
            SkippedUpdateVersion = source.SkippedUpdateVersion,
            ShowSuiteRecommendations = source.ShowSuiteRecommendations,
            SidePanelOpen = source.SidePanelOpen,
            SidePanelTab = source.SidePanelTab,
            SidePanelWidth = source.SidePanelWidth,
            RenderCacheBudgetMb = source.RenderCacheBudgetMb,
            HighlightColor = source.HighlightColor,
            CloseBehavior = source.CloseBehavior,
            RecentFiles = source.RecentFiles is null ? new List<string>() : new List<string>(source.RecentFiles),
            SessionDocuments = source.SessionDocuments is null ? new List<string>() : new List<string>(source.SessionDocuments),
            SessionActiveDocument = source.SessionActiveDocument,
            ViewStates = CloneViewStates(source.ViewStates),
            WindowX = source.WindowX,
            WindowY = source.WindowY,
            WindowWidth = source.WindowWidth,
            WindowHeight = source.WindowHeight,
            WindowMaximized = source.WindowMaximized,
            OnboardingCompleted = source.OnboardingCompleted,
            HasSeenTrayPinTip = source.HasSeenTrayPinTip,
            MergeOpenAfterSave = source.MergeOpenAfterSave,
            ExtractOpenAfterSave = source.ExtractOpenAfterSave,
            OpenSavedPageAfterSave = source.OpenSavedPageAfterSave,
        };
    }

    private static Dictionary<string, DocumentViewState> CloneViewStates(Dictionary<string, DocumentViewState>? source)
    {
        var result = new Dictionary<string, DocumentViewState>(StringComparer.OrdinalIgnoreCase);
        if (source is null)
        {
            return result;
        }
        foreach (var pair in source)
        {
            if (pair.Value is null)
            {
                continue;
            }
            result[pair.Key] = new DocumentViewState
            {
                Page = pair.Value.Page,
                Zoom = pair.Value.Zoom,
                Rotation = pair.Value.Rotation,
                SidePanelOpen = pair.Value.SidePanelOpen,
                SidePanelTab = pair.Value.SidePanelTab,
            };
        }
        return result;
    }

    /// <summary>
    /// Maps the stored language to a shipped language, following Windows when
    /// unset. Resolution walks the <see cref="Languages"/> registry, so the
    /// codes, English names, native names and older aliases all come from one
    /// list, and an unknown value falls back to English, never to Spanish.
    /// </summary>
    public static Lang ResolveLanguage(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.Language)
            && Languages.Find(settings.Language.Trim()) is { } stored)
        {
            return stored;
        }

        // Unset (or unrecognized) means follow the OS through the same
        // registry; anything outside the six ships as English.
        return Languages.FromCulture(System.Globalization.CultureInfo.CurrentUICulture);
    }
}
