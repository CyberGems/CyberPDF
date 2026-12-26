using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Layout;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class SmoothScrollTests
{
    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];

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

    [Fact]
    public void SmoothScrollPhysicsAccumulatesConvergesAndClamps()
    {
        var smooth = new SmoothScrollPhysics(timeConstantMs: 55.0);
        Assert.False(smooth.IsActive);

        var first = smooth.AddImpulse(120, currentPosition: 0, min: 0, max: 500);
        Assert.True(first > 0 && first < 120);
        Assert.True(smooth.IsActive);

        var second = smooth.AddImpulse(120, currentPosition: first, min: 0, max: 500);
        Assert.Equal(240.0, smooth.Target, 3);
        Assert.True(second > first);

        // Converges smoothly to exact target within ~250-450 ms of 16 ms frames.
        var pos = second;
        for (var i = 0; i < 30 && smooth.IsActive; i++)
        {
            pos = smooth.Step(16.0, min: 0, max: 500);
        }
        Assert.False(smooth.IsActive);
        Assert.Equal(240, pos);

        // Clamps cleanly to upper and lower bounds.
        smooth.AddImpulse(1000, currentPosition: pos, min: 0, max: 500);
        Assert.Equal(500.0, smooth.Target, 3);
        smooth.Sync(500);
        Assert.False(smooth.IsActive);
        Assert.Equal(500.0, smooth.Current, 3);

        // Precision touchpad immediate impulse snaps directly with no timer needed.
        var snapped = smooth.AddImpulse(-25, currentPosition: 500, min: 0, max: 500, immediate: true);
        Assert.Equal(475, snapped);
        Assert.False(smooth.IsActive);
    }

    [Fact]
    public void SettingsDialogDisablesCompositedStyleAndHandlesWheelProportionally()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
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

                var createParamsProp = typeof(Control).GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var cp = (CreateParams)createParamsProp.GetValue(dialog)!;
                Assert.Equal(0, cp.ExStyle & 0x02000000);

                // Body labels are painted directly on _bodyPanel to avoid smearing child HWNDs during scroll.
                var bodyPanel = (BufferedPanel)typeof(SettingsDialog)
                    .GetField("_bodyPanel", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                Assert.DoesNotContain(bodyPanel.Controls.Cast<Control>(), c => c is Label);

                var paintedLabels = (HashSet<Label>)typeof(SettingsDialog)
                    .GetField("_paintedBodyLabels", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                Assert.NotEmpty(paintedLabels);

                // Ensure section 1 genuinely overflows regardless of test runner DPI.
                var heights = (int[])typeof(SettingsDialog)
                    .GetField("_sectionContentHeights", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                heights[1] = Math.Max(heights[1], 1800);

                var selectSection = typeof(SettingsDialog).GetMethod("SelectSection", BindingFlags.Instance | BindingFlags.NonPublic)!;
                selectSection.Invoke(dialog, [1]);
                Application.DoEvents();

                var scrollBar = (ThinScrollBar)typeof(SettingsDialog)
                    .GetField("_bodyScrollBar", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                Assert.True(scrollBar.Visible);

                var wheelMethod = typeof(SettingsDialog).GetMethod("BodyMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var offsetField = typeof(SettingsDialog).GetField("_bodyScrollOffset", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var cacheField = typeof(SettingsDialog).GetField("_bodyLayerCache", BindingFlags.Instance | BindingFlags.NonPublic)!;

                var smallArgs = new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -30);
                wheelMethod.Invoke(dialog, [dialog, smallArgs]);
                Assert.True(smallArgs.Handled);
                var smallOffset = (int)offsetField.GetValue(dialog)!;
                using (var probe = new Bitmap(Math.Max(1, bodyPanel.Width), Math.Max(1, bodyPanel.Height)))
                {
                    bodyPanel.DrawToBitmap(probe, new Rectangle(0, 0, probe.Width, probe.Height));
                }
                var initialCache = Assert.IsType<Bitmap>(cacheField.GetValue(dialog));
                Assert.Equal(System.Drawing.Imaging.PixelFormat.Format32bppRgb, initialCache.PixelFormat);

                selectSection.Invoke(dialog, [1]);
                using (var probe = new Bitmap(Math.Max(1, bodyPanel.Width), Math.Max(1, bodyPanel.Height)))
                {
                    bodyPanel.DrawToBitmap(probe, new Rectangle(0, 0, probe.Width, probe.Height));
                }
                var sectionCache = Assert.IsType<Bitmap>(cacheField.GetValue(dialog));
                var fullArgs = new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -120);
                wheelMethod.Invoke(dialog, [dialog, fullArgs]);
                Assert.True(fullArgs.Handled);
                var fullOffset = (int)offsetField.GetValue(dialog)!;
                using (var probe = new Bitmap(Math.Max(1, bodyPanel.Width), Math.Max(1, bodyPanel.Height)))
                {
                    bodyPanel.DrawToBitmap(probe, new Rectangle(0, 0, probe.Width, probe.Height));
                }
                var reusedCache = Assert.IsType<Bitmap>(cacheField.GetValue(dialog));
                Assert.Same(sectionCache, reusedCache);

                Assert.True(smallOffset > 0 && fullOffset > smallOffset,
                    $"Expected direct proportional wheel scroll: small={smallOffset}, full={fullOffset}.");

                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    dialog.RefreshContentForTest();
                    selectSection.Invoke(dialog, [0]);
                    wheelMethod.Invoke(dialog, [dialog, new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -120)]);
                    Application.DoEvents();
                    using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                    dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
                }

                // Confirm DeferWindowPos uses SWP_NOCOPYBITS so Win32 never blits stale text pixels.
                var repoDir = new DirectoryInfo(AppContext.BaseDirectory);
                while (repoDir is not null && !File.Exists(Path.Combine(repoDir.FullName, "CyberPDF.slnx")))
                {
                    repoDir = repoDir.Parent;
                }
                Assert.NotNull(repoDir);
                var settingsSource = File.ReadAllText(Path.Combine(repoDir!.FullName, "src/CyberPDF.UI/Controls/SettingsDialog.cs"));
                Assert.Contains("SwpNoCopyBits = 0x0100", settingsSource);
                Assert.Contains("SwpNoCopyBits", settingsSource);

                dialog.Close();
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void TabStripReservesSpaceForUnsavedDotAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            try
            {
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var strip = new TabStrip { Size = new Size(700, 32) };
                    strip.SetTabs(
                        [
                            new DocumentTabItem("k1", "Saved.pdf", @"C:\docs\Saved.pdf", IsUnsaved: false),
                            new DocumentTabItem("k2", "Merged document", @"C:\temp\merged.pdf", IsUnsaved: true),
                        ],
                        activeIndex: 1);
                    using var bmp = new Bitmap(strip.Width, strip.Height);
                    strip.DrawToBitmap(bmp, new Rectangle(0, 0, strip.Width, strip.Height));

                    var textRects = (List<Rectangle>)typeof(TabStrip)
                        .GetField("_textRects", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .GetValue(strip)!;
                    var closeRects = (List<Rectangle>)typeof(TabStrip)
                        .GetField("_closeRects", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .GetValue(strip)!;

                    var savedGap = closeRects[0].Left - textRects[0].Right;
                    var unsavedGap = closeRects[1].Left - textRects[1].Right;
                    Assert.True(
                        unsavedGap > savedGap + 4,
                        $"Expected unsaved tab text gap ({unsavedGap}) to reserve space for dot beyond saved gap ({savedGap}) in {theme}.");
                }
            }
            finally
            {
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void MergeDocumentsDialogEmptyStateRendersQuickActionAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.Spanish;
                using var engine = new PdfEngine(8 * 1024 * 1024);
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var dialog = new MergeDocumentsDialog(engine, [], initialPaths: []);
                    var rect = dialog.EmptyActionRectForTest;
                    Assert.True(rect.Width > 0 && rect.Height > 0);
                    using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                    dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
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
    public void SidePanelUsesSmoothWheelScrollingInThumbnailsAndBookmarks()
    {
        RunOnSta(() =>
        {
            using var engine = new PdfEngine(8 * 1024 * 1024);
            using var panel = new SidePanel(engine) { Size = new Size(190, 260) };
            panel.CreateControl();

            // Populate thumbnail slots via reflection so no PDF file is required.
            var thumbType = typeof(SidePanel).GetNestedType("ThumbnailSlot", BindingFlags.NonPublic)!;
            var thumbs = (IList)typeof(SidePanel)
                .GetField("_thumbnails", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(panel)!;
            for (var i = 0; i < 10; i++)
            {
                thumbs.Add(Activator.CreateInstance(thumbType, i, 120)!);
            }

            var updateScroll = typeof(SidePanel).GetMethod("UpdateScrollBar", BindingFlags.Instance | BindingFlags.NonPublic)!;
            updateScroll.Invoke(panel, null);

            var scroll = (ThinScrollBar)typeof(SidePanel)
                .GetField("_scroll", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(panel)!;
            var smooth = (SmoothScrollPhysics)typeof(SidePanel)
                .GetField("_smooth", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(panel)!;
            var onWheel = typeof(SidePanel).GetMethod("OnMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;

            Assert.True(scroll.Visible);
            var wheelDown = new HandledMouseEventArgs(MouseButtons.None, 0, 20, 80, -120);
            onWheel.Invoke(panel, [wheelDown]);
            Assert.True(wheelDown.Handled);
            Assert.True(scroll.Value > 0);
            Assert.True(smooth.IsActive);
            var thumbTarget = smooth.Target;
            Assert.True(thumbTarget > scroll.Value);

            var maxOffset = Math.Max(0, scroll.Maximum - scroll.LargeChange);
            var settled = 0;
            for (var i = 0; i < 30 && smooth.IsActive; i++)
            {
                settled = smooth.Step(16.0, 0, maxOffset);
            }
            Assert.False(smooth.IsActive);
            Assert.Equal((int)Math.Round(thumbTarget), settled);

            // Switch to bookmarks mode and populate enough rows to overflow.
            panel.SetTab(1);
            var bookmarks = (List<BookmarkEntry>)typeof(SidePanel)
                .GetField("_bookmarks", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(panel)!;
            for (var i = 0; i < 20; i++)
            {
                bookmarks.Add(new BookmarkEntry($"Section {i + 1}", i % 10, 0));
            }
            updateScroll.Invoke(panel, null);
            Assert.True(scroll.Visible);

            var bmWheel = new HandledMouseEventArgs(MouseButtons.None, 0, 20, 80, -120);
            onWheel.Invoke(panel, [bmWheel]);
            Assert.True(bmWheel.Handled);
            Assert.True(scroll.Value > 0);
            Assert.True(smooth.IsActive);
            Assert.True(smooth.Target > scroll.Value);
        });
    }

    [Fact]
    public void MergeDocumentsDialogDisablesCompositedStyleAndSmoothScrollsList()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var dialog = new MergeDocumentsDialog(engine, [], initialPaths: []);
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-4000, -4000);
                dialog.Show();
                Application.DoEvents();

                var createParamsProp = typeof(Control).GetProperty("CreateParams", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var cp = (CreateParams)createParamsProp.GetValue(dialog)!;
                Assert.Equal(0, cp.ExStyle & 0x02000000);

                // Populate enough items to overflow the list card without spawning disk probes.
                var itemType = typeof(MergeDocumentsDialog).GetNestedType("MergeItem", BindingFlags.NonPublic)!;
                var items = (IList)typeof(MergeDocumentsDialog)
                    .GetField("_items", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                var filePathProp = itemType.GetProperty("FilePath")!;
                for (var i = 0; i < 12; i++)
                {
                    var item = Activator.CreateInstance(itemType)!;
                    filePathProp.SetValue(item, $@"C:\docs\sample-{i + 1}.pdf");
                    items.Add(item);
                }

                typeof(MergeDocumentsDialog).GetMethod("UpdateState", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(dialog, null);
                var listScroll = (ThinScrollBar)typeof(MergeDocumentsDialog)
                    .GetField("_listScroll", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                var smooth = (SmoothScrollPhysics)typeof(MergeDocumentsDialog)
                    .GetField("_listSmooth", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                var offsetField = typeof(MergeDocumentsDialog)
                    .GetField("_scrollOffset", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var wheelMethod = typeof(MergeDocumentsDialog)
                    .GetMethod("ListCardMouseWheel", BindingFlags.Instance | BindingFlags.NonPublic)!;

                Assert.True(listScroll.Visible);
                var wheelArgs = new HandledMouseEventArgs(MouseButtons.None, 0, 20, 20, -120);
                wheelMethod.Invoke(dialog, [dialog, wheelArgs]);
                Assert.True(wheelArgs.Handled);
                var offset = (int)offsetField.GetValue(dialog)!;
                Assert.True(offset > 0);
                Assert.True(smooth.IsActive);
                Assert.True(smooth.Target > offset);
                dialog.Close();
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }

    [Fact]
    public void TabStripTooltipAndSwitcherDescribeUnsavedTabsAcrossLocalesAndThemes()
    {
        RunOnSta(() =>
        {
            var previousLanguage = Strings.Current;
            var previousTheme = Theme.CurrentTheme;
            try
            {
                foreach (var (lang, expectedTag) in new[] { (Languages.English, "Unsaved"), (Languages.Spanish, "Sin guardar") })
                {
                    Strings.Current = lang;
                    Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                    using var strip = new TabStrip { Size = new Size(760, 32) };
                    strip.SetTabs(
                        [
                            new DocumentTabItem("saved", "Doc.pdf", @"C:\docs\Doc.pdf", IsUnsaved: false),
                            new DocumentTabItem("unsaved-active", "Merged", @"C:\temp\m1.pdf", IsUnsaved: true),
                            new DocumentTabItem("unsaved-inactive", "Another", @"C:\temp\m2.pdf", IsUnsaved: true),
                            new DocumentTabItem("unsaved-long", "A very long merged document title that definitely truncates", @"C:\temp\m3.pdf", IsUnsaved: true),
                        ],
                        activeIndex: 1);
                    strip.RealizeLayoutForTest();

                    Assert.Equal((null, null), strip.ResolveHoverToolTip(0));
                    Assert.Equal((expectedTag, "Ctrl+S"), strip.ResolveHoverToolTip(1));
                    Assert.Equal((expectedTag, null), strip.ResolveHoverToolTip(2));
                    Assert.Equal(("A very long merged document title that definitely truncates · " + expectedTag, null), strip.ResolveHoverToolTip(3));
                }

                Strings.Current = Languages.Spanish;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var popup = new TabSwitcherPopup();
                    popup.SetChromeScale(1f);
                    popup.UpdateTabs(
                        [
                            new DocumentTabItem("saved", "Saved.pdf", @"C:\docs\Saved.pdf", IsUnsaved: false),
                            new DocumentTabItem("merged", "Documento combinado", Strings.Get("TabUnsavedTag"), IsUnsaved: true),
                        ],
                        activeIndex: 1);
                    using var bmp = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height);
                    popup.DrawToBitmap(bmp, popup.ClientRectangle);
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }
}
