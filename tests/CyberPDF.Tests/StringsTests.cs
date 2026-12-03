using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class StringsTests
{
    [Fact]
    public void EveryCatalogHasEveryKeyWithText()
    {
        // The walk covers every shipped language, not just the reference one:
        // a key that exists in English and not in German must fail here.
        Assert.Empty(Strings.LoadProblems);
        Assert.NotEmpty(Strings.Keys);

        foreach (var language in Languages.All)
        {
            foreach (var key in Strings.Keys)
            {
                var text = Strings.Get(key, language);

                Assert.False(
                    string.IsNullOrWhiteSpace(text),
                    $"{language.EnglishName} ({language.Code}) text missing for '{key}'.");
                Assert.DoesNotContain("{" + key + "}", text);
            }
        }
    }

    [Fact]
    public void PlaceholdersMatchBetweenLanguages()
    {
        // A translation that drops {0} would silently lose data at runtime.
        var reference = Languages.Default;
        foreach (var key in Strings.Keys)
        {
            var expected = Placeholders(Strings.Get(key, reference));
            foreach (var language in Languages.All)
            {
                var actual = Placeholders(Strings.Get(key, language));

                Assert.True(
                    expected.SequenceEqual(actual),
                    $"'{key}' placeholders differ in {language.Code}: [{string.Join(", ", expected)}] vs [{string.Join(", ", actual)}].");
            }
        }
    }

    [Fact]
    public void EveryLanguageResolvesFromItsCodeNameAndNativeName()
    {
        foreach (var language in Languages.All)
        {
            Assert.Same(language, Languages.Find(language.Code));
            Assert.Same(language, Languages.Find(language.EnglishName));
            Assert.Same(language, Languages.Find(language.NativeName));
            Assert.Same(language, Languages.Find(language.Code.ToUpperInvariant()));
        }
    }

    [Fact]
    public void UnknownLanguageFallsBackThroughTheOperatingSystem()
    {
        Assert.Null(Languages.Find("klingon"));
        Assert.Null(Languages.Find(""));
        // An OS language that the suite does not ship falls back to English.
        Assert.Same(Languages.English, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("ja-JP")));

        // A stored value that no longer resolves follows the current UI culture.
        var settings = new AppSettings { Language = "klingon" };
        Assert.Same(
            Languages.FromCulture(System.Globalization.CultureInfo.CurrentUICulture),
            SettingsStore.ResolveLanguage(settings));
    }

    [Fact]
    public void OsLanguageIsResolvedThroughTheRegistry()
    {
        Assert.Same(Languages.German, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("de-DE")));
        Assert.Same(Languages.French, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("fr-FR")));
        Assert.Same(Languages.Italian, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("it-IT")));
        Assert.Same(Languages.PortugueseBrazil, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("pt-BR")));
        Assert.Same(Languages.Spanish, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("es-ES")));
        Assert.Same(Languages.English, Languages.FromCulture(System.Globalization.CultureInfo.GetCultureInfo("en-US")));
    }

    [Fact]
    public void ChangingTheLanguageSwitchesTheWholeCatalog()
    {
        try
        {
            Strings.Current = Languages.German;
            Assert.Equal("Seite 3 von 10", Strings.Format("PageOf", 3, 10));

            Strings.Current = Languages.French;
            Assert.Equal("Page 3 sur 10", Strings.Format("PageOf", 3, 10));

            Strings.Current = Languages.Italian;
            Assert.Equal("Pagina 3 di 10", Strings.Format("PageOf", 3, 10));

            Strings.Current = Languages.PortugueseBrazil;
            Assert.Equal("Página 3 de 10", Strings.Format("PageOf", 3, 10));
        }
        finally
        {
            Strings.Current = Languages.English;
        }
    }

    [Fact]
    public void CopiedCharactersHasASingularForm()
    {
        try
        {
            Strings.Current = Languages.English;
            Assert.Equal("Copied 1 character.", Strings.Format("CopiedCharactersOne", 1));
            Assert.Equal("Copied 12 characters.", Strings.Format("CopiedCharacters", 12));

            Strings.Current = Languages.Spanish;
            Assert.Equal("Se copió 1 carácter.", Strings.Format("CopiedCharactersOne", 1));
            Assert.Equal("Se copiaron 12 caracteres.", Strings.Format("CopiedCharacters", 12));
        }
        finally
        {
            Strings.Current = Languages.English;
        }
    }

    [Fact]
    public void SeeAllRecents_KeepsCountInBothLanguages()
    {
        try
        {
            Strings.Current = Languages.English;
            var en = Strings.Format("TraySeeAllRecents", 5);
            Strings.Current = Languages.Spanish;
            var es = Strings.Format("TraySeeAllRecents", 5);

            Assert.Contains("See all", en);
            Assert.Contains("Ver todos", es);
            Assert.Contains("5", en);
            Assert.Contains("5", es);
        }
        finally
        {
            Strings.Current = Languages.English;
        }
    }

    [Fact]
    public void UpdateVersionBadges_AreBilingual()
    {
        try
        {
            Strings.Current = Languages.English;
            var installedEn = Strings.Format("InstalledVersion", "1.2.3");
            var availableEn = Strings.Format("AvailableVersion", "1.2.4");

            Strings.Current = Languages.Spanish;
            var installedEs = Strings.Format("InstalledVersion", "1.2.3");
            var availableEs = Strings.Format("AvailableVersion", "1.2.4");

            Assert.Contains("Installed version 1.2.3", installedEn);
            Assert.Contains("Available version 1.2.4", availableEn);
            Assert.Contains("Versión instalada 1.2.3", installedEs);
            Assert.Contains("Versión disponible 1.2.4", availableEs);
        }
        finally
        {
            Strings.Current = Languages.English;
        }
    }

    [Fact]
    public void UnknownKeyIsVisibleInsteadOfEmpty()
    {
        var text = Strings.Get("ThisKeyDoesNotExist");
        Assert.Equal("{ThisKeyDoesNotExist}", text);
    }

    [Fact]
    public void FormatSubstitutesArguments()
    {
        try
        {
            Strings.Current = Languages.English;
            Assert.Equal("Page 3 of 10", Strings.Format("PageOf", 3, 10));
            Strings.Current = Languages.Spanish;
            Assert.Equal("Página 3 de 10", Strings.Format("PageOf", 3, 10));
        }
        finally
        {
            Strings.Current = Languages.English;
        }
    }

    private static List<int> Placeholders(string? text)
    {
        var results = new List<int>();
        if (text is null)
        {
            return results;
        }
        for (var i = 0; i < text.Length - 2; i++)
        {
            if (text[i] == '{' && char.IsDigit(text[i + 1]) && text[i + 2] == '}')
            {
                results.Add(text[i + 1] - '0');
            }
        }
        return results;
    }
}
