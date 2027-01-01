using System.Drawing;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AccentTintTests
{
    [Fact]
    public void AccentTintsOrderMatchesTheCanonicalSuiteOrder()
    {
        Assert.Equal(10, AccentTints.All.Count);
        Assert.Equal(AccentTints.Cyan, AccentTints.All[0]);
        Assert.Equal(AccentTints.Silver, AccentTints.All[^1]);
        Assert.Equal(
            [
                AccentTints.Cyan,
                AccentTints.Blue,
                AccentTints.Violet,
                AccentTints.Pink,
                AccentTints.Rose,
                AccentTints.Red,
                AccentTints.Coral,
                AccentTints.Amber,
                AccentTints.Green,
                AccentTints.Silver,
            ],
            AccentTints.All);
    }

    [Fact]
    public void NormalizeFallsBackToCyanForInvalidInputAndMapsLegacyEmeraldToGreen()
    {
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize(null));
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize(""));
        Assert.Equal(AccentTints.Cyan, AccentTints.Normalize("teal"));
        Assert.Equal(AccentTints.Coral, AccentTints.Normalize("CORAL"));
        Assert.Equal(AccentTints.Silver, AccentTints.Normalize(" silver "));
        Assert.Equal(AccentTints.Pink, AccentTints.Normalize("PINK"));
        Assert.Equal(AccentTints.Red, AccentTints.Normalize(" red "));
        Assert.Equal(AccentTints.Green, AccentTints.Normalize("emerald"));
        Assert.Equal(AccentTints.Green, AccentTints.Normalize("EMERALD"));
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
            Assert.NotEqual("AccentTintDesc", Strings.Get("AccentTintDesc", lang));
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
    public void AllTenTintsClearWcagAaOnAllThemesAndSurfaces()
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

    [Fact]
    public void EveryPairOfTintsIsVisiblyDifferentOnEveryTheme()
    {
        foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
        {
            for (var i = 0; i < AccentTints.All.Count; i++)
            {
                for (var j = i + 1; j < AccentTints.All.Count; j++)
                {
                    var first = AccentTints.All[i];
                    var second = AccentTints.All[j];
                    var distance = DeltaE76(
                        Theme.AccentOf(theme, first),
                        Theme.AccentOf(theme, second));
                    Assert.True(
                        distance >= 20,
                        $"{first} and {second} on {theme} are only {distance:F1} apart in Lab");
                }
            }
        }
    }

    [Fact]
    public void ChromaticTintsStaySaturatedOnEveryTheme()
    {
        foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
        {
            foreach (var tintId in AccentTints.All)
            {
                if (tintId == AccentTints.Silver)
                {
                    continue;
                }
                var saturation = Saturation(Theme.AccentOf(theme, tintId));
                Assert.True(
                    saturation >= 0.35,
                    $"{tintId} on {theme} has saturation {saturation:P0}, below 35%");
            }
        }
    }

    [Fact]
    public void NormalizeIntensitySnapsAndClampsToFivePointSteps()
    {
        Assert.Equal(100, AccentTints.NormalizeIntensity(100));
        Assert.Equal(100, AccentTints.NormalizeIntensity(148));
        Assert.Equal(0, AccentTints.NormalizeIntensity(-20));
        Assert.Equal(0, AccentTints.NormalizeIntensity(2));
        Assert.Equal(5, AccentTints.NormalizeIntensity(3));
        Assert.Equal(60, AccentTints.NormalizeIntensity(62));
        Assert.Equal(65, AccentTints.NormalizeIntensity(63));
    }

    [Fact]
    public void SettingsStoreRoundTripsColorIntensityAndSanitizesToSteps()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cyberpdf-intensity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var file = Path.Combine(dir, "settings.json");
            var store = new SettingsStore(file);

            var defaults = store.Load();
            Assert.Equal(AccentTints.DefaultIntensity, defaults.ColorIntensity);

            defaults.ColorIntensity = 63;
            store.Save(defaults);
            Assert.Contains("colorIntensity", File.ReadAllText(file));
            var reloaded = store.Load();
            Assert.Equal(65, reloaded.ColorIntensity);

            reloaded.ColorIntensity = 7;
            store.Save(reloaded);
            Assert.Equal(5, store.Load().ColorIntensity);

            reloaded.ColorIntensity = 148;
            store.Save(reloaded);
            Assert.Equal(100, store.Load().ColorIntensity);

            reloaded.ColorIntensity = -3;
            store.Save(reloaded);
            Assert.Equal(0, store.Load().ColorIntensity);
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
    public void AllSixLocalesProvideAccentIntensityCopy()
    {
        foreach (var lang in Languages.All)
        {
            foreach (var key in new[] { "AccentIntensityLabel", "AccentIntensityDesc", "AccentIntensitySoft", "AccentIntensityMax" })
            {
                var label = Strings.Get(key, lang);
                Assert.False(string.IsNullOrWhiteSpace(label), $"{lang.Code} missing {key}");
                Assert.NotEqual(key, label);
            }
        }
    }

    [Fact]
    public void ThemeIntensityMutesAccentWhilePreservingLuminanceContrastAndSurfaces()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        var prevIntensity = Theme.CurrentIntensity;
        try
        {
            foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
            {
                foreach (var tintId in AccentTints.All)
                {
                    Theme.Apply(theme, tintId, 100);
                    var baseAccent = Theme.Accent;
                    var baseSaturation = Saturation(baseAccent);
                    var baseLuminance = RelativeLuminance(baseAccent);
                    var surfaces = new[] { Theme.Bg, Theme.Surface, Theme.SurfaceAlt, Theme.TraySurface };
                    var surfaceColors = surfaces.Select(color => color.ToArgb()).ToArray();
                    var semanticColors = new[]
                    {
                        Theme.Border, Theme.BorderStrong, Theme.Text, Theme.TextMuted,
                        Theme.DangerHover, Theme.StatusSuccess, Theme.HighlightColor("yellow"),
                    }.Select(color => color.ToArgb()).ToArray();
                    var brand = Theme.Brand;

                    foreach (var intensity in new[] { 100, 50, 0 })
                    {
                        Theme.Apply(theme, tintId, intensity);
                        if (intensity == 100)
                        {
                            Assert.Equal(baseAccent.ToArgb(), Theme.Accent.ToArgb());
                        }
                        else if (tintId != AccentTints.Silver)
                        {
                            Assert.True(
                                Saturation(Theme.Accent) < baseSaturation,
                                $"{tintId} on {theme} at {intensity} did not mute saturation");
                        }

                        Assert.True(
                            Math.Abs(RelativeLuminance(Theme.Accent) - baseLuminance) < 0.004,
                            $"{tintId} on {theme} at {intensity} drifted luminance");
                        for (var i = 0; i < surfaces.Length; i++)
                        {
                            Assert.True(
                                ContrastRatio(Theme.Accent, surfaces[i]) >= 4.5,
                                $"{tintId} on {theme} at {intensity} lost contrast on surface {i}");
                            Assert.Equal(surfaceColors[i], surfaces[i].ToArgb());
                        }
                        Assert.True(
                            ContrastRatio(Theme.AccentText, Theme.Accent) >= 4.5,
                            $"{tintId} on {theme} at {intensity} lost badge contrast");
                        Assert.Equal(
                            semanticColors,
                            new[]
                            {
                                Theme.Border, Theme.BorderStrong, Theme.Text, Theme.TextMuted,
                                Theme.DangerHover, Theme.StatusSuccess, Theme.HighlightColor("yellow"),
                            }.Select(color => color.ToArgb()).ToArray());
                        Assert.Equal(brand, Theme.Brand);
                    }
                }
            }
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint, prevIntensity);
        }
    }

    [Fact]
    public void AchromaticColorsStayUnchangedAndBrandStaysCertifiedAtAnyIntensity()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        var prevIntensity = Theme.CurrentIntensity;
        try
        {
            var grey = Color.FromArgb(180, 180, 180);
            Assert.Equal(grey.ToArgb(), TintIntensity.Mute(grey, 0).ToArgb());

            Theme.Apply(AppTheme.Default, AccentTints.Cyan);
            var certified = Theme.AccentOf(AppTheme.Default, AccentTints.Cyan);
            Theme.Apply(AppTheme.Default, AccentTints.Cyan, 0);
            Assert.Equal(0, Theme.CurrentIntensity);
            Assert.NotEqual(certified.ToArgb(), Theme.Accent.ToArgb());
            Assert.Equal(certified.ToArgb(), Theme.BrandAccent.ToArgb());
            Assert.Equal(BrandPalettes.Resolve(AppTheme.Default, AccentTints.Cyan), Theme.Brand);

            Theme.Apply(AppTheme.Gray);
            Assert.Equal(0, Theme.CurrentIntensity);
            Theme.ApplyTint(AccentTints.Pink);
            Assert.Equal(0, Theme.CurrentIntensity);
            Theme.ApplyIntensity(55);
            Assert.Equal(55, Theme.CurrentIntensity);
            Theme.Apply(AppTheme.Light);
            Assert.Equal(55, Theme.CurrentIntensity);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint, prevIntensity);
        }
    }

    private static double Saturation(Color c)
    {
        var r = c.R / 255.0;
        var g = c.G / 255.0;
        var b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        if (max == min)
        {
            return 0;
        }
        var delta = max - min;
        var lightness = (max + min) / 2;
        return lightness > 0.5
            ? delta / (2 - max - min)
            : delta / (max + min);
    }

    private static (double L, double A, double B) Lab(Color c)
    {
        static double Linear(byte value)
        {
            var s = value / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        var r = Linear(c.R);
        var g = Linear(c.G);
        var b = Linear(c.B);
        var x = (0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047;
        var y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * b;
        var z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883;

        static double F(double t) => t > 0.008856 ? Math.Cbrt(t) : 7.787 * t + 16.0 / 116.0;
        var fx = F(x);
        var fy = F(y);
        var fz = F(z);
        return (116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    private static double DeltaE76(Color a, Color b)
    {
        var first = Lab(a);
        var second = Lab(b);
        return Math.Sqrt(
            Math.Pow(first.L - second.L, 2) +
            Math.Pow(first.A - second.A, 2) +
            Math.Pow(first.B - second.B, 2));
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
