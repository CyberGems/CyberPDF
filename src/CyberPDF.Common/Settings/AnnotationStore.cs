using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace CyberPDF.Common.Settings;

/// <summary>
/// Allowed highlight color identifiers persisted in <c>annotations.json</c>.
/// The actual RGBA values live per theme in <c>Theme.Palette</c>.
/// </summary>
public static class HighlightColors
{
    public const string Yellow = "yellow";
    public const string Green = "green";
    public const string Blue = "blue";
    public const string Pink = "pink";

    public static readonly string[] All = [Yellow, Green, Blue, Pink];

    public static string Normalize(string? color)
    {
        if (string.IsNullOrWhiteSpace(color))
        {
            return Yellow;
        }

        return color.Trim().ToLowerInvariant() switch
        {
            Green => Green,
            Blue => Blue,
            Pink => Pink,
            _ => Yellow,
        };
    }
}

/// <summary>
/// Highlighted span of text on a PDF page, stored as character indices into
/// PDFium's per-page character table so it scales with zoom and rotation.
/// </summary>
public sealed class TextHighlight
{
    public string Id { get; set; } = string.Empty;

    public int PageIndex { get; set; }

    public int Start { get; set; }

    public int Length { get; set; }

    public string Color { get; set; } = HighlightColors.Yellow;

    public string Snippet { get; set; } = string.Empty;
}

/// <summary>
/// User-created bookmark tied to a specific page of a PDF document.
/// </summary>
public sealed class PersonalBookmark
{
    public int PageIndex { get; set; }

    public string Label { get; set; } = string.Empty;

    public long CreatedUtcTicks { get; set; }
}

/// <summary>
/// Per-document highlights and personal bookmarks.
/// </summary>
public sealed class DocumentAnnotations
{
    public List<TextHighlight> Highlights { get; set; } = [];

    public List<PersonalBookmark> Bookmarks { get; set; } = [];
}

/// <summary>
/// Root container persisted to <c>annotations.json</c>.
/// </summary>
public sealed class AnnotationSet
{
    public Dictionary<string, DocumentAnnotations> Documents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Outcome of one save attempt. A failed save never throws, but the caller must
/// tell the user instead of assuming the annotations reached disk; when
/// possible a recovery copy is written so the session data can be restored.
/// </summary>
public sealed class AnnotationSaveResult
{
    private AnnotationSaveResult(bool succeeded, string? recoveryPath, Exception? error)
    {
        Succeeded = succeeded;
        RecoveryPath = recoveryPath;
        Error = error;
    }

    public bool Succeeded { get; }

    /// <summary>Where the fallback copy was written, or null when it also failed.</summary>
    public string? RecoveryPath { get; }

    public Exception? Error { get; }

    public static AnnotationSaveResult Ok { get; } = new(true, null, null);

    public static AnnotationSaveResult Failed(Exception error, string? recoveryPath)
        => new(false, recoveryPath, error);
}

/// <summary>
/// Result of reading <c>annotations.json</c>, including whether a recovery copy
/// or the damaged original had to be preserved.
/// </summary>
public sealed class AnnotationLoadResult
{
    public AnnotationLoadResult(
        AnnotationSet set,
        bool recoveredFromBackup,
        string? recoveryFilePath,
        string? corruptBackupPath,
        bool mainFileUnreadable)
    {
        Set = set;
        RecoveredFromBackup = recoveredFromBackup;
        RecoveryFilePath = recoveryFilePath;
        CorruptBackupPath = corruptBackupPath;
        MainFileUnreadable = mainFileUnreadable;
    }

    public AnnotationSet Set { get; }

    public bool RecoveredFromBackup { get; }

    public string? RecoveryFilePath { get; }

    public string? CorruptBackupPath { get; }

    public bool MainFileUnreadable { get; }
}

/// <summary>
/// Reads and writes per-document reading annotations to
/// <c>%LOCALAPPDATA%\CyberPDF\annotations.json</c>. Uses an atomic write-and-replace
/// strategy matching <see cref="SettingsStore"/> so crashes never corrupt user data.
/// </summary>
public sealed class AnnotationStore
{
    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // Keep accents readable in the file instead of escaping them.
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = AnnotationJsonContext.Default,
    };

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        // Hand-edited or PascalCase files must not silently lose the user's
        // highlights, so deserialization mirrors SettingsStore.
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        TypeInfoResolver = AnnotationJsonContext.Default,
    };

    private static readonly JsonTypeInfo<AnnotationSet> WriteInfo =
        (JsonTypeInfo<AnnotationSet>)WriteOptions.GetTypeInfo(typeof(AnnotationSet));

    private static readonly JsonTypeInfo<AnnotationSet> ReadInfo =
        (JsonTypeInfo<AnnotationSet>)ReadOptions.GetTypeInfo(typeof(AnnotationSet));

    private readonly string _path;

    public AnnotationStore()
        : this(Path.Combine(AppPaths.DataDirectory, "annotations.json"))
    {
    }

    public AnnotationStore(string path)
    {
        _path = path;
    }

    public string FilePath => _path;

    /// <summary>
    /// Sibling fallback file written when the primary file cannot be replaced
    /// (for example while antivirus or cloud sync holds a lock).
    /// </summary>
    public string RecoveryPath
    {
        get
        {
            var directory = Path.GetDirectoryName(_path) ?? string.Empty;
            var name = Path.GetFileNameWithoutExtension(_path);
            var extension = Path.GetExtension(_path);
            return Path.Combine(directory, $"{name}.recovery{extension}");
        }
    }

    public AnnotationSet Load() => LoadWithStatus().Set;

    public AnnotationLoadResult LoadWithStatus()
    {
        var recoveryState = TryReadFile(RecoveryPath, out var recoverySet, out _);
        var mainState = TryReadFile(_path, out var mainSet, out _);

        var useRecovery = recoveryState == ReadState.Loaded
            && (mainState != ReadState.Loaded || RecoveryIsAtLeastAsNewAsMain());
        if (useRecovery)
        {
            string? corruptBackup = null;
            var mainUnreadable = mainState == ReadState.Invalid;
            if (mainUnreadable)
            {
                corruptBackup = PreserveCorruptMainFile();
            }

            return new AnnotationLoadResult(
                recoverySet,
                recoveredFromBackup: true,
                recoveryFilePath: RecoveryPath,
                corruptBackupPath: corruptBackup,
                mainFileUnreadable: mainUnreadable);
        }

        if (mainState == ReadState.Loaded)
        {
            return new AnnotationLoadResult(mainSet, false, null, null, false);
        }

        if (mainState == ReadState.Invalid)
        {
            return new AnnotationLoadResult(
                new AnnotationSet(),
                recoveredFromBackup: false,
                recoveryFilePath: null,
                corruptBackupPath: PreserveCorruptMainFile(),
                mainFileUnreadable: true);
        }

        return new AnnotationLoadResult(new AnnotationSet(), false, null, null, false);
    }

    public AnnotationSaveResult Save(AnnotationSet collection)
    {
        ArgumentNullException.ThrowIfNull(collection);

        var json = JsonSerializer.Serialize(collection, WriteInfo);
        if (TryWriteAtomic(_path, json, out var error))
        {
            TryDeleteFile(RecoveryPath);
            return AnnotationSaveResult.Ok;
        }

        // Keep the user's annotations retrievable even when the primary file is
        // locked or read-only. The caller surfaces the failure and this path.
        string? recoveryPath = null;
        if (TryWriteAtomic(RecoveryPath, json, out _))
        {
            recoveryPath = RecoveryPath;
        }

        return AnnotationSaveResult.Failed(error!, recoveryPath);
    }

    public static string NormalizeDocumentKey(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.Trim();
        try
        {
            return Path.GetFullPath(trimmed);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return trimmed;
        }
    }

    public static DocumentAnnotations GetForDocument(AnnotationSet collection, string path)
    {
        ArgumentNullException.ThrowIfNull(collection);
        if (string.IsNullOrWhiteSpace(path))
        {
            return new DocumentAnnotations();
        }

        var key = NormalizeDocumentKey(path);
        if (TryFindDocument(collection, key, out _, out var existing))
        {
            return existing;
        }

        return new DocumentAnnotations();
    }

    public static void SetForDocument(AnnotationSet collection, string path, DocumentAnnotations entry)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var key = NormalizeDocumentKey(path);
        if (TryFindDocument(collection, key, out var existingKey, out _))
        {
            collection.Documents.Remove(existingKey);
        }

        var sanitized = SanitizeDocument(entry);
        if (sanitized.Highlights.Count == 0 && sanitized.Bookmarks.Count == 0)
        {
            return;
        }

        collection.Documents[key] = sanitized;
    }

    private enum ReadState
    {
        Missing,
        Loaded,
        Invalid,
    }

    private static ReadState TryReadFile(string path, out AnnotationSet set, out Exception? error)
    {
        set = new AnnotationSet();
        error = null;
        try
        {
            if (!File.Exists(path))
            {
                return ReadState.Missing;
            }

            var json = File.ReadAllText(path);
            var loaded = JsonSerializer.Deserialize(json, ReadInfo);
            if (loaded is null)
            {
                error = new JsonException("Annotation file had no content.");
                return ReadState.Invalid;
            }

            set = NormalizeLoaded(loaded);
            return ReadState.Loaded;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex;
            return ReadState.Invalid;
        }
    }

    private static AnnotationSet NormalizeLoaded(AnnotationSet loaded)
    {
        // Re-index with case-insensitive keys after deserialization so lookups
        // stay case-insensitive on Windows paths.
        var normalized = new AnnotationSet();
        foreach (var pair in loaded.Documents ?? new Dictionary<string, DocumentAnnotations>())
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is null)
            {
                continue;
            }

            var sanitized = SanitizeDocument(pair.Value);
            if (sanitized.Highlights.Count == 0 && sanitized.Bookmarks.Count == 0)
            {
                continue;
            }

            normalized.Documents[NormalizeDocumentKey(pair.Key)] = sanitized;
        }
        return normalized;
    }

    private bool RecoveryIsAtLeastAsNewAsMain()
    {
        try
        {
            return File.GetLastWriteTimeUtc(RecoveryPath) >= File.GetLastWriteTimeUtc(_path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return true;
        }
    }

    private string? PreserveCorruptMainFile()
    {
        if (!File.Exists(_path))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(_path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(_path);
        var extension = Path.GetExtension(_path);
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var candidate = Path.Combine(directory, $"{name}.corrupt-{stamp}{extension}");
        var suffix = 1;
        try
        {
            while (File.Exists(candidate))
            {
                candidate = Path.Combine(directory, $"{name}.corrupt-{stamp}-{suffix}{extension}");
                suffix++;
            }
            File.Copy(_path, candidate, overwrite: false);
            return candidate;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool TryWriteAtomic(string path, string json, out Exception? error)
    {
        error = null;
        var tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(tempPath, json);
            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            error = ex;
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup only; the next save retries.
            }
            return false;
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // A stale recovery copy does not hurt: the primary file succeeded.
        }
    }

    private static bool TryFindDocument(
        AnnotationSet collection,
        string normalizedKey,
        out string matchedKey,
        out DocumentAnnotations value)
    {
        if (collection.Documents.TryGetValue(normalizedKey, out var exact) && exact is not null)
        {
            matchedKey = normalizedKey;
            value = exact;
            return true;
        }

        foreach (var pair in collection.Documents)
        {
            if (string.Equals(NormalizeDocumentKey(pair.Key), normalizedKey, StringComparison.OrdinalIgnoreCase) &&
                pair.Value is not null)
            {
                matchedKey = pair.Key;
                value = pair.Value;
                return true;
            }
        }

        matchedKey = string.Empty;
        value = new DocumentAnnotations();
        return false;
    }

    private static DocumentAnnotations SanitizeDocument(DocumentAnnotations source)
    {
        var result = new DocumentAnnotations();

        // Every valid highlight is preserved: silently dropping entries beyond a
        // cap loses user work while the UI keeps confirming the add action.
        foreach (var h in source.Highlights ?? [])
        {
            if (h is null || h.PageIndex < 0 || h.Start < 0 || h.Length <= 0)
            {
                continue;
            }

            result.Highlights.Add(new TextHighlight
            {
                Id = string.IsNullOrWhiteSpace(h.Id) ? Guid.NewGuid().ToString("N") : h.Id,
                PageIndex = h.PageIndex,
                Start = h.Start,
                Length = h.Length,
                Color = HighlightColors.Normalize(h.Color),
                Snippet = h.Snippet ?? string.Empty,
            });
        }

        var seenPages = new HashSet<int>();
        foreach (var b in (source.Bookmarks ?? []).OrderBy(item => item.PageIndex))
        {
            if (b is null || b.PageIndex < 0 || !seenPages.Add(b.PageIndex))
            {
                continue;
            }

            result.Bookmarks.Add(new PersonalBookmark
            {
                PageIndex = b.PageIndex,
                Label = b.Label ?? string.Empty,
                CreatedUtcTicks = b.CreatedUtcTicks,
            });
        }

        return result;
    }
}
