using System.Globalization;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SettingsSearchTests
{
    private static readonly int[] CacheSizes = [64, 128, 256, 512];

    private static Func<string, string> Localizer(Lang language) => key => Strings.Get(key, language) ?? key;

    private static List<string> EnglishIds(string query) =>
        SettingsSearch.Filter(query, Localizer(Languages.English)).Select(entry => entry.Id).ToList();

    [Fact]
    public void NormalizeFoldsAccentsCaseAndWhitespace()
    {
        Assert.Equal("configuracion auto", SettingsSearch.Normalize("  Configuración   AUTO  "));
        Assert.Equal("espanol", SettingsSearch.Normalize("Español"));
        Assert.Equal("einstellungen suchen", SettingsSearch.Normalize(" EINSTELLUNGEN\tSUCHEN "));
        Assert.Equal(string.Empty, SettingsSearch.Normalize(null));
        Assert.Equal(string.Empty, SettingsSearch.Normalize("   \t\r\n "));
    }

    [Fact]
    public void TokenizeRemovesDuplicatesAndHandlesWhitespaceOnlyInput()
    {
        Assert.Equal(["tema", "idioma"], SettingsSearch.Tokenize("  Tema   tema  Idioma "));
        Assert.Empty(SettingsSearch.Tokenize("   \t "));
        Assert.Empty(SettingsSearch.Tokenize(null));
    }

    [Fact]
    public void FilterMatchesTitleDescriptionAndSectionText()
    {
        var byTitle = EnglishIds("restore session");
        Assert.Contains("general.restoreSession", byTitle);

        var bySavePage = EnglishIds("save page");
        Assert.Contains("general.openSavedPage", bySavePage);

        var byDescription = EnglishIds("render cache");
        Assert.Contains("performance.renderCache", byDescription);

        var bySection = EnglishIds("appearance");
        Assert.Contains("appearance.theme", bySection);
        Assert.Contains("appearance.accentTint", bySection);
        Assert.Contains("appearance.accentIntensity", bySection);
        Assert.DoesNotContain("general.language", bySection);
        Assert.DoesNotContain("performance.renderCache", bySection);

        var byGeneral = EnglishIds("general");
        Assert.Contains("general.language", byGeneral);
    }

    [Fact]
    public void FilterMatchesOptionLabelsIncludingFormattedCacheAndLanguageNames()
    {
        Assert.Contains("general.closeBehavior", EnglishIds("ask every time"));
        Assert.Contains("appearance.theme", EnglishIds("light"));
        Assert.Contains("appearance.accentTint", EnglishIds("silver"));
        Assert.Contains("appearance.accentIntensity", EnglishIds("soft"));
        Assert.Contains("general.language", EnglishIds("espanol"));
        Assert.Contains("general.language", EnglishIds("portugues"));
        Assert.Contains("performance.renderCache", SettingsSearch.Filter(
            "64 mo",
            Localizer(Languages.French),
            entry => entry.Id == "performance.renderCache"
                ? CacheFormatted(Languages.French)
                : Array.Empty<string>()).Select(entry => entry.Id));
    }

    private static IEnumerable<string> CacheFormatted(Lang language) =>
        CacheSizes.Select(mb => (Strings.Get("CacheMbFormat", language) ?? "{0} MB")
            .Replace("{0}", mb.ToString(CultureInfo.InvariantCulture)));

    [Fact]
    public void FilterFoldsAccentsAndCaseInSpanish()
    {
        var matches = SettingsSearch.Filter("SESION", Localizer(Languages.Spanish))
            .Select(entry => entry.Id)
            .ToList();
        Assert.Contains("general.restoreSession", matches);

        var languageMatches = SettingsSearch.Filter("IDIOMA", Localizer(Languages.Spanish))
            .Select(entry => entry.Id)
            .ToList();
        Assert.Contains("general.language", languageMatches);

        var savePageMatches = SettingsSearch.Filter("guardar pagina", Localizer(Languages.Spanish))
            .Select(entry => entry.Id)
            .ToList();
        Assert.Contains("general.openSavedPage", savePageMatches);
    }

    [Fact]
    public void MultiTokenQueryRequiresEveryTokenOnTheSameEntry()
    {
        Assert.Contains("general.closeBehavior", EnglishIds("tray quit"));
        Assert.DoesNotContain("general.restoreSession", EnglishIds("restore theme"));
        Assert.Empty(EnglishIds("restore theme"));
    }

    [Fact]
    public void DuplicateTokensDoNotChangeResults()
    {
        Assert.Equal(EnglishIds("theme"), EnglishIds("theme theme THEME"));
    }

    [Fact]
    public void EmptyWhitespaceAndNoMatchQueriesBehaveAsSpecified()
    {
        var allIds = SettingsSearch.Entries.Select(entry => entry.Id).ToList();
        Assert.Equal(allIds, SettingsSearch.Filter(null, Localizer(Languages.English)).Select(entry => entry.Id));
        Assert.Equal(allIds, SettingsSearch.Filter("   ", Localizer(Languages.English)).Select(entry => entry.Id));
        Assert.Empty(EnglishIds("zzzznotasetting"));
    }

    [Fact]
    public void ExtraTextsParticipateInMatching()
    {
        var matches = SettingsSearch.Filter(
            "alpha",
            Localizer(Languages.English),
            entry => entry.Id == "system.defaultPdf" ? ["alpha"] : [])
            .Select(entry => entry.Id)
            .ToList();
        Assert.Equal(["system.defaultPdf"], matches);
    }

    [Fact]
    public void EveryRegistryKeyExistsInEveryShippedCatalog()
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in SettingsSearch.Entries)
        {
            Assert.True(ids.Add(entry.Id), $"duplicate entry id {entry.Id}");
            Assert.InRange(entry.Section, 0, 3);

            var keys = new List<string> { entry.SectionKey, entry.TitleKey, entry.DescriptionKey };
            if (entry.OptionKeys is not null)
            {
                keys.AddRange(entry.OptionKeys);
            }

            foreach (var language in Languages.All)
            {
                foreach (var key in keys)
                {
                    var value = Strings.Get(key, language);
                    Assert.False(string.IsNullOrWhiteSpace(value), $"{language.Code} missing {key}");
                    Assert.DoesNotContain("{" + key + "}", value);
                }
            }
        }

        var languageEntry = SettingsSearch.Entries.Single(entry => entry.Id == "general.language");
        Assert.NotNull(languageEntry.Literals);
        foreach (var language in Languages.All)
        {
            Assert.Contains(language.NativeName, languageEntry.Literals!);
        }
    }
}
