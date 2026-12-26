using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Layout;
using CyberPDF.Common.Settings;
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
                var smoothField = typeof(SettingsDialog).GetField("_bodySmooth", BindingFlags.Instance | BindingFlags.NonPublic)!;
                var smooth = (SmoothScrollPhysics)smoothField.GetValue(dialog)!;

                var smallArgs = new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -30);
                wheelMethod.Invoke(dialog, [dialog, smallArgs]);
                Assert.True(smallArgs.Handled);
                var smallOffset = (int)offsetField.GetValue(dialog)!;
                var smallTarget = smooth.Target;
                Assert.False(smooth.IsActive);

                selectSection.Invoke(dialog, [1]);
                var fullArgs = new HandledMouseEventArgs(MouseButtons.None, 0, 10, 10, -120);
                wheelMethod.Invoke(dialog, [dialog, fullArgs]);
                Assert.True(fullArgs.Handled);
                var fullOffset = (int)offsetField.GetValue(dialog)!;
                var fullTarget = smooth.Target;
                Assert.True(smooth.IsActive);

                Assert.True(smallOffset > 0 && fullOffset > 0 && fullTarget > smallTarget,
                    $"Expected proportional wheel target: small={smallOffset}/{smallTarget}, full={fullOffset}/{fullTarget}.");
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
}
