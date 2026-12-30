using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SettingsStoreSanitizeTests : IDisposable
{
    private readonly string _directory;
    private readonly string _file;

    public SettingsStoreSanitizeTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "cyberpdf-sanitize-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _file = Path.Combine(_directory, "settings.json");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void SaveSanitizesACopyWithoutMutatingTheCaller()
    {
        var store = new SettingsStore(_file);
        var settings = new AppSettings
        {
            Theme = (AppTheme)99,
            Language = "Deutsch",
            WindowWidth = 0,
            WindowHeight = -10,
            WindowX = -1811,
            RecentFiles = { "", "  ", @"C:\docs\a.pdf", null! },
        };
        settings.ViewStates[@"C:\docs\a.pdf"] = new DocumentViewState
        {
            Page = -4,
            Zoom = float.NaN,
            Rotation = 45,
            SidePanelTab = 9,
        };
        settings.ViewStates[" "] = new DocumentViewState();

        store.Save(settings);

        // Caller object keeps its values; Save never mutates its argument.
        Assert.Equal((AppTheme)99, settings.Theme);
        Assert.Equal("Deutsch", settings.Language);
        Assert.Equal(float.NaN, settings.ViewStates[@"C:\docs\a.pdf"].Zoom);

        var loaded = store.Load();
        Assert.Equal(AppTheme.Default, loaded.Theme);
        Assert.Equal("de", loaded.Language);
        Assert.Null(loaded.WindowWidth);
        Assert.Null(loaded.WindowHeight);
        Assert.Equal(-1811, loaded.WindowX);
        Assert.Equal([@"C:\docs\a.pdf"], loaded.RecentFiles);
        var state = loaded.ViewStates[@"C:\docs\a.pdf"];
        Assert.Equal(0, state.Page);
        Assert.Equal(1f, state.Zoom);
        Assert.Equal(0, state.Rotation);
        Assert.Equal(0, state.SidePanelTab);
        Assert.False(loaded.ViewStates.ContainsKey(" "));
    }

    [Fact]
    public void LoadClearsUnknownLanguageAndFixesSessionLists()
    {
        File.WriteAllText(_file, """
            {
              "Language": "klingon",
              "RecentFiles": ["C:\\docs\\a.pdf", "", null],
              "SessionDocuments": [null, " ", "C:\\docs\\b.pdf", "C:\\docs\\b.pdf"],
              "WindowWidth": 999999999,
              "WindowX": 5000000
            }
            """);

        var loaded = new SettingsStore(_file).Load();

        Assert.Null(loaded.Language);
        Assert.Equal(["C:\\docs\\a.pdf"], loaded.RecentFiles);
        Assert.Equal(["C:\\docs\\b.pdf"], loaded.SessionDocuments);
        Assert.Null(loaded.WindowWidth);
        Assert.Null(loaded.WindowX);
    }
}
