using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SettingsSearchAliasTests
{
    private static List<string> EnglishIds(string query) =>
        SettingsSearch.Filter(query, key => Strings.Get(key, Languages.English) ?? key)
            .Select(entry => entry.Id)
            .ToList();

    [Theory]
    [InlineData("english")]
    [InlineData("en-US")]
    [InlineData("pt")]
    [InlineData("german")]
    [InlineData("de-DE")]
    public void LanguageSearchMatchesEnglishNamesCulturesAndAliases(string query)
    {
        Assert.Contains("general.language", EnglishIds(query));
    }
}
