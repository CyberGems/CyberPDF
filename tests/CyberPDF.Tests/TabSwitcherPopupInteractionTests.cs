using System.Runtime.ExceptionServices;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class TabSwitcherPopupInteractionTests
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
    public void SearchBoxTextIsVisibleAndContrastingAcrossThemes()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            var previousLanguage = Strings.Current;
            try
            {
                Strings.Current = Languages.English;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var popup = new TabSwitcherPopup();
                    popup.SetChromeScale(1f);
                    popup.UpdateTabs(
                        [
                            new DocumentTabItem("a", "Horizon Report.pdf", @"C:\docs\Horizon Report.pdf"),
                            new DocumentTabItem("b", "Other.pdf", @"C:\docs\Other.pdf"),
                        ],
                        0);
                    popup.SetSearchTextForTest("Horizon");
                    Assert.Single(popup.RowsForTest);

                    var search = popup.SearchBoxForTest;
                    Assert.Equal(Theme.Text.ToArgb(), search.ForeColor.ToArgb());
                    Assert.Equal(Theme.Canvas.ToArgb(), search.BackColor.ToArgb());
                    Assert.True(ContrastRatio(search.ForeColor, search.BackColor) >= 4.5, $"Search text contrast too low in {theme}.");

                    using var bitmap = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height);
                    popup.DrawToBitmap(bitmap, popup.ClientRectangle);
                    Assert.True(bitmap.Width > 0 && bitmap.Height > 0);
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
    public void CloseAllInlineConfirmationIsHittableThemedAndHandledByMouse()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            var previousLanguage = Strings.Current;
            try
            {
                Strings.Current = Languages.English;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var popup = new TabSwitcherPopup();
                    popup.StartPosition = FormStartPosition.Manual;
                    popup.Location = new Point(-4000, -4000);
                    popup.SetChromeScale(1f);
                    popup.UpdateTabs(
                        [
                            new DocumentTabItem("a", "One.pdf", @"C:\docs\One.pdf"),
                            new DocumentTabItem("b", "Two.pdf", @"C:\docs\Two.pdf"),
                            new DocumentTabItem("c", "Three.pdf", @"C:\docs\Three.pdf"),
                        ],
                        0);
                    popup.Show();
                    Application.DoEvents();

                    Assert.Equal(Cursors.Hand, popup.CloseAllButtonForTest.Cursor);
                    Assert.Equal(Cursors.Hand, popup.CancelButtonForTest.Cursor);
                    Assert.Equal(Cursors.Hand, popup.ConfirmButtonForTest.Cursor);
                    Assert.Equal(Cursors.Hand, popup.CloseDuplicatesButtonForTest.Cursor);
                    Assert.Equal(Theme.SurfaceAlt.ToArgb(), popup.CloseAllButtonForTest.BackColor.ToArgb());
                    Assert.Equal(Theme.SurfaceAlt.ToArgb(), popup.CancelButtonForTest.BackColor.ToArgb());
                    Assert.Equal(Theme.SurfaceAlt.ToArgb(), popup.ConfirmButtonForTest.BackColor.ToArgb());

                    popup.TriggerCloseAllForTest();
                    Application.DoEvents();
                    Assert.True(popup.IsConfirmingForTest);
                    Assert.False(popup.CloseAllButtonForTest.Visible);
                    Assert.False(popup.CloseDuplicatesButtonForTest.Visible);
                    Assert.True(popup.ConfirmLabelForTest.Visible);
                    Assert.True(popup.CancelButtonForTest.Visible);
                    Assert.True(popup.ConfirmButtonForTest.Visible);
                    Assert.Equal("Close 3 tabs?", popup.ConfirmLabelForTest.Text);

                    var label = popup.ConfirmLabelForTest.Bounds;
                    var cancel = popup.CancelButtonForTest.Bounds;
                    var confirm = popup.ConfirmButtonForTest.Bounds;
                    Assert.False(label.IntersectsWith(cancel));
                    Assert.False(label.IntersectsWith(confirm));
                    Assert.True(label.Right <= cancel.Left);
                    Assert.True(popup.Controls.GetChildIndex(popup.ConfirmLabelForTest) > popup.Controls.GetChildIndex(popup.ConfirmButtonForTest));
                    Assert.Same(
                        popup.CancelButtonForTest,
                        popup.GetChildAtPoint(
                            new Point(cancel.Left + cancel.Width / 2, cancel.Top + cancel.Height / 2),
                            GetChildAtPointSkip.Invisible | GetChildAtPointSkip.Disabled));
                    Assert.Same(
                        popup.ConfirmButtonForTest,
                        popup.GetChildAtPoint(
                            new Point(confirm.Left + confirm.Width / 2, confirm.Top + confirm.Height / 2),
                            GetChildAtPointSkip.Invisible | GetChildAtPointSkip.Disabled));

                    using (var bitmap = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height))
                    {
                        popup.DrawToBitmap(bitmap, popup.ClientRectangle);
                        Assert.True(bitmap.Width > 0 && bitmap.Height > 0);
                    }

                    popup.CancelButtonForTest.PerformClick();
                    Application.DoEvents();
                    Assert.False(popup.IsConfirmingForTest);
                    Assert.True(popup.CloseAllButtonForTest.Visible);
                    Assert.False(popup.CancelButtonForTest.Visible);

                    var closeAllRaised = 0;
                    popup.CloseAllRequested += (_, _) => closeAllRaised++;
                    popup.TriggerCloseAllForTest();
                    Application.DoEvents();
                    popup.ConfirmButtonForTest.PerformClick();
                    Application.DoEvents();
                    Assert.Equal(1, closeAllRaised);
                }
            }
            finally
            {
                Strings.Current = previousLanguage;
                Theme.Apply(previousTheme);
            }
        });
    }

    private static double ContrastRatio(Color first, Color second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(Color color)
    {
        static double Channel(byte value)
        {
            var normalized = value / 255.0;
            return normalized <= 0.03928
                ? normalized / 12.92
                : Math.Pow((normalized + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }
}
