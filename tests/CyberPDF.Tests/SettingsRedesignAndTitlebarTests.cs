using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SettingsRedesignAndTitlebarTests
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

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    private static void Click(Control control)
    {
        typeof(Control)
            .GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(control, [EventArgs.Empty]);
        Application.DoEvents();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CyberPDF.slnx")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new DirectoryNotFoundException("Could not locate CyberPDF.slnx");
    }

    [Fact]
    public void SettingsUsesThinScrollBarAndRendersAllSectionsAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            try
            {
                Strings.Current = Languages.English;
                var settings = new AppSettings { Language = "en" };
                using var dialog = new SettingsDialog(
                    settings,
                    theme => { settings.Theme = theme; Theme.Apply(theme); },
                    tint => { settings.AccentTint = tint; Theme.ApplyTint(tint); },
                    lang => { settings.Language = lang.Code; Strings.Current = lang; },
                    () => { });
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Application.DoEvents();

                var bodyPanel = Field<BufferedPanel>(dialog, "_bodyPanel");
                var bodyScrollBar = Field<ThinScrollBar>(dialog, "_bodyScrollBar");
                Assert.False(bodyPanel.AutoScroll);
                Assert.NotNull(bodyScrollBar);
                Assert.Equal(ScrollBarOrientation.Vertical, bodyScrollBar.Orientation);

                foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    dialog.RefreshContentForTest();
                    for (var section = 0; section < 4; section++)
                    {
                        dialog.SetActiveSectionForTest(section);
                        Application.DoEvents();
                        using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                        dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);
                    }
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint);
            }
        });
    }

    [Fact]
    public void SettingsToggleSwitchesPersistValuesAndExposeCheckButtonAccessibility()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            var saves = 0;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                var settings = new AppSettings
                {
                    Language = "en",
                    RestoreSession = true,
                    RememberPagePosition = false,
                };
                using var dialog = new SettingsDialog(
                    settings,
                    theme => { settings.Theme = theme; Theme.Apply(theme); },
                    tint => { settings.AccentTint = tint; Theme.ApplyTint(tint); },
                    lang => { settings.Language = lang.Code; Strings.Current = lang; },
                    () => saves++);
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Application.DoEvents();

                var restoreToggle = Assert.IsType<SettingsDialog.SettingsToggleSwitch>(dialog.MainControlForEntryForTest("general.restoreSession"));
                var navPanel = Field<BufferedPanel>(dialog, "_navPanel");
                var searchHost = Field<BufferedPanel>(dialog, "_searchHost");
                var savedPill = Field<BufferedPanel>(dialog, "_autosavePill");
                Assert.Same(navPanel, searchHost.Parent);
                Assert.False(savedPill.Visible);

                Assert.Equal(AccessibleRole.CheckButton, restoreToggle.AccessibleRole);
                Assert.True(restoreToggle.Checked);
                Assert.True((restoreToggle.AccessibilityObject.State & AccessibleStates.Checked) != 0);

                Click(restoreToggle);
                Assert.False(settings.RestoreSession);
                Assert.False(restoreToggle.Checked);
                Assert.Equal(1, saves);
                Assert.True(savedPill.Visible);
                Assert.Equal("Saved", Strings.Get("AutosavePill", Languages.English));
                Assert.Equal("Guardado", Strings.Get("AutosavePill", Languages.Spanish));

                var rememberToggle = Assert.IsType<SettingsDialog.SettingsToggleSwitch>(dialog.MainControlForEntryForTest("general.rememberPage"));
                Assert.False(rememberToggle.Checked);
                Click(rememberToggle);
                Assert.True(settings.RememberPagePosition);
                Assert.True(rememberToggle.Checked);
                Assert.Equal(2, saves);
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint);
            }
        });
    }

    [Fact]
    public void SecondaryModalsUseSuiteChromeAndRenderAcrossAllThemes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-modal-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                var previousTint = Theme.CurrentTint;
                try
                {
                    Strings.Current = Languages.English;
                    var pdfPath = PdfWriter.Write(Path.Combine(tempDir, "properties.pdf"), pages: 1);
                    using var document = PdfDocument.Open(pdfPath).Document!;
                    var metadata = new PdfMetadata("Quarterly Report", "CyberGems", null, null, null);
                    foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        using var toggleOn = new SettingsDialog.SettingsToggleSwitch { Checked = true, Size = new Size(50, 30), BackColor = Theme.Surface };
                        using var toggleOff = new SettingsDialog.SettingsToggleSwitch { Checked = false, Size = new Size(50, 30), BackColor = Theme.Surface };
                        using var onBmp = new Bitmap(50, 30);
                        using var offBmp = new Bitmap(50, 30);
                        toggleOn.DrawToBitmap(onBmp, new Rectangle(0, 0, 50, 30));
                        toggleOff.DrawToBitmap(offBmp, new Rectangle(0, 0, 50, 30));
                        var toggleDiffers = false;
                        for (var y = 0; y < onBmp.Height && !toggleDiffers; y++)
                        {
                            for (var x = 0; x < onBmp.Width; x++)
                            {
                                if (onBmp.GetPixel(x, y).ToArgb() != offBmp.GetPixel(x, y).ToArgb())
                                {
                                    toggleDiffers = true;
                                    break;
                                }
                            }
                        }
                        Assert.True(toggleDiffers, "Checked and unchecked toggle switches render differently.");

                        using var pwd = new PasswordDialog("Quarterly-Report.pdf", wrongPassword: true);
                        Assert.Equal(AutoScaleMode.None, pwd.AutoScaleMode);
                        Assert.Equal(FormBorderStyle.None, pwd.FormBorderStyle);
                        Assert.Equal(AccessibleRole.Dialog, pwd.AccessibleRole);
                        pwd.StartPosition = FormStartPosition.Manual;
                        pwd.Location = new Point(-4000, -4000);
                        pwd.Show();
                        Application.DoEvents();
                        using var pwdBmp = new Bitmap(pwd.ClientSize.Width, pwd.ClientSize.Height);
                        pwd.DrawToBitmap(pwdBmp, pwd.ClientRectangle);
                        Assert.True(pwdBmp.Width > 0 && pwdBmp.Height > 0);
                        pwd.Close();

                        using var props = new DocumentPropertiesDialog(document, metadata, "Quarterly-Report.pdf");
                        Assert.Equal(AutoScaleMode.None, props.AutoScaleMode);
                        Assert.Equal(FormBorderStyle.None, props.FormBorderStyle);
                        Assert.Equal(AccessibleRole.Dialog, props.AccessibleRole);
                        props.StartPosition = FormStartPosition.Manual;
                        props.Location = new Point(-4000, -4000);
                        props.Show();
                        Application.DoEvents();
                        using var propsBmp = new Bitmap(props.ClientSize.Width, props.ClientSize.Height);
                        props.DrawToBitmap(propsBmp, props.ClientRectangle);
                        Assert.True(propsBmp.Width > 0 && propsBmp.Height > 0);
                        props.Close();
                    }
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme, previousTint);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TitlebarHostsSettingsDirectlyAndMoreMenuConsolidatesActions()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                try
                {
                    Strings.Current = Languages.English;
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store);
                    var titleBar = Field<Control>(window, "_titleBar");
                    var toolbar = Field<Control>(window, "_toolbar");
                    var themeBtn = Field<ToolButton>(window, "_themeButton");
                    var settingsBtn = Field<ToolButton>(window, "_settingsButton");
                    var moreBtn = Field<ToolButton>(window, "_moreButton");

                    Assert.Same(titleBar, themeBtn.Parent);
                    Assert.Same(titleBar, settingsBtn.Parent);
                    Assert.Same(titleBar, moreBtn.Parent);
                    Assert.NotSame(toolbar, settingsBtn.Parent);

                    var items = window.BuildMoreMenuItems();
                    Assert.Equal(Strings.Get("TrayDonate"), items[0].Text);
                    Assert.True(items[0].HeartAccent);
                    Assert.Equal(IconKind.Heart, items[0].Icon);
                    Assert.Equal(Strings.Get("ExitApp"), items[^1].Text);
                    Assert.Equal(IconKind.Power, items[^1].Icon);
                    Assert.True(items[^1].Danger);
                    Assert.DoesNotContain(items, i => i.Text == Strings.Get("ReloadDocument"));
                    Assert.Contains(items, i => i.Text == Strings.Get("DocumentProperties"));
                    Assert.Contains(items, i => i.Text == Strings.Get("MergeDocuments"));
                    Assert.Contains(items, i => i.Text == Strings.Get("ExtractPages") && i.Icon == IconKind.PageExtract);
                    Assert.Contains(items, i => i.Text == Strings.Get("SaveAs"));
                    Assert.Contains(items, i => i.Text == Strings.Get("Print"));
                    Assert.Contains(items, i => i.Text == Strings.Get("CloseDocument"));
                    Assert.DoesNotContain(items, i => i.Text == Strings.Get("Language"));
                    Assert.DoesNotContain(items, i => i.Text == Strings.Get("Settings"));
                    var help = Assert.Single(items, i => i.Text == Strings.Get("TrayHelp"));
                    Assert.NotNull(help.Children);
                    Assert.Equal(window.BuildMoreHelpItems().Count, help.Children!.Count);
                }
                finally
                {
                    Strings.Current = previousLanguage;
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LanguageLivesAtTopOfGeneralAndAppearanceKeepsThemeTintAndIntensity()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            var previousIntensity = Theme.CurrentIntensity;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan, AccentTints.DefaultIntensity);
                var settings = new AppSettings { Language = "en" };
                using var dialog = new SettingsDialog(
                    settings,
                    theme => { settings.Theme = theme; Theme.Apply(theme, settings.AccentTint, settings.ColorIntensity); },
                    tint => { settings.AccentTint = tint; Theme.Apply(settings.Theme, tint, settings.ColorIntensity); },
                    lang => { settings.Language = lang.Code; Strings.Current = lang; },
                    () => { });
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Application.DoEvents();

                var sectionOf = Field<Dictionary<Control, int>>(dialog, "_sectionOf");
                var logicalBounds = Field<Dictionary<Control, Rectangle>>(dialog, "_logicalBounds");
                var langControl = dialog.MainControlForEntryForTest("general.language");
                var restoreControl = dialog.MainControlForEntryForTest("general.restoreSession");
                var themeControl = dialog.MainControlForEntryForTest("appearance.theme");
                var tintControl = dialog.MainControlForEntryForTest("appearance.accentTint");
                var intensityControl = dialog.MainControlForEntryForTest("appearance.accentIntensity");

                Assert.NotNull(langControl);
                Assert.NotNull(restoreControl);
                Assert.NotNull(intensityControl);
                Assert.Equal(0, sectionOf[langControl!]);
                Assert.Equal(0, sectionOf[restoreControl!]);
                Assert.True(logicalBounds[langControl].Top < logicalBounds[restoreControl].Top);
                Assert.Equal(1, sectionOf[themeControl!]);
                Assert.Equal(1, sectionOf[tintControl!]);
                Assert.Equal(1, sectionOf[intensityControl!]);
                Assert.True(logicalBounds[tintControl!].Bottom < logicalBounds[intensityControl!].Top,
                    "the accent intensity slider sits below the tint row");
                Assert.DoesNotContain(sectionOf, pair => pair.Value == 1 && pair.Key == langControl);
                Assert.Null(dialog.MainControlForEntryForTest("appearance.language"));
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme, previousTint, previousIntensity);
            }
        });
    }

    [Fact]
    public void ModalsDoNotBlockOnDwmFlush()
    {
        // Banned-API contract: DwmWindow.Flush remains available for diagnostics,
        // but no modal path may block on it while opening. The source scan is the
        // guard because the failure mode is a call site, not a return value.
        var root = RepoRoot();
        var files = new[]
        {
            "src/CyberPDF.UI/Services/ModalBackdrop.cs",
            "src/CyberPDF.UI/Controls/SettingsDialog.cs",
            "src/CyberPDF.UI/Controls/AboutDialog.cs",
            "src/CyberPDF.UI/Controls/KeyboardShortcutsDialog.cs",
            "src/CyberPDF.UI/Controls/DocumentPropertiesDialog.cs",
            "src/CyberPDF.UI/Controls/PasswordDialog.cs",
            "src/CyberPDF.UI/Controls/CloseConfirmDialog.cs",
            "src/CyberPDF.UI/Controls/OnboardingDialog.cs",
        };
        foreach (var relative in files)
        {
            var source = File.ReadAllText(Path.Combine(root, relative));
            Assert.DoesNotContain("DwmWindow.Flush(", source);
        }
        Assert.Contains("ModalBackdrop.RevealWithDialog(this);", File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/Controls/CloseConfirmDialog.cs")));
        Assert.Contains("ModalBackdrop.RevealWithDialog(this);", File.ReadAllText(Path.Combine(root, "src/CyberPDF.UI/Controls/OnboardingDialog.cs")));
    }

    [Fact]
    public void ThinScrollBarBlendsWithHostBackColorAndTrackColorAcrossThemes()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            var previousTint = Theme.CurrentTint;
            try
            {
                foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var bar = new ThinScrollBar
                    {
                        Size = new Size(10, 120),
                        Maximum = 400,
                        LargeChange = 100,
                        BackColor = Theme.Surface,
                    };
                    using (var bmp = new Bitmap(10, 120))
                    {
                        bar.DrawToBitmap(bmp, new Rectangle(0, 0, 10, 120));
                        Assert.Equal(Theme.Surface.ToArgb(), bmp.GetPixel(0, 118).ToArgb());
                    }

                    bar.BackColor = Theme.Bg;
                    using (var bmp = new Bitmap(10, 120))
                    {
                        bar.DrawToBitmap(bmp, new Rectangle(0, 0, 10, 120));
                        Assert.Equal(Theme.Bg.ToArgb(), bmp.GetPixel(0, 118).ToArgb());
                    }

                    bar.TrackColor = Theme.Canvas;
                    using (var bmp = new Bitmap(10, 120))
                    {
                        bar.DrawToBitmap(bmp, new Rectangle(0, 0, 10, 120));
                        Assert.Equal(Theme.Canvas.ToArgb(), bmp.GetPixel(0, 118).ToArgb());
                    }
                }
            }
            finally
            {
                Theme.Apply(previousTheme, previousTint);
            }
        });
    }
}
