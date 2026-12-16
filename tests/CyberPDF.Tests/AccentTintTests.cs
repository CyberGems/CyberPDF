using System.Drawing;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AccentTintTests
{
    [Fact]
    public void AccentTintsOrderStartsWithCyanAndEndsWithSilver()
    {
        Assert.Equal(8, AccentTints.All.Count);
        Assert.Equal(AccentTints.Cyan, AccentTints.All[0]);
        Assert.Equal(AccentTints.Silver, AccentTints.All[^1]);
        Assert.Equal(
            [
                AccentTints.Cyan,
                AccentTints.Blue,
                AccentTints.Violet,
                AccentTints.Emerald,
                AccentTints.Amber,
                AccentTints.Coral,
                AccentTints.Rose,
                AccentTints.Silver,
            ],
            AccentTints.All);
    }

    [Fact]
    public void NormalizeFallsBackToCyanForInvalidOrLegacyInputs()
    {
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize(null));
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize(""));
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize("teal"));
        Assert.Equal(AccentTints.Coral, AccentTints.Normalize("CORAL"));
        Assert.Equal(AccentTints.Silver, AccentTints.Normalize(" silver "));
    }

    [Fact]
    public void SettingsStoreRoundTripsAccentTintAndSanitizesUnknownValues()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cyberpdf-tints-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "settings.json");
            var store = new SettingsStore(file);

            var defaults = store.Load();
            Assert.Equal(AccentTints.Cyan, defaults.AccentTint);

            defaults.Theme = AppTheme.Gray;
            defaults.AccentTint = AccentTints.Silver;
            store.Save(defaults);

            var reloaded = store.Load();
            Assert.Equal(AppTheme.Gray, reloaded.Theme);
            Assert.Equal(AccentTints.Silver, reloaded.AccentTint);

            reloaded.AccentTint = "unknown-tint";
            store.Save(reloaded);
            var sanitized = store.Load();
            Assert.Equal(AccentTints.Cyan, sanitized.AccentTint);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
                // Best-effort cleanup of temp test directory.
            }
        }
    }

    [Fact]
    public void AllSixLocalesProvideLabelsForEveryTint()
    {
        foreach (var lang in Languages.All)
        {
            foreach (var tintId in AccentTints.All)
            {
                var key = AccentTints.LabelKey(tintId);
                var label = Strings.Get(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(label), $"{lang.Code} missing {key}");
                Assert.NotEqual(key, label);
            }

            Assert.NotEqual("AccentTint", Strings.Get("AccentTint", lang));
            Assert.NotEqual("OnboardingTintLabel", Strings.Get("OnboardingTintLabel", lang));
        }
    }

    [Fact]
    public void ThemeApplyPreservesTintAcrossAllThemesIncludingGrayAndLocksBrandAccent()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(AppTheme.Default, AccentTints.Coral);
            Assert.Equal(AccentTints.Coral, Theme.CurrentTint);
            var brandDefault = Theme.BrandAccent;
            Assert.Equal(Theme.AccentOf(AppTheme.Default, AccentTints.Cyan), brandDefault);
            Assert.NotEqual(Theme.Accent, brandDefault);

            // Switching to Gray without an explicit tint preserves Coral and applies Coral rather than monochrome.
            Theme.Apply(AppTheme.Gray);
            Assert.Equal(AppTheme.Gray, Theme.CurrentTheme);
            Assert.Equal(AccentTints.Coral, Theme.CurrentTint);
            Assert.Equal(Theme.AccentOf(AppTheme.Gray, AccentTints.Coral), Theme.Accent);
            Assert.NotEqual(Theme.AccentOf(AppTheme.Gray, AccentTints.Silver), Theme.Accent);
            Assert.Equal(Theme.AccentOf(AppTheme.Gray, AccentTints.Cyan), Theme.BrandAccent);

            // Switching to Light preserves Coral and keeps brand cyan locked.
            Theme.Apply(AppTheme.Light);
            Assert.Equal(AppTheme.Light, Theme.CurrentTheme);
            Assert.Equal(AccentTints.Coral, Theme.CurrentTint);
            Assert.Equal(Theme.AccentOf(AppTheme.Light, AccentTints.Coral), Theme.Accent);
            Assert.Equal(Theme.AccentOf(AppTheme.Light, AccentTints.Cyan), Theme.BrandAccent);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Fact]
    public void AllEightTintsClearWcagAaOnAllThemesAndSurfaces()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
            {
                foreach (var tintId in AccentTints.All)
                {
                    Theme.Apply(theme, tintId);
                    var surfaces = new[] { Theme.Bg, Theme.Surface, Theme.SurfaceAlt, Theme.TraySurface };
                    foreach (var surface in surfaces)
                    {
                        var ratio = ContrastRatio(Theme.Accent, surface);
                        Assert.True(
                            ratio >= 4.5,
                            $"Contrast {ratio:F2} < 4.5 for {theme}/{tintId} accent #{Theme.Accent.R:X2}{Theme.Accent.G:X2}{Theme.Accent.B:X2} vs surface #{surface.R:X2}{surface.G:X2}{surface.B:X2}");
                    }

                    var badgeRatio = ContrastRatio(Theme.AccentText, Theme.Accent);
                    Assert.True(
                        badgeRatio >= 4.5,
                        $"Badge contrast {badgeRatio:F2} < 4.5 for {theme}/{tintId} text vs accent");
                }
            }
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
