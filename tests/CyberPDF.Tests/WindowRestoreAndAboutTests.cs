using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class WindowRestoreAndAboutTests
{
    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }
    [Theory]
    [InlineData(FormWindowState.Maximized, false, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Maximized, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Normal, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Minimized, true, FormWindowState.Maximized)]
    [InlineData(FormWindowState.Normal, false, FormWindowState.Normal)]
    [InlineData(FormWindowState.Minimized, false, FormWindowState.Normal)]
    public void ResolveRestoreWindowStatePreservesMaximizedState(
        FormWindowState trackedBeforeMinimize,
        bool placementRestoreToMaximized,
        FormWindowState expected)
    {
        var actual = MainWindow.ResolveRestoreWindowState(trackedBeforeMinimize, placementRestoreToMaximized);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void AboutDialogCollapsesSuiteSectionWhenDisabled()
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(AppTheme.Default, AccentTints.Cyan);
            using var withSuite = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            using var withoutSuite = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: false);

            Assert.True(
                withoutSuite.ClientSize.Height < withSuite.ClientSize.Height,
                $"Expected height without suite ({withoutSuite.ClientSize.Height}) < with suite ({withSuite.ClientSize.Height}).");
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Theory]
    [InlineData(AppTheme.Default)]
    [InlineData(AppTheme.Gray)]
    [InlineData(AppTheme.Light)]
    public void AboutDialogRendersCleanlyInAllThemes(AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var dialog = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            Assert.True(dialog.ClientSize.Width > 300);
            Assert.True(dialog.ClientSize.Height > 300);

            using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            dialog.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Theory]
    [InlineData("available", AppTheme.Default)]
    [InlineData("available", AppTheme.Gray)]
    [InlineData("available", AppTheme.Light)]
    [InlineData("uptodate", AppTheme.Default)]
    [InlineData("uptodate", AppTheme.Gray)]
    [InlineData("uptodate", AppTheme.Light)]
    [InlineData("checking", AppTheme.Default)]
    [InlineData("error", AppTheme.Default)]
    public void AboutDialogProbeUpdateStatesExpandAndRenderCleanly(string state, AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var dialog = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            var idleHeight = dialog.ClientSize.Height;

            dialog.ApplyProbeUpdateState(state);
            Assert.True(
                dialog.ClientSize.Height > idleHeight,
                $"Expected state '{state}' height ({dialog.ClientSize.Height}) > idle ({idleHeight}).");

            using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            dialog.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Theory]
    [InlineData(AppTheme.Default)]
    [InlineData(AppTheme.Gray)]
    [InlineData(AppTheme.Light)]
    public void CloseConfirmDialogRendersCleanlyInAllThemes(AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var dialog = new CloseConfirmDialog();
            Assert.True(dialog.ClientSize.Width > 300);
            Assert.True(dialog.ClientSize.Height > 200);

            using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            dialog.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Theory]
    [InlineData(AppTheme.Default)]
    [InlineData(AppTheme.Gray)]
    [InlineData(AppTheme.Light)]
    public void KeyboardShortcutsDialogRendersCleanlyInAllThemes(AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var dialog = new KeyboardShortcutsDialog();
            Assert.True(dialog.ClientSize.Width > 400);
            Assert.True(dialog.ClientSize.Height > 300);

            using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
            dialog.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));

            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Fact]
    public void MainWindowDoesNotUseCompositedOrSetRedrawHacks()
    {
        var forbidden = new[] { "WsExComposited", "SetComposited", "RunCompositedTransition", "WmSetRedraw" };
        var flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var types = new List<Type> { typeof(MainWindow) };
        for (var index = 0; index < types.Count; index++)
        {
            types.AddRange(types[index].GetNestedTypes(flags));
        }
        foreach (var type in types)
        {
            foreach (var member in type.GetMembers(flags))
            {
                Assert.DoesNotContain(
                    forbidden,
                    token => member.Name.Contains(token, StringComparison.OrdinalIgnoreCase));
            }
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-composited-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var store = new SettingsStore(tempDir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store);
                var createParams = (CreateParams)typeof(Control)
                    .GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(window)!;
                Assert.Equal(0, createParams.ExStyle & 0x02000000);
                Assert.NotEqual(0, createParams.Style & 0x02000000);
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Theory]
    [InlineData(AppTheme.Default)]
    [InlineData(AppTheme.Gray)]
    [InlineData(AppTheme.Light)]
    public void AboutDialogAutoCheckStartsInCheckingStateWithExpandedHeight(AppTheme theme)
    {
        var prevTheme = Theme.CurrentTheme;
        var prevTint = Theme.CurrentTint;
        try
        {
            Theme.Apply(theme, AccentTints.Cyan);
            using var idle = new AboutDialog(autoCheckUpdates: false, showSuiteRecommendations: true);
            using var autoCheck = new AboutDialog(autoCheckUpdates: true, showSuiteRecommendations: true);

            Assert.True(
                autoCheck.ClientSize.Height > idle.ClientSize.Height,
                $"Expected autoCheck height ({autoCheck.ClientSize.Height}) > idle ({idle.ClientSize.Height}).");

            using var bmp = new Bitmap(autoCheck.ClientSize.Width, autoCheck.ClientSize.Height);
            autoCheck.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
            var centerPixel = bmp.GetPixel(bmp.Width / 2, bmp.Height / 2);
            Assert.Equal(255, centerPixel.A);
        }
        finally
        {
            Theme.Apply(prevTheme, prevTint);
        }
    }

    [Fact]
    public void MenuUpdateCheckRoutesThroughAboutDialogWithoutNativeMessageBox()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-update-routing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var previousLanguage = Strings.Current;
        var previousTheme = Theme.CurrentTheme;
        var previousTint = Theme.CurrentTint;
        try
        {
            RunOnSta(() =>
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                var store = new SettingsStore(tempDir);
                var settings = store.Load();
                settings.OnboardingCompleted = true;
                settings.AutoCheckForUpdates = false;
                settings.CloseBehavior = CloseBehaviors.Quit;
                store.Save(settings);

                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(900, 600),
                };
                window.Show();
                Application.DoEvents();

                AboutDialog? opened = null;
                var openedWithSuiteChrome = false;
                using var timer = new System.Windows.Forms.Timer { Interval = 50 };
                timer.Tick += (_, _) =>
                {
                    if (opened is not null)
                    {
                        return;
                    }
                    opened = Application.OpenForms.OfType<AboutDialog>().FirstOrDefault();
                    if (opened is not null)
                    {
                        openedWithSuiteChrome = opened.AutoScaleMode == AutoScaleMode.None
                            && opened.FormBorderStyle == FormBorderStyle.None;
                        opened.Close();
                    }
                };
                timer.Start();
                var checkUpdates = window.BuildMoreHelpItems()
                    .Single(item => item.Text == Strings.Get("TrayCheckUpdates"));
                Assert.NotNull(checkUpdates.Action);
                checkUpdates.Action!.Invoke();
                timer.Stop();

                Assert.NotNull(opened);
                Assert.True(openedWithSuiteChrome);
                window.Close();
            });
        }
        finally
        {
            Strings.Current = previousLanguage;
            Theme.Apply(previousTheme, previousTint);
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryResolveStoredBoundsClampsOffScreenAndPreservesSecondaryMonitor()
    {
        var areas = new[]
        {
            new Rectangle(0, 0, 1920, 1032),
            new Rectangle(-1811, 0, 1811, 1080),
        };

        var ok = MainWindow.TryResolveStoredBounds(-1811, 304, 1811, 967, areas, out var resolved);
        Assert.True(ok);
        Assert.Equal(new Rectangle(-1811, 113, 1811, 967), resolved);

        var disconnected = MainWindow.TryResolveStoredBounds(5000, 100, 1000, 700, areas, out _);
        Assert.False(disconnected);

        var tooSmall = MainWindow.TryResolveStoredBounds(100, 100, 400, 300, areas, out _);
        Assert.False(tooSmall);
    }

    [Fact]
    public void ComputeWindowPersistencePreservesMaximizedWhenMinimizedAndUsesLastNormalBounds()
    {
        var lastNormal = new Rectangle(-1600, 120, 1280, 820);
        var (maximized, bounds) = MainWindow.ComputeWindowPersistence(
            FormWindowState.Minimized,
            new Rectangle(-32000, -32000, 160, 28),
            lastNormal,
            Rectangle.Empty,
            FormWindowState.Maximized,
            placementRestoreToMaximized: false);

        Assert.True(maximized);
        Assert.Equal(lastNormal, bounds);

        var (normalMaximized, normalBounds) = MainWindow.ComputeWindowPersistence(
            FormWindowState.Normal,
            new Rectangle(100, 80, 1024, 720),
            lastNormal,
            Rectangle.Empty,
            FormWindowState.Maximized,
            placementRestoreToMaximized: false);

        Assert.False(normalMaximized);
        Assert.Equal(new Rectangle(100, 80, 1024, 720), normalBounds);
    }

    [Theory]
    [InlineData("de")]
    [InlineData("en")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("it")]
    [InlineData("pt-BR")]
    public void AboutDescDoesNotMentionPdfiumInAnyShippedLocale(string locale)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        string? repoRoot = null;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "CyberPDF.slnx")))
            {
                repoRoot = dir.FullName;
                break;
            }
            dir = dir.Parent;
        }
        Assert.NotNull(repoRoot);

        var path = Path.Combine(repoRoot!, "src", "CyberPDF.Common", "I18n", "Locales", $"{locale}.json");
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var aboutDesc = doc.RootElement.GetProperty("AboutDesc").GetString();
        Assert.False(string.IsNullOrWhiteSpace(aboutDesc));
        Assert.DoesNotContain("PDFium", aboutDesc!, StringComparison.OrdinalIgnoreCase);
    }
}
