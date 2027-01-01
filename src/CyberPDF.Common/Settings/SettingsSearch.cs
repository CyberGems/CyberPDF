using System.Globalization;
using System.Text;
using CyberPDF.Common.I18n;

namespace CyberPDF.Common.Settings;

/// <summary>
/// One logical setting in the Settings dialog. The id identifies the real
/// control that a search result reveals; only labels, descriptions, section
/// names and option labels are indexed, never current values or user data.
/// </summary>
public sealed record SettingsSearchEntry(
    string Id,
    int Section,
    string SectionKey,
    string TitleKey,
    string DescriptionKey,
    IReadOnlyList<string>? OptionKeys = null,
    IReadOnlyList<string>? Literals = null);

/// <summary>
/// Pure matching rules for the Settings search field. The dialog supplies the
/// active translations and any formatted option labels, so this type stays
/// independent of WinForms and of the current settings values.
/// </summary>
public static class SettingsSearch
{
    private static readonly int[] CacheBudgets = [64, 128, 256, 512];

    private static readonly IReadOnlyList<string> TintOptionKeys =
        AccentTints.All.Select(AccentTints.LabelKey).ToArray();

    // Every spelling the language registry accepts (native name, English
    // name, culture code and legacy aliases) is searchable, so "english",
    // "en-US" or "pt" find the language setting regardless of UI language.
    private static readonly IReadOnlyList<string> LanguageNames =
        Languages.All
            .SelectMany(language => language.Aliases
                .Prepend(language.NativeName)
                .Append(language.EnglishName)
                .Append(language.CultureName)
                .Append(language.Code)
                .Append(language.InnoName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static readonly IReadOnlyList<SettingsSearchEntry> Entries =
    [
        new("general.language", 0, "SettingsNavGeneral",
            "Language", "LanguageDesc",
            Literals: LanguageNames),
        new("general.restoreSession", 0, "SettingsNavGeneral",
            "TitleRestoreSession", "RestoreSessionDesc"),
        new("general.rememberPage", 0, "SettingsNavGeneral",
            "TitleRememberPage", "RememberPagePositionDesc"),
        new("general.openSavedPage", 0, "SettingsNavGeneral",
            "TitleOpenSavedPage", "OpenSavedPageDesc"),
        new("general.closeBehavior", 0, "SettingsNavGeneral",
            "CloseBehaviorLabel", "CloseBehaviorDesc",
            OptionKeys: ["CloseBehaviorAsk", "CloseBehaviorTray", "CloseBehaviorQuit"]),
        new("general.autoUpdate", 0, "SettingsNavGeneral",
            "TitleAutoUpdate", "AutoUpdateDesc"),
        new("general.showSuite", 0, "SettingsNavGeneral",
            "TitleShowSuiteRecommendations", "ShowSuiteRecommendationsDesc"),
        new("general.welcomeGuide", 0, "SettingsNavGeneral",
            "SettingsWelcomeGuideTitle", "SettingsWelcomeGuideDesc",
            OptionKeys: ["SettingsWelcomeGuideBtn"]),

        new("appearance.theme", 1, "SettingsNavAppearance",
            "Theme", "ThemeDesc",
            OptionKeys: ["ThemeDefault", "ThemeGray", "ThemeLight"]),
        new("appearance.accentTint", 1, "SettingsNavAppearance",
            "AccentTint", "AccentTintDesc",
            OptionKeys: TintOptionKeys),
        new("appearance.accentIntensity", 1, "SettingsNavAppearance",
            "AccentIntensityLabel", "AccentIntensityDesc",
            OptionKeys: ["AccentIntensitySoft", "AccentIntensityMax"]),

        // CacheMbFormat is a localized template ("{0} MB"), not a formatted
        // label; the dialog resolves it through extraTexts with the real sizes
        // so searches like "64 mo" match in every language.
        new("performance.renderCache", 2, "SettingsNavPerformance",
            "RenderCacheBudget", "RenderCacheBudgetDesc",
            OptionKeys: ["CacheMbFormat"],
            Literals: CacheBudgets.Select(mb => mb.ToString(CultureInfo.InvariantCulture)).ToArray()),

        new("system.defaultPdf", 3, "SettingsNavSystem",
            "DefaultPdfApp", "DefaultPdfAppDesc"),
    ];

    /// <summary>
    /// Unicode decomposition, combining-mark removal, invariant lowercasing and
    /// whitespace collapsing. Search compares normalized text only, so accents
    /// and case never decide whether a setting is found.
    /// </summary>
    public static string Normalize(string? value)
    {
        var raw = value ?? string.Empty;
        string decomposed;
        try
        {
            decomposed = raw.Normalize(NormalizationForm.FormD);
        }
        catch (ArgumentException)
        {
            decomposed = raw;
        }

        var builder = new StringBuilder(decomposed.Length);
        var pendingSpace = false;

        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (builder.Length > 0)
                {
                    pendingSpace = true;
                }
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(char.ToLowerInvariant(ch));
        }

        return builder.ToString();
    }

    /// <summary>Whitespace-separated tokens of a normalized query, without duplicates.</summary>
    public static IReadOnlyList<string> Tokenize(string? query)
    {
        var normalized = Normalize(query);
        if (normalized.Length == 0)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var tokens = new List<string>();
        foreach (var token in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (seen.Add(token))
            {
                tokens.Add(token);
            }
        }

        return tokens;
    }

    /// <summary>
    /// Returns the entries visible for the query, preserving the on-screen
    /// order. An empty or whitespace-only query returns every entry.
    /// </summary>
    public static IReadOnlyList<SettingsSearchEntry> Filter(
        string? query,
        Func<string, string> localize,
        Func<SettingsSearchEntry, IEnumerable<string>>? extraTexts = null)
    {
        ArgumentNullException.ThrowIfNull(localize);

        var tokens = Tokenize(query);
        if (tokens.Count == 0)
        {
            return Entries;
        }

        var matches = new List<SettingsSearchEntry>();
        foreach (var entry in Entries)
        {
            var texts = new List<string>
            {
                localize(entry.SectionKey),
                localize(entry.TitleKey),
                localize(entry.DescriptionKey),
            };
            if (entry.OptionKeys is not null)
            {
                foreach (var key in entry.OptionKeys)
                {
                    texts.Add(localize(key));
                }
            }
            if (entry.Literals is not null)
            {
                texts.AddRange(entry.Literals);
            }
            if (extraTexts is not null)
            {
                texts.AddRange(extraTexts(entry));
            }

            var normalized = texts
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(Normalize)
                .Where(text => text.Length > 0)
                .ToList();

            if (Matches(tokens, normalized))
            {
                matches.Add(entry);
            }
        }

        return matches;
    }

    private static bool Matches(IReadOnlyList<string> tokens, IReadOnlyList<string> normalizedTexts)
    {
        foreach (var token in tokens)
        {
            if (!normalizedTexts.Any(text => text.Contains(token, StringComparison.Ordinal)))
            {
                return false;
            }
        }

        return true;
    }
}
