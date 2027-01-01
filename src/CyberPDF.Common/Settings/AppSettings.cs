using System.Text.Json.Serialization;

namespace CyberPDF.Common.Settings;

/// <summary>Allowed accent tint identifiers persisted in settings.</summary>
public static class AccentTints
{
    public const string Cyan = "cyan";
    public const string Blue = "blue";
    public const string Violet = "violet";
    public const string Pink = "pink";
    public const string Rose = "rose";
    public const string Red = "red";
    public const string Coral = "coral";
    public const string Amber = "amber";
    public const string Green = "green";
    public const string Silver = "silver";

    /// <summary>Legacy identifier stored by older profiles; normalized to Green.</summary>
    public const string Emerald = "emerald";

    public const int DefaultIntensity = 100;
    public const int MinIntensity = 0;
    public const int MaxIntensity = 100;
    public const int IntensityStep = 5;

    /// <summary>Clamps an accent intensity to 0-100 and snaps it to the 5-point suite step.</summary>
    public static int NormalizeIntensity(int value) =>
        Math.Clamp((int)Math.Round(value / (double)IntensityStep, MidpointRounding.AwayFromZero) * IntensityStep, MinIntensity, MaxIntensity);

    public static readonly IReadOnlyList<string> All =
    [
        Cyan,
        Blue,
        Violet,
        Pink,
        Rose,
        Red,
        Coral,
        Amber,
        Green,
        Silver,
    ];

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Cyan;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            Blue => Blue,
            Violet => Violet,
            Pink => Pink,
            Rose => Rose,
            Red => Red,
            Coral => Coral,
            Amber => Amber,
            Green or Emerald => Green,
            Silver => Silver,
            _ => Cyan,
        };
    }

    public static string LabelKey(string tintId) => Normalize(tintId) switch
    {
        Blue => "AccentTintBlue",
        Violet => "AccentTintViolet",
        Pink => "AccentTintPink",
        Rose => "AccentTintRose",
        Red => "AccentTintRed",
        Coral => "AccentTintCoral",
        Amber => "AccentTintAmber",
        Green => "AccentTintGreen",
        Silver => "AccentTintSilver",
        _ => "AccentTintCyan",
    };
}

/// <summary>Interface themes, matching the suite's functional scheme.</summary>
public enum AppTheme
{
    /// <summary>Default: deep neutral backgrounds with the CyberGems teal accent.</summary>
    Default,

    /// <summary>Gray: sober desaturated grays, keeping the active accent tint.</summary>
    Gray,

    /// <summary>Light: warm off-white, never pure white.</summary>
    Light,
}

/// <summary>
/// User options persisted between sessions. Deliberately a plain mutable class:
/// it is serialized as JSON and small enough that a record with init-only
/// members would only complicate the loader.
/// </summary>
public sealed class AppSettings
{
    public AppTheme Theme { get; set; } = AppTheme.Default;

    /// <summary>Accent tint identifier (<c>cyan</c> first/default through <c>silver</c>).</summary>
    public string AccentTint { get; set; } = AccentTints.Cyan;

    /// <summary>Accent saturation strength from 0 (soft) to 100 (certified tint), in 5-point steps.</summary>
    [JsonPropertyName("colorIntensity")]
    public int ColorIntensity { get; set; } = AccentTints.DefaultIntensity;

    /// <summary>UI language. Null means "follow Windows".</summary>
    public string? Language { get; set; }

    public bool RestoreSession { get; set; } = true;

    public bool RememberPagePosition { get; set; } = true;

    /// <summary>
    /// Checks GitHub once, shortly after the window opens. Manual checks from
    /// About and the tray remain available when this is off.
    /// </summary>
    public bool AutoCheckForUpdates { get; set; } = true;

    /// <summary>Release tag the user chose to skip, without the leading v.</summary>
    public string? SkippedUpdateVersion { get; set; }

    /// <summary>
    /// Whether the tray "More from CyberGems" flyout is offered. Off hides the
    /// entry and its flyout entirely; the About dialog keeps its own list.
    /// </summary>
    public bool ShowSuiteRecommendations { get; set; } = true;

    /// <summary>
    /// Whether the side panel is open, for documents that were never opened
    /// before. A document with its own choice in <see cref="DocumentViewState"/>
    /// overrides this.
    /// </summary>
    public bool SidePanelOpen { get; set; }

    /// <summary>Panel tab: 0 is pages, 1 is bookmarks.</summary>
    public int SidePanelTab { get; set; }

    /// <summary>Panel width in device pixels, so a dragged width survives.</summary>
    public int SidePanelWidth { get; set; } = 190;

    /// <summary>
    /// Upper bound for rendered bitmap memory, in megabytes. Sized for a reader:
    /// enough for the visible pages at high zoom plus prefetch, without turning
    /// into the kind of memory hog this app exists to avoid.
    /// </summary>
    public int RenderCacheBudgetMb { get; set; } = 64;

    /// <summary>Default color identifier used by the highlight button and shortcut.</summary>
    public string HighlightColor { get; set; } = HighlightColors.Yellow;

    /// <summary>What clicking window close does: <c>ask</c>, <c>tray</c>, or <c>quit</c>.</summary>
    public string CloseBehavior { get; set; } = CloseBehaviors.Ask;

    /// <summary>Paths of recently opened documents, most recent first.</summary>
    public List<string> RecentFiles { get; set; } = new();

    /// <summary>
    /// Documents open when the app last ran, normalized full paths in tab
    /// order. Only restored when <see cref="RestoreSession"/> is set.
    /// </summary>
    public List<string> SessionDocuments { get; set; } = new();

    /// <summary>Document that was active when the app last ran, or null for the start tab.</summary>
    public string? SessionActiveDocument { get; set; }

    /// <summary>Per-document view state, keyed by normalized full path.</summary>
    public Dictionary<string, DocumentViewState> ViewStates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public const int MaxRecentFiles = 12;

    /// <summary>
    /// Panel width bounds in device pixels. The panel contents are a fixed
    /// pixel layout (132 px thumbnails and bookmark rows), so anything wider
    /// than the cap only adds empty space and squeezes the page.
    /// </summary>
    public const int MinSidePanelWidth = 140;

    public const int MaxSidePanelWidth = 320;

    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    public int? WindowWidth { get; set; }

    public int? WindowHeight { get; set; }

    public bool WindowMaximized { get; set; }

    public bool OnboardingCompleted { get; set; }

    public bool HasSeenTrayPinTip { get; set; }

    /// <summary>Whether the Merge PDFs dialog opens the combined file after saving.</summary>
    public bool MergeOpenAfterSave { get; set; } = true;

    /// <summary>Whether the Extract pages dialog opens the extracted file after saving.</summary>
    public bool ExtractOpenAfterSave { get; set; } = true;

    /// <summary>Whether Save page as... opens the exported single-page PDF in a new tab.</summary>
    public bool OpenSavedPageAfterSave { get; set; }
}

/// <summary>Allowed window close actions persisted in settings.</summary>
public static class CloseBehaviors
{
    public const string Ask = "ask";
    public const string Tray = "tray";
    public const string Quit = "quit";

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return Ask;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            Tray => Tray,
            Quit => Quit,
            _ => Ask,
        };
    }
}

/// <summary>Last position inside a document, restored when it is reopened.</summary>
public sealed class DocumentViewState
{
    public int Page { get; set; }

    /// <summary>Zoom factor where 1.0 is 100%.</summary>
    public float Zoom { get; set; } = 1f;

    /// <summary>Rotation in degrees, always a multiple of 90.</summary>
    public int Rotation { get; set; }

    /// <summary>
    /// Side panel state for this document. Null means the user never chose one
    /// here, so the global preference applies; a stored false is a document the
    /// user deliberately reads with the panel closed.
    /// </summary>
    public bool? SidePanelOpen { get; set; }

    /// <summary>Panel tab for this document: 0 is pages, 1 is bookmarks.</summary>
    public int? SidePanelTab { get; set; }
}
