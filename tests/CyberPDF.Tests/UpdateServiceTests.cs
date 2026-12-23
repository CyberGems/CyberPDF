using System.Text.Json;
using CyberPDF.Common.I18n;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using Xunit;

namespace CyberPDF.Tests;

public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("v1.2.3", "1.2.3")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("V2.0.0", "2.0.0")]
    public void TryParseReleaseTag_AcceptsSuiteTags(string tag, string expected)
    {
        Assert.True(UpdateService.TryParseReleaseTag(tag, out var version));
        Assert.Equal(expected, version!.ToString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("release")]
    [InlineData(null)]
    public void TryParseReleaseTag_RejectsUncomparableTags(string? tag)
    {
        Assert.False(UpdateService.TryParseReleaseTag(tag, out _));
    }

    [Fact]
    public void SelectAsset_PrefersInstallerForInstalledBuilds()
    {
        var assets = new[]
        {
            new UpdateAsset("CyberPDF-v1.0.0-Portable-win-x64.zip", "https://example.test/portable.zip", null),
            new UpdateAsset("CyberPDF-Setup-1.0.0.exe", "https://example.test/setup.exe", "abc"),
        };

        var selected = UpdateService.SelectAsset(assets, portable: false);

        Assert.NotNull(selected);
        Assert.Equal("CyberPDF-Setup-1.0.0.exe", selected!.Name);
        Assert.Equal("abc", selected.Sha256);
    }

    [Fact]
    public void SelectAsset_PrefersPortableZipForPortableBuilds()
    {
        var assets = new[]
        {
            new UpdateAsset("CyberPDF-Setup-1.0.0.exe", "https://example.test/setup.exe", null),
            new UpdateAsset("CyberPDF-v1.0.0-Portable-win-x64.zip", "https://example.test/portable.zip", "def"),
        };

        var selected = UpdateService.SelectAsset(assets, portable: true);

        Assert.NotNull(selected);
        Assert.Equal("CyberPDF-v1.0.0-Portable-win-x64.zip", selected!.Name);
    }

    [Fact]
    public void SelectAsset_FallsBackToPortableWhenNoInstallerExists()
    {
        var assets = new[]
        {
            new UpdateAsset("CyberPDF-v1.0.0-Portable-win-x64.zip", "https://example.test/portable.zip", null),
        };

        var selected = UpdateService.SelectAsset(assets, portable: false);

        Assert.NotNull(selected);
        Assert.Equal("CyberPDF-v1.0.0-Portable-win-x64.zip", selected!.Name);
    }

    [Fact]
    public void NoticeWindow_RendersAvailableDownloadingAndReadyStates()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new UpdateNoticeWindow();
                window.CreateControl();
                var update = new UpdateCheckResult(
                    new Version(0, 3, 1),
                    new Version(0, 4, 0),
                    "0.4.0",
                    "https://github.com/CyberGems/CyberPDF/releases/tag/v0.4.0",
                    "https://github.com/CyberGems/CyberPDF/releases/download/v0.4.0/CyberPDF-Setup-0.4.0.exe",
                    "CyberPDF-Setup-0.4.0.exe",
                    null,
                    "What's new",
                    DateTimeOffset.UtcNow,
                    false,
                    UpdateCheckStatus.Available);

                window.Render(update, UpdateNoticePhase.Available, default, false, null);
                window.Render(update, UpdateNoticePhase.Downloading, new UpdateDownloadProgress(50, 100), false, null);
                window.Render(update, UpdateNoticePhase.Ready, new UpdateDownloadProgress(100, 100), false, null);
                window.Render(update, UpdateNoticePhase.Error, default, false, "Download failed.");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public void NoticeWindow_RefreshLanguageReappliesCatalogText()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = Strings.Current;
            try
            {
                using var window = new UpdateNoticeWindow();
                window.CreateControl();
                var update = new UpdateCheckResult(
                    new Version(0, 3, 1),
                    new Version(0, 4, 0),
                    "0.4.0",
                    "https://github.com/CyberGems/CyberPDF/releases/tag/v0.4.0",
                    "https://github.com/CyberGems/CyberPDF/releases/download/v0.4.0/CyberPDF-Setup-0.4.0.exe",
                    "CyberPDF-Setup-0.4.0.exe",
                    null,
                    "What's new",
                    DateTimeOffset.UtcNow,
                    false,
                    UpdateCheckStatus.Available);
                window.Render(update, UpdateNoticePhase.Available, default, false, null);

                Strings.Current = Languages.Spanish;
                window.RefreshLanguage();
                window.Render(update, UpdateNoticePhase.Available, default, false, null);

                Assert.Equal("CyberPDF · " + Strings.Get("UpdateAvailableHeadline"), window.Text);
                var text = window.LocalizedTextForTest;
                Assert.Equal(Strings.Get("UpdateWhatsNew"), text.NotesTitle);
                Assert.Equal(Strings.Get("UpdateAvailableHint"), text.Status);
                Assert.Equal(Strings.Get("UpdateDownload"), text.Primary);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Strings.Current = previous;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public void NoticeWindow_IdentifiesCyberPDFInTitleAndHeaderWordmark()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = Strings.Current;
            try
            {
                using var window = new UpdateNoticeWindow();
                window.CreateControl();
                Assert.Equal("CyberPDF", window.WordmarkAccessibleNameForTest);
                foreach (var language in Languages.All)
                {
                    Strings.Current = language;
                    window.RefreshLanguage();
                    Assert.Equal("CyberPDF · " + Strings.Get("UpdateAvailableHeadline"), window.Text);
                    Assert.Equal("CyberPDF", window.WordmarkAccessibleNameForTest);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Strings.Current = previous;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
    }

    [Fact]
    public void ReadAssets_KeepsDigestAndSkipsIncompleteEntries()
    {
        using var document = JsonDocument.Parse(
            """
            {
              "assets": [
                {
                  "name": "CyberPDF-Setup-1.0.0.exe",
                  "browser_download_url": "https://example.test/setup.exe",
                  "digest": "sha256:0123456789abcdef"
                },
                {
                  "name": "no-url.exe"
                }
              ]
            }
            """);

        var assets = UpdateService.ReadAssets(document.RootElement);

        var asset = Assert.Single(assets);
        Assert.Equal("CyberPDF-Setup-1.0.0.exe", asset.Name);
        Assert.Equal("0123456789abcdef", asset.Sha256);
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0123456789abcdef", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdeg", false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef ", false)]
    public void IsValidSha256Hex_AcceptsOnlySixtyFourHexDigits(string? value, bool expected)
    {
        Assert.Equal(expected, UpdateService.IsValidSha256Hex(value));
    }

    [Fact]
    public void ReadAssets_KeepsShortDigestRawSoTheCheckCanRejectIt()
    {
        // A digest that is present but not a full SHA-256 must not be treated
        // as verified: the download path rejects it and the check reports the
        // package as unavailable. This pins the raw value through ReadAssets.
        using var document = JsonDocument.Parse("""
            {
              "assets": [
                {
                  "name": "CyberPDF-Setup-1.0.0.exe",
                  "browser_download_url": "https://github.com/CyberGems/CyberPDF/releases/download/v1.0.0/CyberPDF-Setup-1.0.0.exe",
                  "digest": "sha256:0123456789abcdef"
                }
              ]
            }
            """);

        var asset = Assert.Single(UpdateService.ReadAssets(document.RootElement));

        Assert.Equal("0123456789abcdef", asset.Sha256);
        Assert.False(UpdateService.IsValidSha256Hex(asset.Sha256));
    }

    [Fact]
    public void ReleaseNotes_ExtractsEnglishHighlightsAndDropsDownloadNoise()
    {
        const string body = """
            ## CyberPDF v1.0.0: Release Notes

            ### What's new in this release

            Stability release with a faster first paint.

            - Faster first paint and lower memory use.
            - Fixed text selection across pages.

            <details>
            <summary>Ver notas de la versión en Español</summary>

            ### Novedades de esta versión

            - Primera pintura más rápida.
            - Selección de texto corregida.

            </details>

            ### Before you install

            - This release is not code-signed.

            ### Downloads & Packages

            | File | Description |
            | :--- | :--- |

            ### VirusTotal and SHA256

            0123456789abcdef
            """;

        var notes = ReleaseNotes.Highlights(body, Lang.English);

        Assert.Contains(notes, note => note.Contains("Faster first paint", StringComparison.Ordinal));
        Assert.Contains(notes, note => note.Contains("text selection", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, note => note.Contains("code-signed", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, note => note.Contains("VirusTotal", StringComparison.Ordinal));
    }

    [Fact]
    public void ReleaseNotes_PrefersSpanishDetailsWhenRequested()
    {
        const string body = """
            ### What's new in this release

            - English highlight.

            <details>
            <summary>Ver notas de la versión en Español</summary>

            ### Novedades de esta versión

            - Primera pintura más rápida.
            - Selección de texto corregida.

            </details>
            """;

        var notes = ReleaseNotes.Highlights(body, Lang.Spanish);

        Assert.Contains(notes, note => note.Contains("Primera pintura", StringComparison.Ordinal));
        Assert.DoesNotContain(notes, note => note.Contains("English highlight", StringComparison.Ordinal));
    }

    [Fact]
    public void ReleaseNotes_KeepsEveryHighlightInsteadOfCuttingTheList()
    {
        const string body = """
            ### What's new in this release

            - First highlight.
            - Second highlight.
            - Third highlight.
            - Fourth highlight.
            - Fifth highlight.
            - Sixth highlight.
            """;

        var notes = ReleaseNotes.Highlights(body, Lang.English);

        Assert.Equal(
            [
                "First highlight.",
                "Second highlight.",
                "Third highlight.",
                "Fourth highlight.",
                "Fifth highlight.",
                "Sixth highlight.",
            ],
            notes);
    }
}
