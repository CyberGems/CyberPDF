using System.Drawing;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class AdaptiveBrandingTests
{
    private static readonly int[] IconSizes = [18, 48, 68];

    private static readonly (AppTheme Theme, string Tint)[] RenderCases =
    [
        (AppTheme.Default, AccentTints.Violet),
        (AppTheme.Gray, AccentTints.Silver),
        (AppTheme.Light, AccentTints.Coral),
    ];

    private static readonly string[] AdaptedFiles =
    [
        "src/CyberPDF.UI/MainWindow.cs",
        "src/CyberPDF.UI/Controls/WelcomeView.cs",
        "src/CyberPDF.UI/Controls/AboutDialog.cs",
        "src/CyberPDF.UI/Controls/TrayMenuForm.cs",
        "src/CyberPDF.UI/Controls/OnboardingDialog.cs",
        "src/CyberPDF.UI/Controls/SettingsDialog.cs",
        "src/CyberPDF.UI/Controls/TrayPinTipForm.cs",
        "src/CyberPDF.UI/Controls/UpdateNoticeWindow.cs",
    ];

    private static readonly (AppTheme Theme, string Tint, string Base, string Mid, string Bright, string Tab, string Line)[] ExpectedTable =
    [
        (AppTheme.Default, "cyan",   "#11161f", "#249bb3", "#5fd4e8", "#7bc6d4", "#e6e8ec"),
        (AppTheme.Default, "blue",   "#11161f", "#4b83d6", "#7caef5", "#9fc2f5", "#e6e8ec"),
        (AppTheme.Default, "violet", "#11161f", "#8c6dc7", "#b89ced", "#cab5f2", "#e6e8ec"),
        (AppTheme.Default, "pink",   "#11161f", "#c45b8f", "#e88cb8", "#f0b0ce", "#e6e8ec"),
        (AppTheme.Default, "rose",   "#11161f", "#c2526b", "#e88298", "#f0a8b8", "#e6e8ec"),
        (AppTheme.Default, "red",    "#11161f", "#c45454", "#eb8383", "#f2a8a8", "#e6e8ec"),
        (AppTheme.Default, "coral",  "#11161f", "#c76d50", "#eb977a", "#f2b8a2", "#e6e8ec"),
        (AppTheme.Default, "amber",  "#11161f", "#bf8b38", "#e5b865", "#edd093", "#e6e8ec"),
        (AppTheme.Default, "green",  "#11161f", "#439c68", "#76cc98", "#9fd9b6", "#e6e8ec"),
        (AppTheme.Default, "silver", "#11161f", "#87919e", "#bcc5d1", "#d2d8e0", "#e6e8ec"),
        (AppTheme.Gray,    "cyan",   "#1c1c20", "#249bb3", "#5fd4e8", "#7bc6d4", "#e2e2e6"),
        (AppTheme.Gray,    "blue",   "#1c1c20", "#4b83d6", "#7caef5", "#9fc2f5", "#e2e2e6"),
        (AppTheme.Gray,    "violet", "#1c1c20", "#8c6dc7", "#b89ced", "#cab5f2", "#e2e2e6"),
        (AppTheme.Gray,    "pink",   "#1c1c20", "#c45b8f", "#e88cb8", "#f0b0ce", "#e2e2e6"),
        (AppTheme.Gray,    "rose",   "#1c1c20", "#c2526b", "#e88298", "#f0a8b8", "#e2e2e6"),
        (AppTheme.Gray,    "red",    "#1c1c20", "#c45454", "#eb8383", "#f2a8a8", "#e2e2e6"),
        (AppTheme.Gray,    "coral",  "#1c1c20", "#c76d50", "#eb977a", "#f2b8a2", "#e2e2e6"),
        (AppTheme.Gray,    "amber",  "#1c1c20", "#bf8b38", "#e5b865", "#edd093", "#e2e2e6"),
        (AppTheme.Gray,    "green",  "#1c1c20", "#439c68", "#76cc98", "#9fd9b6", "#e2e2e6"),
        (AppTheme.Gray,    "silver", "#1c1c1c", "#8e8e8e", "#c2c2c2", "#d6d6d6", "#e2e2e2"),
        (AppTheme.Light,   "cyan",   "#1a2430", "#1f8499", "#1993ad", "#5cb3c4", "#f0f3f7"),
        (AppTheme.Light,   "blue",   "#19202e", "#3b6fc2", "#3f78d1", "#7fa6e0", "#f0f4fa"),
        (AppTheme.Light,   "violet", "#1e1a2b", "#7658b5", "#7e5ec2", "#a892d6", "#f4f1fa"),
        (AppTheme.Light,   "pink",   "#241821", "#b0487c", "#bd4d85", "#d689b0", "#f8f0f5"),
        (AppTheme.Light,   "rose",   "#24181e", "#b0405a", "#bd4560", "#d68396", "#f8f0f3"),
        (AppTheme.Light,   "red",    "#241818", "#b04545", "#bd4a4a", "#d68989", "#f8f1f1"),
        (AppTheme.Light,   "coral",  "#211c1e", "#b55b3e", "#c46243", "#d99882", "#f5f2f0"),
        (AppTheme.Light,   "amber",  "#241e16", "#a67326", "#b87e28", "#cfa96b", "#f8f5ee"),
        (AppTheme.Light,   "green",  "#18241e", "#338556", "#37945e", "#76b891", "#f0f7f2"),
        (AppTheme.Light,   "silver", "#1f242c", "#7a8391", "#626c7a", "#a5adb8", "#f1f3f6"),
    ];

    [Fact]
    public void AllThirtyThemeTintPalettesMatchCalibratedTableAndGraySilverIsMonochrome()
    {
        Assert.Equal(30, ExpectedTable.Length);

        foreach (var entry in ExpectedTable)
        {
            var actual = BrandPalettes.Resolve(entry.Theme, entry.Tint);
            Assert.Equal(Theme.FromHex(entry.Base).ToArgb(), actual.Base.ToArgb());
            Assert.Equal(Theme.FromHex(entry.Mid).ToArgb(), actual.Mid.ToArgb());
            Assert.Equal(Theme.FromHex(entry.Bright).ToArgb(), actual.Bright.ToArgb());
            Assert.Equal(Theme.FromHex(entry.Tab).ToArgb(), actual.Tab.ToArgb());
            Assert.Equal(Theme.FromHex(entry.Line).ToArgb(), actual.Line.ToArgb());
        }

        var graySilver = BrandPalettes.Resolve(AppTheme.Gray, AccentTints.Silver);
        AssertMonochrome(graySilver.Base);
        AssertMonochrome(graySilver.Mid);
        AssertMonochrome(graySilver.Bright);
        AssertMonochrome(graySilver.Tab);
        AssertMonochrome(graySilver.Line);

        // Unknown tint falls back cleanly to Cyan.
        Assert.Equal(
            BrandPalettes.Resolve(AppTheme.Default, AccentTints.Cyan),
            BrandPalettes.Resolve(AppTheme.Default, "not-a-tint"));
    }

    [Fact]
    public void WordmarkHelpersComputeSuiteMixAndOpaqueGdiPrefix()
    {
        var bright = Color.FromArgb(255, 100, 150, 200);
        var text = Color.FromArgb(255, 200, 210, 220);
        var surface = Color.FromArgb(255, 10, 14, 20);

        var suffix = BrandPalettes.MixWordmarkSuffix(bright, text);
        Assert.Equal(255, suffix.A);
        Assert.Equal((int)Math.Round(100 * 0.55 + 200 * 0.45), suffix.R);
        Assert.Equal((int)Math.Round(150 * 0.55 + 210 * 0.45), suffix.G);
        Assert.Equal((int)Math.Round(200 * 0.55 + 220 * 0.45), suffix.B);

        var prefix = BrandPalettes.PrefixColor(text, surface);
        Assert.Equal(255, prefix.A);
        Assert.Equal((int)Math.Round(200 * 0.80 + 10 * 0.20), prefix.R);
        Assert.Equal((int)Math.Round(210 * 0.80 + 14 * 0.20), prefix.G);
        Assert.Equal((int)Math.Round(220 * 0.80 + 20 * 0.20), prefix.B);

        var alphaPrefix = BrandPalettes.PrefixAlphaColor(text);
        Assert.Equal(0xCC, alphaPrefix.A);
        Assert.Equal(text.R, alphaPrefix.R);
        Assert.Equal(text.G, alphaPrefix.G);
        Assert.Equal(text.B, alphaPrefix.B);
    }

    [Fact]
    public void ThemeBrandAccessorsFollowActiveThemeAndTintWhileBrandAccentStaysFixedCyan()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            foreach (var (theme, tint) in RenderCases)
            {
                Theme.Apply(theme, tint);
                var expected = BrandPalettes.Resolve(theme, tint);
                Assert.Equal(expected, Theme.Brand);
                Assert.Equal(BrandPalettes.MixWordmarkSuffix(expected.Bright, Theme.Text), Theme.WordmarkSuffix);
                Assert.Equal(BrandPalettes.PrefixColor(Theme.Text, Theme.Bg), Theme.WordmarkPrefix(Theme.Bg));
                Assert.Equal(Theme.AccentOf(theme, AccentTints.Cyan), Theme.BrandAccent);
            }
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Fact]
    public void CyberPdfIconMaintainsHighInternalContrastAcrossAllThirtyPalettes()
    {
        foreach (var entry in ExpectedTable)
        {
            var palette = BrandPalettes.Resolve(entry.Theme, entry.Tint);
            var accent = BrandIconPainter.ResolveAccent(entry.Theme, palette);
            var ratio = ContrastRatio(palette.Base, accent);
            Assert.True(
                ratio >= 6.0,
                $"{entry.Theme}/{entry.Tint} internal icon contrast {ratio:F2}:1 < 6.0:1 (base={palette.Base}, accent={accent})");
        }

        var graySilverAccent = BrandIconPainter.ResolveAccent(
            AppTheme.Gray,
            BrandPalettes.Resolve(AppTheme.Gray, AccentTints.Silver));
        AssertMonochrome(graySilverAccent);
    }

    [Fact]
    public void BrandIconPainterRendersBaseAndAccentWithoutClippingAndPunchesCounters()
    {
        foreach (var (theme, tint) in RenderCases)
        {
            var palette = BrandPalettes.Resolve(theme, tint);
            var accent = BrandIconPainter.ResolveAccent(theme, palette);
            foreach (var size in IconSizes)
            {
                using var bmp = new Bitmap(size, size);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    BrandIconPainter.Draw(g, new Rectangle(0, 0, size, size), theme, palette);
                }

                var hasBase = false;
                var hasAccent = false;
                for (var y = 0; y < size; y++)
                {
                    for (var x = 0; x < size; x++)
                    {
                        var pixel = bmp.GetPixel(x, y);
                        if (x == 0 || y == 0 || x == size - 1 || y == size - 1)
                        {
                            if (size >= 48)
                            {
                                Assert.True(
                                    pixel.A == 0,
                                    $"{theme}/{tint} at {size}px clipped edge pixel ({x},{y}) with alpha {pixel.A}");
                            }
                            else
                            {
                                Assert.True(
                                    pixel.A < 255,
                                    $"{theme}/{tint} at {size}px hard-clipped edge pixel ({x},{y}) with alpha {pixel.A}");
                            }
                        }
                        if (pixel.A >= 200)
                        {
                            if (IsClose(pixel, palette.Base, 12)) hasBase = true;
                            if (IsClose(pixel, accent, 12)) hasAccent = true;
                        }
                    }
                }

                Assert.True(hasBase, $"{theme}/{tint} at {size}px missing Base layer");
                Assert.True(hasAccent, $"{theme}/{tint} at {size}px missing Accent layer");

                // Confirm the top horizontal bar inside the dark document body renders Accent.
                var barScale = size / 442f;
                var hasTopBar = false;
                if (size >= 48)
                {
                    var x0 = (int)Math.Floor((109f + 8f) * barScale);
                    var x1 = (int)Math.Ceiling((189f + 8f) * barScale);
                    var y0 = (int)Math.Floor((75f + 8f) * barScale);
                    var y1 = (int)Math.Ceiling((101f + 8f) * barScale);
                    for (var y = y0; y <= y1 && !hasTopBar; y++)
                    {
                        for (var x = x0; x <= x1; x++)
                        {
                            var pixel = bmp.GetPixel(x, y);
                            if (pixel.A >= 200 && IsClose(pixel, accent, 12))
                            {
                                hasTopBar = true;
                                break;
                            }
                        }
                    }
                }
                else
                {
                    // At 18px the top bar (26 SVG units) is ~1.06px tall and anti-aliases over Base.
                    for (var y = 3; y <= 5 && !hasTopBar; y++)
                    {
                        for (var x = 4; x <= 8; x++)
                        {
                            var pixel = bmp.GetPixel(x, y);
                            var dist = Math.Abs(pixel.R - palette.Base.R)
                                + Math.Abs(pixel.G - palette.Base.G)
                                + Math.Abs(pixel.B - palette.Base.B);
                            if (pixel.A >= 200 && dist >= 30)
                            {
                                hasTopBar = true;
                                break;
                            }
                        }
                    }
                }
                Assert.True(hasTopBar, $"{theme}/{tint} at {size}px missing top horizontal Accent bar");
            }

            // At 128px, check that the inner counters of P (~87, 263) and D (~174, 277) show Accent, not Base.
            using var large = new Bitmap(128, 128);
            using (var g = Graphics.FromImage(large))
            {
                g.Clear(Color.Transparent);
                BrandIconPainter.Draw(g, new Rectangle(0, 0, 128, 128), theme, palette);
            }
            var scale = 128f / 442f;
            var pCounter = large.GetPixel((int)Math.Round((87f + 8f) * scale), (int)Math.Round((263f + 8f) * scale));
            var dCounter = large.GetPixel((int)Math.Round((174f + 8f) * scale), (int)Math.Round((277f + 8f) * scale));
            Assert.True(IsClose(pCounter, accent, 12), $"{theme}/{tint}: P counter should show Accent, got {pCounter}");
            Assert.True(IsClose(dCounter, accent, 12), $"{theme}/{tint}: D counter should show Accent, got {dCounter}");
        }
    }

    [Fact]
    public void BrandIconPainterDrawsVisibleWordmarkOnDarkAndLightSurfaces()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            foreach (var (theme, tint) in new[] { (AppTheme.Default, AccentTints.Violet), (AppTheme.Light, AccentTints.Coral) })
            {
                Theme.Apply(theme, tint);
                var bg = Theme.Bg;
                using var bmp = new Bitmap(200, 40);
                int advance;
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(bg);
                    advance = BrandIconPainter.DrawWordmark(g, 8, 0, 40, 13.5f, GraphicsUnit.Pixel, bg);
                }

                Assert.True(advance > 20, $"{theme}/{tint}: wordmark advance width too small ({advance})");
                var nonBgPixels = 0;
                for (var y = 0; y < bmp.Height; y++)
                {
                    for (var x = 0; x < bmp.Width; x++)
                    {
                        if (!IsClose(bmp.GetPixel(x, y), bg, 4))
                        {
                            nonBgPixels++;
                        }
                    }
                }
                Assert.True(nonBgPixels > 50, $"{theme}/{tint}: expected visible wordmark pixels, found {nonBgPixels}");
            }
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Fact]
    public void AdaptedSurfacesUseBrandIconPainterAndExternalIdentityStaysFixedCyan()
    {
        // Architecture contract where the source token is the contract: adapted
        // surfaces must paint through the theme-aware BrandIconPainter and never
        // fall back to the fixed brand cyan, while external identity assets stay
        // fixed cyan on purpose. Rendering behavior is covered by the tests above.
        var root = FindRepoRoot();

        foreach (var rel in AdaptedFiles)
        {
            var source = File.ReadAllText(Path.Combine(root, rel));
            Assert.Contains("BrandIconPainter", source, StringComparison.Ordinal);
            Assert.DoesNotContain("Theme.BrandAccent", source, StringComparison.Ordinal);
        }

        // Fixed official cyan surfaces stay intact.
        var mainSource = File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/MainWindow.cs"));
        Assert.Contains("CyberPDF.ico", mainSource, StringComparison.Ordinal);
        Assert.DoesNotContain("CyberPDF.png", mainSource, StringComparison.Ordinal);

        var animSource = File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/Controls/TrayPinAnimationPanel.cs"));
        Assert.Contains("CyberPDF.UI.Assets.CyberPDF.png", animSource, StringComparison.Ordinal);

        var aboutSource = File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/Controls/AboutDialog.cs"));
        Assert.Contains("LoadEmbeddedImage(", aboutSource, StringComparison.Ordinal);
        Assert.DoesNotContain("LoadEmbeddedImage(\"CyberPDF.png\")", aboutSource, StringComparison.Ordinal);

        var traySource = File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/Controls/TrayMenuForm.cs"));
        Assert.Contains("LoadEmbeddedImage(", traySource, StringComparison.Ordinal);
        Assert.DoesNotContain("LoadEmbeddedImage(\"CyberPDF.png\")", traySource, StringComparison.Ordinal);
    }

    private static void AssertMonochrome(Color c)
    {
        Assert.Equal(c.R, c.G);
        Assert.Equal(c.G, c.B);
    }

    private static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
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

    private static bool IsClose(Color actual, Color expected, int tolerance) =>
        Math.Abs(actual.R - expected.R) <= tolerance &&
        Math.Abs(actual.G - expected.G) <= tolerance &&
        Math.Abs(actual.B - expected.B) <= tolerance;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CyberPDF.slnx")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate CyberPDF.slnx above " + AppContext.BaseDirectory);
    }
}
