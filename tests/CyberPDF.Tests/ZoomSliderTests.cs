using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class ZoomSliderTests
{
    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];
    private static readonly bool[] EnabledStates = [true, false];
    private static readonly float[] BannerScales = [1f, 1.5f];
    private static readonly string[] HudStatusKeys =
    [
        "DarkPageModeOn",
        "DarkPageModeOff",
        "BookmarkAddedHud",
        "BookmarkRemovedHud",
        "HighlightAddedHud",
        "HighlightRemovedHud",
        "PageUndoneHud",
        "PageRedoneHud",
        "DocumentReloadedHud",
        "HandToolHud",
        "SelectTool",
        "ExtractPagesOneHud",
        "ViewContinuous",
        "ViewSinglePage",
        "ViewTwoPages",
    ];

    [Fact]
    public void ScaleMappingRoundTripsAndCentersDefaultZoom()
    {
        Assert.Equal(0f, ZoomSlider.ZoomToNormalized(ZoomSlider.MinZoom), precision: 4);
        Assert.Equal(0.5f, ZoomSlider.ZoomToNormalized(ZoomSlider.DefaultZoom), precision: 4);
        Assert.Equal(1f, ZoomSlider.ZoomToNormalized(ZoomSlider.MaxZoom), precision: 4);

        Assert.Equal(ZoomSlider.MinZoom, ZoomSlider.NormalizedToZoom(-0.25f));
        Assert.Equal(ZoomSlider.MaxZoom, ZoomSlider.NormalizedToZoom(1.25f));

        foreach (var zoom in new[] { 0.10f, 0.25f, 0.50f, 0.75f, 1.00f, 1.50f, 2.00f, 4.00f, 8.00f })
        {
            var t = ZoomSlider.ZoomToNormalized(zoom);
            var roundTripped = ZoomSlider.NormalizedToZoom(t);
            Assert.InRange(Math.Abs(roundTripped - zoom), 0f, 0.02f);
        }

        // Magnetic center detent snaps positions close to 0.5 to exact 100%.
        Assert.Equal(1.00f, ZoomSlider.NormalizedToZoom(0.515f, snapToDefault: true));
        Assert.Equal(1.00f, ZoomSlider.NormalizedToZoom(0.485f, snapToDefault: true));
        Assert.NotEqual(1.00f, ZoomSlider.NormalizedToZoom(0.60f, snapToDefault: true));
    }

    [Fact]
    public void KeyboardAndResetActionsCommitExpectedZoomValues()
    {
        RunOnStaThread(() =>
        {
            using var slider = new ZoomSlider { Size = new Size(120, 28) };
            float? committed = null;
            slider.ZoomCommitted += (_, z) => committed = z;

            slider.SetZoom(1.0f);
            Assert.Equal(1.0f, slider.Zoom);
            Assert.Null(committed);

            slider.ApplyKeyForTest(Keys.Right);
            Assert.True(committed > 1.0f);

            var afterRight = slider.Zoom;
            slider.ApplyKeyForTest(Keys.Left);
            Assert.True(committed < afterRight);

            slider.ApplyKeyForTest(Keys.PageUp);
            Assert.True(slider.Zoom > 1.1f);

            slider.ApplyKeyForTest(Keys.PageDown);
            Assert.InRange(slider.Zoom, 0.90f, 1.10f);

            slider.ApplyKeyForTest(Keys.Home);
            Assert.Equal(ZoomSlider.MinZoom, slider.Zoom);

            slider.ApplyKeyForTest(Keys.End);
            Assert.Equal(ZoomSlider.MaxZoom, slider.Zoom);

            slider.ResetToDefaultForTest();
            Assert.Equal(ZoomSlider.DefaultZoom, slider.Zoom);
        });
    }

    [Fact]
    public void ZoomSliderRendersAcrossAllThemesEnabledAndDisabled()
    {
        RunOnStaThread(() =>
        {
            var prevTheme = Theme.CurrentTheme;
            try
            {
                using var slider = new ZoomSlider { Size = new Size(116, 28) };
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    slider.BackColor = Theme.Surface;

                    foreach (var enabled in EnabledStates)
                    {
                        slider.Enabled = enabled;
                        slider.SetZoom(enabled ? 1.5f : 1.0f);
                        using var bmp = new Bitmap(slider.Width, slider.Height);
                        slider.DrawToBitmap(bmp, slider.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);
                    }
                }
            }
            finally
            {
                Theme.Apply(prevTheme);
            }
        });
    }

    [Fact]
    public void MainWindowHostsZoomClusterInStatusBarNotToolbar()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-zoom-cluster-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store);

                var statusBar = GetField<Control>(window, "_statusBar");
                var toolbar = GetField<Control>(window, "_toolbar");
                var zoomCluster = GetField<Control>(window, "_zoomCluster");
                var zoomSlider = GetField<ZoomSlider>(window, "_zoomSlider");
                var statusFit = GetField<ToolButton>(window, "_statusFitButton");
                var zoomOut = GetField<Control>(window, "_zoomOutButton");
                var zoomIn = GetField<Control>(window, "_zoomInButton");
                var zoomLabel = GetField<Label>(window, "_zoomLabel");

                Assert.Same(statusBar, zoomCluster.Parent);
                Assert.Same(zoomCluster, statusFit.Parent);
                Assert.Same(zoomCluster, zoomOut.Parent);
                Assert.Same(zoomCluster, zoomSlider.Parent);
                Assert.Same(zoomCluster, zoomIn.Parent);
                Assert.Same(zoomCluster, zoomLabel.Parent);
                Assert.False(toolbar.Contains(zoomOut));
                Assert.False(toolbar.Contains(zoomIn));
                Assert.False(statusFit.Enabled);
                Assert.False(zoomSlider.Enabled);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ThumbClientBoundsMoveMonotonicallyFromMinToMax()
    {
        RunOnStaThread(() =>
        {
            using var slider = new ZoomSlider { Size = new Size(120, 28) };
            slider.SetZoom(ZoomSlider.MinZoom);
            var minRect = slider.ThumbClientBounds;

            slider.SetZoom(ZoomSlider.DefaultZoom);
            var midRect = slider.ThumbClientBounds;

            slider.SetZoom(ZoomSlider.MaxZoom);
            var maxRect = slider.ThumbClientBounds;

            Assert.True(minRect.Left < midRect.Left);
            Assert.True(midRect.Left < maxRect.Left);
            Assert.True(minRect.Left >= 0);
            Assert.True(maxRect.Right <= slider.Width);
            Assert.True(midRect.Top >= 0 && midRect.Bottom <= slider.Height);
        });
    }

    [Fact]
    public void FooterFitIndicatorAndLiveDragBubbleWorkAcrossThemes()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-fit-bubble-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "artifacts", "multipage.pdf"));
            if (!File.Exists(pdfPath))
            {
                pdfPath = Path.Combine(dir, "sample.pdf");
                File.WriteAllText(
                    pdfPath,
                    "%PDF-1.4\n" +
                    "1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                    "2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n" +
                    "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>endobj\n" +
                    "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000052 00000 n \n0000000101 00000 n \n" +
                    "trailer<</Size 4/Root 1 0 R>>\nstartxref\n163\n%%EOF\n");
            }

            RunOnStaThread(() =>
            {
                var prevTheme = Theme.CurrentTheme;
                try
                {
                    var store = new SettingsStore(dir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(900, 600),
                    };
                    window.Show();
                    window.OpenDocument(pdfPath);
                    Application.DoEvents();

                    var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                    {
                        Application.DoEvents();
                        Thread.Sleep(25);
                    }
                    Assert.True(window.HasDocument);

                    var statusFit = GetField<ToolButton>(window, "_statusFitButton");
                    var zoomSlider = GetField<ZoomSlider>(window, "_zoomSlider");
                    var zoomLabel = GetField<Label>(window, "_zoomLabel");
                    var toolTip = GetField<ThemedToolTip>(window, "_toolTip");
                    var toggleFit = typeof(MainWindow).GetMethod("ToggleFooterFitMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    var applyZoom = typeof(MainWindow).GetMethod("ApplyZoom", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    var updateIndicators = typeof(MainWindow).GetMethod("UpdateZoomIndicators", BindingFlags.Instance | BindingFlags.NonPublic)!;

                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        window.GetType().GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);

                        // Fit Width active initially on open.
                        Assert.True(statusFit.Enabled);
                        Assert.True(statusFit.IsActive);
                        Assert.Equal(IconKind.FitWidth, statusFit.Icon);
                        Assert.Equal(Theme.Accent.ToArgb(), zoomLabel.ForeColor.ToArgb());

                        // Toggle switches to Fit Page.
                        toggleFit.Invoke(window, null);
                        Application.DoEvents();
                        Assert.True(statusFit.IsActive);
                        Assert.Equal(IconKind.FitPage, statusFit.Icon);
                        Assert.Equal(Theme.Accent.ToArgb(), zoomLabel.ForeColor.ToArgb());

                        // Manual zoom clears fit highlight and returns label to muted text.
                        window.GetType().GetField("_fitPageActive", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, false);
                        applyZoom.Invoke(window, [1.5f, true, true]);
                        updateIndicators.Invoke(window, null);
                        Assert.False(statusFit.IsActive);
                        Assert.Equal(IconKind.FitWidth, statusFit.Icon);
                        Assert.Equal(Theme.TextMuted.ToArgb(), zoomLabel.ForeColor.ToArgb());

                        // Toggle from manual zoom returns to Fit Width.
                        toggleFit.Invoke(window, null);
                        Application.DoEvents();
                        Assert.True(statusFit.IsActive);
                        Assert.Equal(IconKind.FitWidth, statusFit.Icon);
                        Assert.Equal(Theme.Accent.ToArgb(), zoomLabel.ForeColor.ToArgb());
                    }

                    // Live drag percentage bubble appears immediately and hides on drag end.
                    zoomSlider.SimulateDragForTest(1.5f);
                    Application.DoEvents();
                    Assert.True(toolTip.IsVisibleForTest);
                    Assert.Equal("150%", toolTip.CurrentTextForTest);
                    Assert.Equal("150%", zoomLabel.Text);

                    zoomSlider.EndDragForTest();
                    Application.DoEvents();
                    Assert.False(toolTip.IsVisibleForTest);
                }
                finally
                {
                    Theme.Apply(prevTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryParseZoomPercentHandlesValidInvalidAndClampedInputs()
    {
        Assert.True(ZoomSlider.TryParseZoomPercent("135", out var z1));
        Assert.Equal(1.35f, z1);

        Assert.True(ZoomSlider.TryParseZoomPercent("135%", out var z2));
        Assert.Equal(1.35f, z2);

        Assert.True(ZoomSlider.TryParseZoomPercent(" 135 % ", out var z3));
        Assert.Equal(1.35f, z3);

        Assert.True(ZoomSlider.TryParseZoomPercent("135.5%", out var z4));
        Assert.Equal(1.36f, z4);

        Assert.True(ZoomSlider.TryParseZoomPercent("135,5%", out var z5));
        Assert.Equal(1.36f, z5);

        Assert.True(ZoomSlider.TryParseZoomPercent("5%", out var zMin));
        Assert.Equal(ZoomSlider.MinZoom, zMin);

        Assert.True(ZoomSlider.TryParseZoomPercent("999%", out var zMax));
        Assert.Equal(ZoomSlider.MaxZoom, zMax);

        Assert.False(ZoomSlider.TryParseZoomPercent("0", out _));
        Assert.False(ZoomSlider.TryParseZoomPercent("-50", out _));
        Assert.False(ZoomSlider.TryParseZoomPercent("", out _));
        Assert.False(ZoomSlider.TryParseZoomPercent("   ", out _));
        Assert.False(ZoomSlider.TryParseZoomPercent("%", out _));
        Assert.False(ZoomSlider.TryParseZoomPercent("abc", out _));
    }

    [Fact]
    public void InlineZoomEditCommitsClampedValueCancelsOnEscapeAndFollowsThemes()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-zoom-edit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "sample.pdf");
            File.WriteAllText(
                pdfPath,
                "%PDF-1.4\n" +
                "1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                "2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n" +
                "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>endobj\n" +
                "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000052 00000 n \n0000000101 00000 n \n" +
                "trailer<</Size 4/Root 1 0 R>>\nstartxref\n163\n%%EOF\n");

            RunOnStaThread(() =>
            {
                var prevTheme = Theme.CurrentTheme;
                try
                {
                    var store = new SettingsStore(dir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(900, 600),
                    };
                    window.Show();
                    window.OpenDocument(pdfPath);
                    Application.DoEvents();

                    var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                    {
                        Application.DoEvents();
                        Thread.Sleep(25);
                    }
                    Assert.True(window.HasDocument);

                    var zoomEdit = GetField<UndoableTextBox>(window, "_zoomEditField");
                    var zoomEditHost = GetField<InlineFieldHost>(window, "_zoomEditHost");
                    var zoomBanner = GetField<ZoomBanner>(window, "_zoomBanner");
                    var zoomSlider = GetField<ZoomSlider>(window, "_zoomSlider");
                    var zoomLabel = GetField<Label>(window, "_zoomLabel");
                    var statusFit = GetField<ToolButton>(window, "_statusFitButton");

                    Assert.Same(zoomEditHost, zoomEdit.Parent);

                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        window.GetType().GetMethod("ApplyTheme", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                        Assert.Equal(Theme.Canvas.ToArgb(), zoomEdit.BackColor.ToArgb());
                        Assert.Equal(Theme.Text.ToArgb(), zoomEdit.ForeColor.ToArgb());
                    }

                    window.BeginZoomEditForTest();
                    Assert.True(zoomEditHost.Visible);
                    zoomEdit.Text = "abc";
                    Assert.False(zoomEditHost.IsValid);
                    zoomEdit.Text = "135%";
                    Assert.True(zoomEditHost.IsValid);
                    window.EndZoomEditForTest(commit: true);
                    Assert.False(zoomEditHost.Visible);
                    Assert.Equal(1.35f, zoomSlider.Zoom, precision: 2);
                    Assert.Equal("135%", zoomLabel.Text);
                    Assert.False(statusFit.IsActive);
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.True(zoomBanner.ShowsMeter);
                    Assert.Equal(1.35f, zoomBanner.Zoom, precision: 2);

                    var viewer = GetField<Control>(window, "_viewer");
                    var bottomMargin = (int)Math.Round(14 * (window.DeviceDpi > 0 ? window.DeviceDpi / 96f : 1f));
                    var expectedBottom = viewer.PointToScreen(new Point(0, viewer.ClientSize.Height)).Y - bottomMargin;
                    Assert.InRange(Math.Abs(zoomBanner.Bottom - expectedBottom), 0, 2);

                    // Rotating and changing view mode reuse the compact HUD pill.
                    var rotateMethod = typeof(MainWindow).GetMethod("Rotate", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    rotateMethod.Invoke(window, [90]);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal("90°", zoomBanner.DisplayText);

                    var setViewModeMethod = typeof(MainWindow).GetMethod("SetViewMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    setViewModeMethod.Invoke(window, [PageLayoutMode.TwoPage]);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Common.I18n.Strings.Get("ViewTwoPages"), zoomBanner.DisplayText);

                    // Dark page mode toggle displays on/off confirmation pills.
                    var toggleDarkMethod = typeof(MainWindow).GetMethod("ToggleDarkPageMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    toggleDarkMethod.Invoke(window, null);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Common.I18n.Strings.Get("DarkPageModeOn"), zoomBanner.DisplayText);

                    toggleDarkMethod.Invoke(window, null);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Common.I18n.Strings.Get("DarkPageModeOff"), zoomBanner.DisplayText);

                    // Bookmark toggle displays added/removed HUD confirmation pills.
                    var toggleBookmarkMethod = typeof(MainWindow).GetMethod("ToggleCurrentPageBookmark", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    toggleBookmarkMethod.Invoke(window, null);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Common.I18n.Strings.Get("BookmarkAddedHud"), zoomBanner.DisplayText);

                    toggleBookmarkMethod.Invoke(window, null);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Common.I18n.Strings.Get("BookmarkRemovedHud"), zoomBanner.DisplayText);

                    // Removing a highlight shows the muted removal HUD pill.
                    var annotations = GetField<DocumentAnnotations>(window, "_currentAnnotations");
                    var syntheticHighlight = new TextHighlight
                    {
                        Id = "hud-test-hl",
                        PageIndex = 0,
                        Start = 0,
                        Length = 4,
                        Color = HighlightColors.Yellow,
                        Snippet = "Test",
                    };
                    annotations.Highlights.Add(syntheticHighlight);
                    var removeHighlightMethod = typeof(MainWindow).GetMethod("RemoveHighlight", BindingFlags.Instance | BindingFlags.NonPublic)!;
                    removeHighlightMethod.Invoke(window, [syntheticHighlight]);
                    Application.DoEvents();
                    Assert.True(zoomBanner.IsActuallyVisible);
                    Assert.False(zoomBanner.ShowsMeter);
                    Assert.Equal(Strings.Get("HighlightRemovedHud"), zoomBanner.DisplayText);

                    window.BeginZoomEditForTest();
                    zoomEdit.Text = "250%";
                    window.EndZoomEditForTest(commit: false);
                    Assert.False(zoomEditHost.Visible);
                    Assert.Equal(1.35f, zoomSlider.Zoom, precision: 2);

                    window.BeginZoomEditForTest();
                    zoomEdit.Text = "999";
                    window.EndZoomEditForTest(commit: true);
                    Assert.Equal(ZoomSlider.MaxZoom, zoomSlider.Zoom, precision: 2);
                }
                finally
                {
                    Theme.Apply(prevTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ZoomBannerAndInlineFieldHostRenderAcrossThemesAndNeverTakeFocus()
    {
        RunOnStaThread(() =>
        {
            var prevTheme = Theme.CurrentTheme;
            try
            {
                using var banner = new ZoomBanner();
                using var input = new UndoableTextBox();
                using var host = new InlineFieldHost(input)
                {
                    Size = new Size(76, 24),
                    Validator = text => string.IsNullOrWhiteSpace(text) || ZoomSlider.TryParseZoomPercent(text, out _),
                };

                banner.ShowZoom(1.35f, "Fit width", IconKind.FitWidth, holdOpen: true);
                Assert.True(banner.IsActuallyVisible);
                Assert.True(banner.ShowsMeter);
                Assert.True(banner.IsPinnedForDrag);
                Assert.Equal(1.35f, banner.Zoom, precision: 2);
                Assert.Equal("Fit width", banner.ModeBadge);
                var fitWidth = banner.Width;
                var zoomHeight = banner.Height;

                // Verify WM_NCHITTEST -> HTTRANSPARENT (-1) and WM_MOUSEACTIVATE -> MA_NOACTIVATE (3).
                var hitTest = Message.Create(banner.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero);
                var mouseAct = Message.Create(banner.Handle, 0x0021, IntPtr.Zero, IntPtr.Zero);
                var wndProc = typeof(ZoomBanner).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var hitArgs = new object[] { hitTest };
                var actArgs = new object[] { mouseAct };
                wndProc.Invoke(banner, hitArgs);
                wndProc.Invoke(banner, actArgs);
                Assert.Equal(-1, ((Message)hitArgs[0]).Result.ToInt32());
                Assert.Equal(3, ((Message)actArgs[0]).Result.ToInt32());

                // Verify fade-out starts and is cancelled immediately by a fresh show.
                banner.StartFadeOutForTest();
                Assert.True(banner.IsFadingOut);
                banner.ShowZoom(1.59f, null, IconKind.ZoomIn, holdOpen: true);
                Assert.False(banner.IsFadingOut);
                Assert.Equal(1.0, banner.CurrentOpacity, precision: 3);
                Assert.True(banner.ShowsMeter);
                Assert.Null(banner.ModeBadge);
                Assert.Equal("159%", banner.DisplayText);
                Assert.Equal(fitWidth, banner.Width);

                // Fixed zoom card width across all percentages and badges (no jumping while dragging).
                banner.ShowZoom(0.10f, null, IconKind.ZoomOut, holdOpen: true);
                Assert.Equal(fitWidth, banner.Width);
                banner.ShowZoom(1.00f, Common.I18n.Strings.Get("ZoomReset"), IconKind.ZoomIn, holdOpen: true);
                Assert.Equal(fitWidth, banner.Width);
                banner.ShowZoom(1.35f, Common.I18n.Strings.Get("FitWidth"), IconKind.FitWidth, holdOpen: true);
                Assert.Equal(fitWidth, banner.Width);
                banner.ShowZoom(8.00f, null, IconKind.ZoomIn, holdOpen: true);
                Assert.Equal(fitWidth, banner.Width);

                // Fade-in (~90 ms) runs when appearing from hidden without holdOpen.
                banner.DismissImmediate();
                Assert.False(banner.IsActuallyVisible);
                banner.ShowZoom(1.50f, null, IconKind.ZoomIn, holdOpen: false);
                Assert.True(banner.IsActuallyVisible);
                Assert.True(banner.IsFadingIn);
                var fadeInDeadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(450);
                while (banner.IsFadingIn && DateTime.UtcNow < fadeInDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
                Assert.False(banner.IsFadingIn);
                Assert.Equal(1.0, banner.CurrentOpacity, precision: 3);

                // Verify smooth size morph between metered and compact HUD modes.
                banner.ShowZoom(1.35f, "Fit width", IconKind.FitWidth, holdOpen: false);
                banner.ShowStatus("90°", IconKind.RotateRight, holdOpen: false);
                Assert.True(banner.IsMorphing);
                var morphDeadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(450);
                while (banner.IsMorphing && DateTime.UtcNow < morphDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
                Assert.False(banner.IsMorphing);
                Assert.Equal(banner.TargetSize, banner.Size);

                // Compact status pill for rotation / view-mode transitions is shorter and meter-free.
                banner.ShowStatus("90°", IconKind.RotateRight, holdOpen: true);
                Assert.True(banner.IsActuallyVisible);
                Assert.False(banner.ShowsMeter);
                Assert.Equal("90°", banner.DisplayText);
                Assert.True(banner.Height < zoomHeight);

                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    banner.ApplyTheme();
                    host.RefreshTheme();

                    banner.ShowZoom(1.59f, null, IconKind.ZoomIn, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowZoom(1.35f, "Fit width", IconKind.FitWidth, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowStatus("90°", IconKind.RotateRight, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowStatus("Dark page · Off", IconKind.InvertColors, holdOpen: true, mutedIcon: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowStatus(Common.I18n.Strings.Get("BookmarkAddedHud"), IconKind.BookmarkFilled, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowStatus("Copied 42 characters", IconKind.Copy, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    banner.ShowStatus(Strings.Get("HighlightAddedHud"), IconKind.Highlight, holdOpen: true, iconColor: Theme.HighlightColor(HighlightColors.Yellow));
                    Assert.NotNull(banner.CustomIconColor);
                    foreach (var hlColor in HighlightColors.All)
                    {
                        banner.ShowStatus(Strings.Get("HighlightAddedHud"), IconKind.Highlight, holdOpen: true, iconColor: Theme.HighlightColor(hlColor));
                        using var bBmp = new Bitmap(banner.Width, banner.Height);
                        using var g = Graphics.FromImage(bBmp);
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }
                    banner.ShowZoom(1.25f, null, IconKind.ZoomIn, holdOpen: true);
                    Assert.Null(banner.CustomIconColor);

                    banner.ShowStatus(Strings.Format("SavedAsStatus", "report.pdf").TrimEnd('.'), IconKind.Save, holdOpen: true);
                    using (var bBmp = new Bitmap(banner.Width, banner.Height))
                    using (var g = Graphics.FromImage(bBmp))
                    {
                        banner.PaintInto(g);
                        Assert.True(bBmp.Width > 0 && bBmp.Height > 0);
                    }

                    input.Text = "bad";
                    Assert.False(host.IsValid);
                    using var hErr = new Bitmap(host.Width, host.Height);
                    host.DrawToBitmap(hErr, host.ClientRectangle);

                    input.Text = "125%";
                    Assert.True(host.IsValid);
                    using var hOk = new Bitmap(host.Width, host.Height);
                    host.DrawToBitmap(hOk, host.ClientRectangle);
                }

                banner.ReleaseHold();
                Assert.False(banner.IsPinnedForDrag);
                banner.DismissImmediate();
                Assert.False(banner.IsActuallyVisible);
            }
            finally
            {
                Theme.Apply(prevTheme);
            }
        });
    }

    [Fact]
    public void ZoomBannerRemainsOwnedAndAboveMainWindowAfterFadeAndReactivation()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-zoom-zorder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "sample.pdf");
            File.WriteAllText(
                pdfPath,
                "%PDF-1.4\n" +
                "1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n" +
                "2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n" +
                "3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>endobj\n" +
                "xref\n0 4\n0000000000 65535 f \n0000000009 00000 n \n0000000052 00000 n \n0000000101 00000 n \n" +
                "trailer<</Size 4/Root 1 0 R>>\nstartxref\n163\n%%EOF\n");

            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.Show();
                window.OpenDocument(pdfPath);
                Application.DoEvents();

                var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                {
                    Application.DoEvents();
                    Thread.Sleep(25);
                }
                Assert.True(window.HasDocument);

                var zoomBanner = GetField<ZoomBanner>(window, "_zoomBanner");
                var showZoom = typeof(MainWindow).GetMethod("ShowZoomBanner", BindingFlags.Instance | BindingFlags.NonPublic)!;

                showZoom.Invoke(window, [1.5f, false]);
                Application.DoEvents();
                Assert.True(zoomBanner.IsActuallyVisible);

                // Complete a full fade-out cycle.
                zoomBanner.StartFadeOutForTest();
                var fadeDeadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(900);
                while (zoomBanner.IsActuallyVisible && DateTime.UtcNow < fadeDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
                Assert.False(zoomBanner.IsActuallyVisible);

                // Raise MainWindow explicitly before re-opening the HUD.
                SetWindowPos(window.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002);
                Application.DoEvents();

                showZoom.Invoke(window, [1.75f, false]);
                Application.DoEvents();

                Assert.True(zoomBanner.IsActuallyVisible);
                var reactivateFadeIn = DateTime.UtcNow + TimeSpan.FromMilliseconds(450);
                while (zoomBanner.IsFadingIn && DateTime.UtcNow < reactivateFadeIn)
                {
                    Application.DoEvents();
                    Thread.Sleep(15);
                }
                Assert.False(zoomBanner.IsFadingIn);
                Assert.Equal(1.0, zoomBanner.CurrentOpacity, precision: 3);
                Assert.True(GetLayeredWindowAttributes(zoomBanner.Handle, out _, out var alpha, out _));
                Assert.Equal((byte)255, alpha);

                var ownerHwnd = IntPtr.Size == 8
                    ? GetWindowLongPtr64(zoomBanner.Handle, -8)
                    : new IntPtr(GetWindowLong32(zoomBanner.Handle, -8));
                Assert.Equal(window.Handle, ownerHwnd);

                var bannerZ = -1;
                var mainZ = -1;
                var z = 0;
                EnumWindows((h, _) =>
                {
                    if (h == zoomBanner.Handle)
                    {
                        bannerZ = z;
                    }
                    else if (h == window.Handle)
                    {
                        mainZ = z;
                    }
                    z++;
                    return true;
                }, IntPtr.Zero);

                Assert.True(bannerZ >= 0 && mainZ >= 0 && bannerZ < mainZ,
                    $"Expected ZoomBanner (z={bannerZ}) strictly above MainWindow (z={mainZ}).");
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ZoomBannerFixedWidthFitsAllBadgesInEveryShippedLocale()
    {
        RunOnStaThread(() =>
        {
            var previousLang = Strings.Current;
            try
            {
                using var banner = new ZoomBanner();

                foreach (var lang in Languages.All)
                {
                    Strings.Current = lang;
                    foreach (var scale in BannerScales)
                    {
                        int S(int px) => Math.Max(1, (int)Math.Round(px * scale));

                        banner.ScaleFactor = scale;
                        using var percentFont = new Font("Segoe UI", 14f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
                        using var badgeFont = new Font("Segoe UI", 9.5f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

                        var badges = new[]
                        {
                            Strings.Get("FitWidth"),
                            Strings.Get("FitPage"),
                            Strings.Get("ZoomReset"),
                        };

                        banner.ShowZoom(0.10f, null, IconKind.ZoomOut, holdOpen: true);
                        var fixedWidth = banner.Width;
                        var maxZoomCap = S(290);
                        Assert.True(fixedWidth <= maxZoomCap,
                            $"Locale {lang.Code} @ {scale}x exceeded zoom card cap: {fixedWidth} > {maxZoomCap}");

                        banner.ShowZoom(1.00f, badges[2], IconKind.ZoomIn, holdOpen: true);
                        Assert.Equal(fixedWidth, banner.Width);
                        banner.ShowZoom(1.35f, badges[0], IconKind.FitWidth, holdOpen: true);
                        Assert.Equal(fixedWidth, banner.Width);
                        banner.ShowZoom(1.35f, badges[1], IconKind.FitPage, holdOpen: true);
                        Assert.Equal(fixedWidth, banner.Width);
                        banner.ShowZoom(8.00f, null, IconKind.ZoomIn, holdOpen: true);
                        Assert.Equal(fixedWidth, banner.Width);

                        var percentW = TextRenderer.MeasureText(
                            Strings.Format("ZoomPercent", 888),
                            percentFont,
                            Size.Empty,
                            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                        var padX = S(14);
                        var iconSize = S(15);
                        var iconGap = S(8);
                        var badgeGap = S(10);

                        foreach (var badge in badges)
                        {
                            var badgeTextW = TextRenderer.MeasureText(
                                badge,
                                badgeFont,
                                Size.Empty,
                                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                            var required = padX * 2 + iconSize + iconGap + percentW + badgeGap + badgeTextW + S(14);
                            Assert.True(required <= fixedWidth,
                                $"Locale {lang.Code} @ {scale}x badge '{badge}' needs {required}px > {fixedWidth}px");
                        }

                        var maxStatusCap = S(320);
                        foreach (var key in HudStatusKeys)
                        {
                            var text = Strings.Get(key);
                            banner.ShowStatus(text, IconKind.Info, holdOpen: true);
                            var textW = TextRenderer.MeasureText(
                                text,
                                percentFont,
                                Size.Empty,
                                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                            var required = padX * 2 + iconSize + iconGap + textW;
                            Assert.True(banner.Width <= maxStatusCap,
                                $"Locale {lang.Code} @ {scale}x status '{key}' width {banner.Width} > cap {maxStatusCap}");
                            Assert.True(required <= banner.Width,
                                $"Locale {lang.Code} @ {scale}x status '{key}' ('{text}') needs {required}px > {banner.Width}px");
                        }

                        var formattedStatuses = new[]
                        {
                            Strings.Format("PageRotatedHud", 2),
                            Strings.Format("PageDeletedHud", 2),
                            Strings.Format("PageReorderedHud", 2, 4),
                            Strings.Format("ExtractPagesHud", 3),
                            Strings.Format("MergeCompletedHud", 4),
                        };
                        foreach (var text in formattedStatuses)
                        {
                            banner.ShowStatus(text, IconKind.Info, holdOpen: true);
                            var textW = TextRenderer.MeasureText(
                                text,
                                percentFont,
                                Size.Empty,
                                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                            var required = padX * 2 + iconSize + iconGap + textW;
                            Assert.True(banner.Width <= maxStatusCap,
                                $"Locale {lang.Code} @ {scale}x formatted '{text}' width {banner.Width} > cap {maxStatusCap}");
                            Assert.True(required <= banner.Width,
                                $"Locale {lang.Code} @ {scale}x formatted '{text}' needs {required}px > {banner.Width}px");
                        }
                    }
                }
            }
            finally
            {
                Strings.Current = previousLang;
            }
        });
    }

    [Fact]
    public void PageEditRotateUndoRedoDisplayCompactHudPills()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-page-edit-hud-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "two-pages.pdf");
            WriteValidTwoPagePdf(pdfPath);

            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.SuppressPersistenceOnClose();
                window.Show();
                window.OpenDocument(pdfPath);
                Application.DoEvents();

                var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                {
                    Application.DoEvents();
                    Thread.Sleep(25);
                }
                Assert.True(window.HasDocument);

                var zoomBanner = GetField<ZoomBanner>(window, "_zoomBanner");
                var reorderingField = typeof(MainWindow).GetField("_reorderingPages", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var rotatePage = typeof(MainWindow).GetMethod("RotateActiveDocumentPage", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var undoEdit = typeof(MainWindow).GetMethod("UndoPageEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var redoEdit = typeof(MainWindow).GetMethod("RedoPageEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;

                void WaitForEdit()
                {
                    var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                    while ((bool)reorderingField.GetValue(window)! && DateTime.UtcNow < deadline)
                    {
                        Application.DoEvents();
                        Thread.Sleep(20);
                    }
                    Application.DoEvents();
                    Assert.False((bool)reorderingField.GetValue(window)!);
                }

                rotatePage.Invoke(window, [0, 1]);
                WaitForEdit();
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Format("PageRotatedHud", 1), zoomBanner.DisplayText);

                undoEdit.Invoke(window, null);
                WaitForEdit();
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Get("PageUndoneHud"), zoomBanner.DisplayText);

                redoEdit.Invoke(window, null);
                WaitForEdit();
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Get("PageRedoneHud"), zoomBanner.DisplayText);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ContextMenusKeepSavePageAsAndSaveDocumentAsAdjacent()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-save-menus-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "two-pages.pdf");
            WriteValidTwoPagePdf(pdfPath);

            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.SuppressPersistenceOnClose();
                window.Show();
                window.OpenDocument(pdfPath);
                Application.DoEvents();

                var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                {
                    Application.DoEvents();
                    Thread.Sleep(25);
                }
                Assert.True(window.HasDocument);

                var thumbItems = window.BuildThumbnailContextMenuItems(1);
                var thumbExtract = thumbItems.ToList().FindIndex(i => i.Text == Strings.Get("ExtractPages"));
                var thumbSavePage = thumbItems.ToList().FindIndex(i => i.Text == Strings.Get("SavePageAs"));
                var thumbSaveDoc = thumbItems.ToList().FindIndex(i => i.Text == Strings.Get("SaveAs"));
                Assert.True(thumbExtract >= 0 && thumbSavePage == thumbExtract + 1 && thumbSaveDoc == thumbSavePage + 1);
                Assert.Equal("Ctrl+E", thumbItems[thumbExtract].InputGestureText);
                Assert.Equal("Ctrl+S", thumbItems[thumbSaveDoc].InputGestureText);

                var pageItems = window.BuildPageContextMenuItems(new Point(100, 100));
                var pageExtract = pageItems.ToList().FindIndex(i => i.Text == Strings.Get("ExtractPages"));
                var pageSavePage = pageItems.ToList().FindIndex(i => i.Text == Strings.Get("SavePageAs"));
                var pageSaveDoc = pageItems.ToList().FindIndex(i => i.Text == Strings.Get("SaveAs"));
                Assert.True(pageExtract >= 0 && pageSavePage == pageExtract + 1 && pageSaveDoc == pageSavePage + 1);
                Assert.Equal("Ctrl+E", pageItems[pageExtract].InputGestureText);
                Assert.Equal("Ctrl+S", pageItems[pageSaveDoc].InputGestureText);

                var moreItems = window.BuildMoreMenuItems();
                var moreExtract = moreItems.ToList().FindIndex(i => i.Text == Strings.Get("ExtractPages"));
                Assert.True(moreExtract >= 0);
                Assert.Equal("Ctrl+E", moreItems[moreExtract].InputGestureText);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SavePageAsReloadAndToolSwitchShowExpectedHudAndSaveSinglePage()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-save-page-hud-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "two-pages.pdf");
            var singlePageOut = Path.Combine(dir, "saved-page-2.pdf");
            var singlePageOpenOut = Path.Combine(dir, "saved-page-1.pdf");
            WriteValidTwoPagePdf(pdfPath);

            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.SuppressPersistenceOnClose();
                window.Show();
                window.OpenDocument(pdfPath);
                Application.DoEvents();

                var waitUntil = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (!window.HasDocument && DateTime.UtcNow < waitUntil)
                {
                    Application.DoEvents();
                    Thread.Sleep(25);
                }
                Assert.True(window.HasDocument);

                var zoomBanner = GetField<ZoomBanner>(window, "_zoomBanner");

                // Save page 2 as a standalone single-page PDF and verify HUD.
                window.SavePageAsToPathForTest(1, singlePageOut);
                var saveDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while ((!File.Exists(singlePageOut) || !zoomBanner.DisplayText.Contains("saved-page-2.pdf", StringComparison.OrdinalIgnoreCase))
                    && DateTime.UtcNow < saveDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.True(File.Exists(singlePageOut));
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Contains("saved-page-2.pdf", zoomBanner.DisplayText, StringComparison.OrdinalIgnoreCase);

                var sessionsField = typeof(MainWindow).GetField("_sessions", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.Single((System.Collections.ICollection)sessionsField.GetValue(window)!);

                // With OpenSavedPageAfterSave enabled, Save page as... opens the exported PDF in a new tab.
                var settings = GetField<AppSettings>(window, "_settings");
                settings.OpenSavedPageAfterSave = true;
                window.SavePageAsToPathForTest(0, singlePageOpenOut);
                var openTabDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while ((((System.Collections.ICollection)sessionsField.GetValue(window)!).Count < 2
                        || !zoomBanner.DisplayText.Contains("saved-page-1.pdf", StringComparison.OrdinalIgnoreCase))
                    && DateTime.UtcNow < openTabDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.True(File.Exists(singlePageOpenOut));
                Assert.Equal(2, ((System.Collections.ICollection)sessionsField.GetValue(window)!).Count);
                Assert.Contains("saved-page-1.pdf", zoomBanner.DisplayText, StringComparison.OrdinalIgnoreCase);
                settings.OpenSavedPageAfterSave = false;

                using (var openDone = new ManualResetEventSlim(false))
                {
                    CyberPDF.Core.Documents.PdfOpenResult? checkRes = null;
                    engine.OpenDocument(singlePageOut, null, r => { checkRes = r; openDone.Set(); });
                    Assert.True(openDone.Wait(TimeSpan.FromSeconds(10)));
                    Assert.True(checkRes?.Success);
                    Assert.Equal(1, checkRes!.Document!.PageCount);
                    engine.CloseDocument(checkRes.Document);
                }

                // Tool switch HUD confirmations.
                var setTool = typeof(MainWindow).GetMethod("SetActiveTool", BindingFlags.Instance | BindingFlags.NonPublic)!;
                setTool.Invoke(window, [ViewerTool.Select]);
                Application.DoEvents();
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Get("SelectTool"), zoomBanner.DisplayText);

                setTool.Invoke(window, [ViewerTool.Pan]);
                Application.DoEvents();
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Get("HandToolHud"), zoomBanner.DisplayText);

                // Reload HUD confirmation.
                var reload = typeof(MainWindow).GetMethod("ReloadDocument", BindingFlags.Instance | BindingFlags.NonPublic)!;
                reload.Invoke(window, null);
                var reloadDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (zoomBanner.DisplayText != Strings.Get("DocumentReloadedHud") && DateTime.UtcNow < reloadDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.True(zoomBanner.IsActuallyVisible);
                Assert.False(zoomBanner.ShowsMeter);
                Assert.Equal(Strings.Get("DocumentReloadedHud"), zoomBanner.DisplayText);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void OpenExportedDocumentOpensNewTabAndReloadsExistingTabInPlace()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-open-exported-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var sourcePath = Path.Combine(dir, "source.pdf");
            var exportedPath = Path.Combine(dir, "exported.pdf");
            WriteValidTwoPagePdf(sourcePath);
            WriteValidOnePagePdf(exportedPath);

            RunOnStaThread(() =>
            {
                var store = new SettingsStore(dir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.SuppressPersistenceOnClose();
                window.Show();
                window.OpenDocument(sourcePath);
                Application.DoEvents();

                var sessionsField = typeof(MainWindow).GetField("_sessions", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var activeIndexField = typeof(MainWindow).GetField("_activeSessionIndex", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var activeDocField = typeof(MainWindow).GetField("_document", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var activateSession = typeof(MainWindow).GetMethod("ActivateSession", BindingFlags.Instance | BindingFlags.NonPublic)!;

                int SessionCount() => ((System.Collections.ICollection)sessionsField.GetValue(window)!).Count;
                int ActiveIndex() => (int)activeIndexField.GetValue(window)!;
                CyberPDF.Core.Documents.PdfDocument? ActiveDoc() => (CyberPDF.Core.Documents.PdfDocument?)activeDocField.GetValue(window);
                (string FilePath, int PageCount) SessionInfo(int index)
                {
                    var list = (System.Collections.IList)sessionsField.GetValue(window)!;
                    var session = list[index]!;
                    var filePath = (string)session.GetType().GetProperty("FilePath")!.GetValue(session)!;
                    var doc = (CyberPDF.Core.Documents.PdfDocument)session.GetType().GetProperty("Document")!.GetValue(session)!;
                    return (filePath, doc.PageCount);
                }

                var openDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while (!window.HasDocument && DateTime.UtcNow < openDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(25);
                }
                Assert.True(window.HasDocument);
                Assert.Equal(1, SessionCount());

                // First open creates a second tab without replacing the source document.
                window.OpenExportedDocument(exportedPath);
                var exportDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while ((SessionCount() < 2 || ActiveIndex() != 1 || ActiveDoc()?.PageCount != 1)
                    && DateTime.UtcNow < exportDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.Equal(2, SessionCount());
                Assert.Equal(1, ActiveIndex());
                Assert.Equal(Path.GetFullPath(sourcePath), Path.GetFullPath(SessionInfo(0).FilePath), ignoreCase: true);
                Assert.Equal(2, SessionInfo(0).PageCount);
                Assert.Equal(Path.GetFullPath(exportedPath), Path.GetFullPath(SessionInfo(1).FilePath), ignoreCase: true);
                Assert.Equal(1, SessionInfo(1).PageCount);

                // Switch back to source tab, overwrite exported PDF on disk, and reopen it:
                // must activate tab 1 and reload it in place instead of creating a duplicate tab.
                activateSession.Invoke(window, [0]);
                Application.DoEvents();
                Assert.Equal(0, ActiveIndex());

                WriteValidTwoPagePdf(exportedPath);
                window.OpenExportedDocument(exportedPath);
                var reloadDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
                while ((ActiveIndex() != 1 || ActiveDoc()?.PageCount != 2)
                    && DateTime.UtcNow < reloadDeadline)
                {
                    Application.DoEvents();
                    Thread.Sleep(20);
                }
                Assert.Equal(2, SessionCount());
                Assert.Equal(1, ActiveIndex());
                Assert.Equal(Path.GetFullPath(sourcePath), Path.GetFullPath(SessionInfo(0).FilePath), ignoreCase: true);
                Assert.Equal(2, SessionInfo(0).PageCount);
                Assert.Equal(Path.GetFullPath(exportedPath), Path.GetFullPath(SessionInfo(1).FilePath), ignoreCase: true);
                Assert.Equal(2, SessionInfo(1).PageCount);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    private static void WriteValidOnePagePdf(string path)
    {
        const string stream = "BT /F1 18 Tf 20 120 Td (Single Page) Tj ET";
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[4 0 R]/Count 1>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 200]/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R>>",
            $"<</Length {stream.Length}>>stream\n{stream}\nendstream",
        };
        WritePdfObjects(path, objects);
    }

    private static void WriteValidTwoPagePdf(string path)
    {
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[4 0 R 6 0 R]/Count 2>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
        };
        foreach (var text in new[] { "Page One", "Page Two" })
        {
            var stream = $"BT /F1 18 Tf 20 120 Td ({text}) Tj ET";
            var contentObj = objects.Count + 2;
            objects.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 200]/Resources<</Font<</F1 3 0 R>>>>/Contents {contentObj} 0 R>>");
            objects.Add($"<</Length {stream.Length}>>stream\n{stream}\nendstream");
        }
        WritePdfObjects(path, objects);
    }

    private static void WritePdfObjects(string path, List<string> objects)
    {
        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new int[objects.Count];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i] = sb.Length;
            sb.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xrefStart = sb.Length;
        sb.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            sb.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }
        sb.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size {objects.Count + 1}/Root 1 0 R>>\nstartxref\n{xrefStart}\n%%EOF\n");
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(sb.ToString()));
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr hWnd, out uint crKey, out byte bAlpha, out uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    private static T GetField<T>(object target, string name) where T : class
        => (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static void RunOnStaThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
