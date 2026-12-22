using System.Text.RegularExpressions;
using CyberPDF.Common.I18n;
using Xunit;

namespace CyberPDF.Tests;

public sealed partial class OnboardingCopyTests
{
    [GeneratedRegex(@"\b(?:inline|notes?|notas?|notiz(?:en)?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsupportedNoteWording();

    [Fact]
    public void OnboardingCopy_DoesNotPromiseUnsupportedNotes()
    {
        // CyberPDF stores highlights and personal bookmarks in annotations.json
        // and never writes annotations into the source PDF. Guard every
        // onboarding key in every shipped catalog so a stale claim cannot return
        // in one translation while the others stay correct.
        var onboardingKeys = Strings.Keys
            .Where(key => key.StartsWith("Onboarding", StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(onboardingKeys);

        foreach (var language in Languages.All)
        {
            foreach (var key in onboardingKeys)
            {
                var text = Strings.Get(key, language) ?? string.Empty;
                Assert.False(string.IsNullOrWhiteSpace(text), $"{language.Code} missing '{key}'.");
                Assert.False(
                    UnsupportedNoteWording().IsMatch(text),
                    $"{language.EnglishName} ({language.Code}) '{key}' promises note behavior that CyberPDF does not implement: {text}");
            }
        }
    }

    [Fact]
    public void AnnotationTip_DescribesHighlightsAndBookmarksInEveryLocale()
    {
        var highlightTerms = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["en"] = "highlight",
            ["es"] = "resalt",
            ["de"] = "markier",
            ["fr"] = "surlign",
            ["it"] = "evidenz",
            ["pt-BR"] = "destac",
        };
        var bookmarkTerms = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["en"] = "bookmark",
            ["es"] = "marcador",
            ["de"] = "lesezeichen",
            ["fr"] = "signet",
            ["it"] = "segnalibr",
            ["pt-BR"] = "favorit",
        };

        foreach (var language in Languages.All)
        {
            Assert.True(highlightTerms.ContainsKey(language.Code), $"No highlight term configured for {language.Code}.");
            Assert.True(bookmarkTerms.ContainsKey(language.Code), $"No bookmark term configured for {language.Code}.");

            var title = Strings.Get("OnboardingTipAnnotateTitle", language) ?? string.Empty;
            var description = Strings.Get("OnboardingTipAnnotateDesc", language) ?? string.Empty;
            Assert.False(string.IsNullOrWhiteSpace(title), $"{language.Code} missing onboarding annotation title.");
            Assert.False(string.IsNullOrWhiteSpace(description), $"{language.Code} missing onboarding annotation description.");

            Assert.Contains(bookmarkTerms[language.Code], title.ToLowerInvariant());
            Assert.Contains(highlightTerms[language.Code], description.ToLowerInvariant());
            Assert.Contains(bookmarkTerms[language.Code], description.ToLowerInvariant());
        }
    }
}
