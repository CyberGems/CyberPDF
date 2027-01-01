using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class ToolbarAndChromePolishTests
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

    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];
    private static readonly bool[] OpenStates = [false, true];

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    [Fact]
    public void SidePanelScrollBarStartsBelowTabHeaderAndLeftOfSplitter()
    {
        RunOnSta(() =>
        {
            using var engine = new PdfEngine(8 * 1024 * 1024);
            using var panel = new SidePanel(engine) { Size = new Size(190, 500) };
            panel.CreateControl();
            var scroll = Field<ThinScrollBar>(panel, "_scroll");

            Assert.Equal(34, scroll.Top);
            Assert.True(scroll.Right <= panel.ClientSize.Width - 5);
            Assert.Equal(panel.ClientSize.Height - 34, scroll.Height);
        });
    }

    [Fact]
    public void TabStripPositionsPlusButtonInlineWhenFittingAndAnchorsOnOverflow()
    {
        RunOnSta(() =>
        {
            using var strip = new TabStrip { Size = new Size(1000, 32) };
            var twoTabs = new[]
            {
                new DocumentTabItem("a", "One.pdf", @"C:\docs\One.pdf"),
                new DocumentTabItem("b", "Two.pdf", @"C:\docs\Two.pdf"),
            };
            strip.SetTabs(twoTabs, 0);
            strip.CreateControl();

            Assert.False(strip.IsOverflowingForTest);
            var lastTab = strip.TabRectForTest(1);
            var inlineAdd = strip.AddButtonRectForTest;
            var listBtn = strip.ListButtonRectForTest;
            var scale = strip.DeviceDpi > 0 ? strip.DeviceDpi / 96f : 1f;
            var expectedGap = (int)Math.Round(4 * scale);
            Assert.Equal(lastTab.Right + expectedGap, inlineAdd.Left);
            Assert.True(inlineAdd.Right < listBtn.Left - 50);

            strip.Size = new Size(500, 32);
            var tenTabs = Enumerable.Range(1, 10)
                .Select(i => new DocumentTabItem($"t{i}", $"Doc-{i}.pdf", $@"C:\docs\Doc-{i}.pdf"))
                .ToArray();
            strip.SetTabs(tenTabs, 0);

            // Force re-realization after SetTabs + Size change.
            using (var scratch = new Bitmap(strip.Width, strip.Height))
            {
                strip.DrawToBitmap(scratch, new Rectangle(0, 0, strip.Width, strip.Height));
            }
            Assert.True(strip.IsOverflowingForTest);
            Assert.True(strip.AddButtonRectForTest.Right < strip.ListButtonRectForTest.Left);
            Assert.True(strip.ListButtonRectForTest.Left - strip.AddButtonRectForTest.Right <= 12);
        });
    }

    [Fact]
    public void TabStripPlusButtonUsesADashedOutlineInsteadOfASolidTile()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            try
            {
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var strip = new TabStrip { Size = new Size(600, 32) };
                    strip.SetTabs([new DocumentTabItem("a", "One.pdf", @"C:\docs\One.pdf")], 0);
                    strip.CreateControl();
                    var add = strip.AddButtonRectForTest;
                    var scale = strip.DeviceDpi > 0 ? strip.DeviceDpi / 96f : 1f;
                    var interior = new Point(add.Left + (int)Math.Round(5 * scale), add.Top + add.Height / 2);

                    strip.SetHoverAddForTest(false);
                    using (var rest = new Bitmap(strip.Width, strip.Height))
                    {
                        strip.DrawToBitmap(rest, new Rectangle(0, 0, strip.Width, strip.Height));
                        Assert.Equal(Theme.Bg.ToArgb(), rest.GetPixel(interior.X, interior.Y).ToArgb());

                        // The top outline alternates between visible dashes and gaps.
                        var outline = Rectangle.Inflate(add, -(int)Math.Round(scale), -(int)Math.Round(scale));
                        var searchLeft = outline.Left + (int)Math.Round(8 * scale);
                        var searchRight = outline.Right - (int)Math.Round(8 * scale);
                        var sawDash = false;
                        var sawGap = false;
                        for (var x = searchLeft; x <= searchRight; x++)
                        {
                            var inked = false;
                            for (var y = Math.Max(0, outline.Top - 1); y <= Math.Min(strip.Height - 1, outline.Top + 2); y++)
                            {
                                if (rest.GetPixel(x, y).ToArgb() != Theme.Bg.ToArgb())
                                {
                                    inked = true;
                                    break;
                                }
                            }
                            if (inked) sawDash = true;
                            else sawGap = true;
                        }
                        Assert.True(sawDash, $"Plus outline should be visible in {theme}.");
                        Assert.True(sawGap, $"Plus outline should be dashed in {theme}.");
                    }

                    strip.SetHoverAddForTest(true);
                    using (var hover = new Bitmap(strip.Width, strip.Height))
                    {
                        strip.DrawToBitmap(hover, new Rectangle(0, 0, strip.Width, strip.Height));
                        Assert.NotEqual(Theme.Bg.ToArgb(), hover.GetPixel(interior.X, interior.Y).ToArgb());
                    }
                }
            }
            finally
            {
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void SidePanelResizeClampsAtTheMaximumWidth()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-panel-width-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var store = new SettingsStore(tempDir);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, store.Load(), store)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-4000, -4000),
                    Size = new Size(1600, 900),
                };
                window.Show();
                Application.DoEvents();
                typeof(MainWindow).GetMethod("ResizeSidePanel", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(window, [900]);
                var panel = Field<SidePanel>(window, "_sidePanel");
                var settings = Field<AppSettings>(window, "_settings");
                Assert.Equal(AppSettings.MaxSidePanelWidth, panel.Width);
                Assert.Equal(AppSettings.MaxSidePanelWidth, settings.SidePanelWidth);
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SearchFlyoutCollapsesCounterGapAndStaysCentered()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-search-flyout-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.English;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1100, 720),
                    };
                    window.Show();
                    Application.DoEvents();

                    var viewer = Field<Control>(window, "_viewer");
                    var searchBar = Field<Control>(window, "_searchBar");
                    var searchResults = Field<Label>(window, "_searchResults");
                    var searchNext = Field<Control>(window, "_searchNextButton");
                    viewer.Visible = true;
                    viewer.Size = new Size(900, 600);
                    searchBar.Visible = true;

                    var layoutMethod = typeof(MainWindow).GetMethod("LayoutSearchPill", BindingFlags.Instance | BindingFlags.NonPublic)!;

                    searchResults.Text = string.Empty;
                    layoutMethod.Invoke(window, null);
                    var emptyWidth = searchBar.Width;
                    Assert.False(searchResults.Visible);
                    Assert.InRange(Math.Abs((viewer.ClientSize.Width - searchBar.Width) / 2 - searchBar.Left), 0, 2);

                    searchResults.Text = "1 of 1";
                    layoutMethod.Invoke(window, null);
                    Assert.True(searchResults.Visible);
                    var width1 = searchBar.Width;
                    var nextLeft1 = searchNext.Left;
                    Assert.True(width1 > emptyWidth);
                    Assert.InRange(Math.Abs((viewer.ClientSize.Width - searchBar.Width) / 2 - searchBar.Left), 0, 2);

                    searchResults.Text = "12 of 120";
                    layoutMethod.Invoke(window, null);
                    Assert.Equal(width1, searchBar.Width);
                    Assert.Equal(nextLeft1, searchNext.Left);

                    searchResults.Text = Strings.Get("SearchNoResults");
                    layoutMethod.Invoke(window, null);
                    Assert.Equal(width1, searchBar.Width);
                    Assert.Equal(nextLeft1, searchNext.Left);
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SidePanelHandleIsAnchoredAndRendersAcrossAllThemes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-handle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1000, 700),
                    };
                    window.Show();
                    Application.DoEvents();

                    var viewer = Field<Control>(window, "_viewer");
                    var handle = Field<SidePanelHandle>(window, "_sidePanelHandle");
                    Assert.Same(viewer, handle.Parent);

                    viewer.Visible = true;
                    viewer.Size = new Size(800, 520);
                    handle.Visible = true;
                    typeof(MainWindow).GetMethod("PositionSidePanelHandle", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                    Assert.Equal(0, handle.Left);
                    Assert.InRange(Math.Abs((viewer.ClientSize.Height - handle.Height) / 2 - handle.Top), 0, 2);

                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        foreach (var open in OpenStates)
                        {
                            handle.IsPanelOpen = open;
                            using var bmp = new Bitmap(handle.Width, handle.Height);
                            handle.DrawToBitmap(bmp, handle.ClientRectangle);
                            Assert.True(bmp.Width > 0 && bmp.Height > 0);
                        }
                    }
                }
                finally
                {
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SidePanelHandleHoverUsesASoftFillAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            try
            {
                using var handle = new SidePanelHandle { Size = new Size(16, 96) };
                handle.CreateControl();
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    handle.IsPanelOpen = false;
                    handle.SetHoveredForTest(false);
                    using var rest = new Bitmap(handle.Width, handle.Height);
                    handle.DrawToBitmap(rest, handle.ClientRectangle);
                    handle.SetHoveredForTest(true);
                    using var hover = new Bitmap(handle.Width, handle.Height);
                    handle.DrawToBitmap(hover, handle.ClientRectangle);
                    Assert.NotEqual(rest.GetPixel(4, 20), hover.GetPixel(4, 20));
                    Assert.NotEqual(rest.GetPixel(8, 78), hover.GetPixel(8, 78));
                }
            }
            finally
            {
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void OnboardingUsesSuiteToggleSwitchesAndRendersAllStepsAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.Spanish;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    var settings = new AppSettings { Language = "es", RestoreSession = true, RememberPagePosition = false };
                    using var dialog = new OnboardingDialog(settings, true, _ => { }, _ => { }, _ => { }, () => { });
                    Assert.IsType<SettingsDialog.SettingsToggleSwitch>(Field<Control>(dialog, "_restoreBtn"));
                    Assert.IsType<SettingsDialog.SettingsToggleSwitch>(Field<Control>(dialog, "_rememberBtn"));
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(-4000, -4000);
                    dialog.Show();
                    Application.DoEvents();
                    for (var step = 0; step < 3; step++)
                    {
                        dialog.SelectStep(step);
                        Application.DoEvents();
                        using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                        dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);
                    }
                    dialog.Close();
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void ToolbarIconsRenderNonEmptyPixelsAcrossAllThemesAndDpis()
    {
        var kinds = Enum.GetValues<IconKind>().Where(kind => kind != IconKind.None).ToArray();

        foreach (var theme in AllThemes)
        {
            Theme.Apply(theme, AccentTints.Cyan);
            foreach (var size in new[] { 18, 27 })
            {
                foreach (var kind in kinds)
                {
                    using var bmp = new Bitmap(size, size);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Theme.Surface);
                        ThemePainter.PrepareHighQuality(g);
                        Icons.Draw(g, kind, new Rectangle(0, 0, size, size), Theme.Text, 1.45f);
                    }

                    var surfaceArgb = Theme.Surface.ToArgb();
                    var hasInk = false;
                    for (var y = 0; y < size && !hasInk; y++)
                    {
                        for (var x = 0; x < size; x++)
                        {
                            if (bmp.GetPixel(x, y).ToArgb() != surfaceArgb)
                            {
                                hasInk = true;
                                break;
                            }
                        }
                    }
                    Assert.True(hasInk, $"Icon {kind} rendered blank at {size}px in theme {theme}");
                }
            }
        }
    }

    [Fact]
    public void ToolbarOverflowLayoutHidesOverflowingControlsAndDropsDanglingSeparators()
    {
        var items = new ToolbarLayoutItem[]
        {
            new(60, false), // 0: Open
            new(34, false), // 1: SidePanel
            new(13, true),  // 2: sep
            new(34, false), // 3: ZoomOut
            new(34, false), // 4: ZoomIn
            new(13, true),  // 5: sep
            new(34, false), // 6: Search
            new(34, false), // 7: Print
        };

        // Full width: everything visible, no overflow.
        var full = ToolbarOverflowLayout.Compute(items, 400, 46);
        Assert.False(full.HasOverflow);
        Assert.Empty(full.OverflowIndices);
        Assert.All(full.VisibleFlags, Assert.True);

        // Available 220, overflow button 46 => budget 174.
        // Items 0 (60) + 1 (34) + sep 2 (13) + 3 (34) = 141 fits.
        // Next item 4 (34) => 175 > 174, so 4..7 overflow.
        // Sep 5 sits between hidden 4 and hidden 6, so it stays in the overflow menu.
        var partial = ToolbarOverflowLayout.Compute(items, 220, 46);
        Assert.True(partial.HasOverflow);
        Assert.Equal([true, true, true, true, false, false, false, false], partial.VisibleFlags);
        Assert.Equal([4, 5, 6, 7], partial.OverflowIndices);

        // Available 145, overflow button 46 => budget 99.
        // Items 0 (60) + 1 (34) = 94 fits. Sep 2 (13) + item 3 (34) = 141 > 99,
        // so sep 2 MUST NOT dangle on the visible bar and MUST NOT lead the overflow menu.
        var beforeSep = ToolbarOverflowLayout.Compute(items, 145, 46);
        Assert.True(beforeSep.HasOverflow);
        Assert.Equal([true, true, false, false, false, false, false, false], beforeSep.VisibleFlags);
        Assert.Equal([3, 4, 5, 6, 7], beforeSep.OverflowIndices);

        // Zero width: nothing visible, all non-dangling separators preserved inside menu.
        var zero = ToolbarOverflowLayout.Compute(items, 0, 46);
        Assert.True(zero.HasOverflow);
        Assert.All(zero.VisibleFlags, flag => Assert.False(flag));
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7], zero.OverflowIndices);
    }

    [Fact]
    public void MainWindowToolbarShowsOverflowButtonAtMinimumWidthAndExposesEveryHiddenAction()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-toolbar-overflow-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.Spanish;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1200, 720),
                    };
                    window.Show();
                    Application.DoEvents();

                    var toolbar = Field<Control>(window, "_toolbar");
                    var flow = Field<FlowLayoutPanel>(window, "_toolbarFlow");
                    var overflowHost = Field<Control>(window, "_toolbarOverflowHost");
                    var overflowButton = Field<ToolButton>(window, "_toolbarOverflowButton");
                    var totalButtons = flow.Controls.OfType<ToolButton>().Count();

                    Assert.False(overflowHost.Visible);
                    Assert.Equal(totalButtons, flow.Controls.OfType<ToolButton>().Count(b => b.Visible));
                    Assert.Empty(window.BuildToolbarOverflowItems());

                    // Shrink to minimum window width.
                    window.Width = window.MinimumSize.Width;
                    Application.DoEvents();

                    Assert.True(overflowHost.Visible);
                    Assert.True(overflowButton.Visible);

                    var visibleButtons = flow.Controls.OfType<ToolButton>().Where(b => b.Visible).ToList();
                    var hiddenButtons = flow.Controls.OfType<ToolButton>().Where(b => !b.Visible).ToList();
                    Assert.NotEmpty(hiddenButtons);
                    foreach (var btn in visibleButtons)
                    {
                        Assert.True(btn.Right <= flow.ClientSize.Width + 1, $"Visible button clipped: {btn.AccessibleName} ({btn.Right} > {flow.ClientSize.Width})");
                    }

                    var menuItems = window.BuildToolbarOverflowItems();
                    var actionItems = menuItems.Where(i => !string.IsNullOrEmpty(i.Text)).ToList();
                    Assert.Equal(hiddenButtons.Count, actionItems.Count);
                    Assert.True(toolbar.ClientSize.Width >= overflowHost.Width);

                    // No leading, trailing, or consecutive separators in the overflow menu.
                    Assert.False(string.IsNullOrEmpty(menuItems[0].Text));
                    Assert.False(string.IsNullOrEmpty(menuItems[^1].Text));
                    for (var i = 1; i < menuItems.Count; i++)
                    {
                        Assert.False(string.IsNullOrEmpty(menuItems[i - 1].Text) && string.IsNullOrEmpty(menuItems[i].Text));
                    }
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ToolbarOverflowAndMoreMenuToggleSuppressesReopenOnButtonDismiss()
    {
        Assert.True(MainWindow.ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason.AppClicked, cursorOverButton: true));
        Assert.False(MainWindow.ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason.AppClicked, cursorOverButton: false));
        Assert.False(MainWindow.ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason.ItemClicked, cursorOverButton: true));
        Assert.False(MainWindow.ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason.Keyboard, cursorOverButton: true));
        Assert.False(MainWindow.ShouldRecordMenuButtonDismiss(ToolStripDropDownCloseReason.CloseCalled, cursorOverButton: true));

        Assert.True(MainWindow.ShouldSuppressMenuReopen(nowTick: 1200, dismissedTick: 1000));
        Assert.True(MainWindow.ShouldSuppressMenuReopen(nowTick: 1400, dismissedTick: 1000));
        Assert.False(MainWindow.ShouldSuppressMenuReopen(nowTick: 1401, dismissedTick: 1000));
        Assert.False(MainWindow.ShouldSuppressMenuReopen(nowTick: 1200, dismissedTick: 0));
        Assert.False(MainWindow.ShouldSuppressMenuReopen(nowTick: 900, dismissedTick: 1000));

        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-menu-toggle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Strings.Current = Languages.Spanish;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(560, 480),
                    };
                    window.Show();
                    window.Width = window.MinimumSize.Width;
                    Application.DoEvents();

                    var overflowBtn = Field<ToolButton>(window, "_toolbarOverflowButton");
                    var moreBtn = Field<ToolButton>(window, "_moreButton");

                    window.ShowToolbarOverflowForTest();
                    Assert.NotNull(window.ActiveToolbarOverflowMenuForTest);
                    Assert.True(overflowBtn.IsActive);

                    window.ShowToolbarOverflowForTest();
                    Assert.Null(window.ActiveToolbarOverflowMenuForTest);
                    Assert.False(overflowBtn.IsActive);

                    window.ShowMoreMenuForTest();
                    Assert.NotNull(window.ActiveMoreMenuForTest);
                    Assert.True(moreBtn.IsActive);

                    window.ShowMoreMenuForTest();
                    Assert.Null(window.ActiveMoreMenuForTest);
                    Assert.False(moreBtn.IsActive);
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void MoreMenuAndHelpSubmenuFitAllSixLanguagesWithoutClipping()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-more-i18n-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            RunOnSta(() =>
            {
                var previousLanguage = Strings.Current;
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    var store = new SettingsStore(tempDir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store)
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(1000, 700),
                    };
                    window.Show();
                    Application.DoEvents();

                    const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                    foreach (var language in Languages.All)
                    {
                        Strings.Current = language;
                        using var menu = ThemedContextMenu.Create(window.BuildMoreMenuItems().ToArray());
                        ThemedContextMenu.ApplyNonTrayMetrics(menu);

                        void AssertMenuFits(ToolStripDropDownMenu target, string scope)
                        {
                            ThemedContextMenu.ApplyNonTrayMetrics(target);
                            var maxRequired = 0;
                            foreach (ToolStripItem item in target.Items)
                            {
                                if (item is not ToolStripMenuItem menuItem || string.IsNullOrEmpty(menuItem.Text))
                                {
                                    continue;
                                }
                                var labelW = TextRenderer.MeasureText(menuItem.Text, menuItem.Font, Size.Empty, flags).Width;
                                var gesture = (menuItem.Tag as ThemedContextMenu.MenuItemVisual)?.InputGestureText;
                                var gestureW = string.IsNullOrEmpty(gesture)
                                    ? 0
                                    : TextRenderer.MeasureText(gesture, menuItem.Font, Size.Empty, flags).Width;
                                var required = labelW + gestureW + 48;
                                if (required > maxRequired)
                                {
                                    maxRequired = required;
                                }
                                Assert.True(
                                    menuItem.Width >= required,
                                    $"{language.Code} {scope} item '{menuItem.Text}' width {menuItem.Width} < required {required}");
                            }
                            Assert.True(
                                target.MinimumSize.Width >= maxRequired,
                                $"{language.Code} {scope} menu MinimumSize.Width {target.MinimumSize.Width} < required {maxRequired}");
                        }

                        AssertMenuFits(menu, "More");
                        foreach (var sub in menu.Items.OfType<ToolStripMenuItem>().Where(i => i.HasDropDownItems))
                        {
                            if (sub.DropDown is ToolStripDropDownMenu subMenu)
                            {
                                AssertMenuFits(subMenu, $"More->{sub.Text}");
                            }
                        }
                    }
                }
                finally
                {
                    Strings.Current = previousLanguage;
                    Theme.Apply(previousTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
