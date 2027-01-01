using System.Reflection;
using System.Runtime.ExceptionServices;
using CyberPDF.Common.Settings;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class ListHoverPaintingTests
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

    private static T Field<T>(object instance, string name)
        => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance)!;

    [Fact]
    public void RecentRowsUseASoftGradientHoverAcrossThemes()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-recent-hover-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var first = Path.Combine(tempDir, "First-Report.pdf");
            var second = Path.Combine(tempDir, "Second-Notes.pdf");
            File.WriteAllText(first, "%PDF-1.4\n");
            File.WriteAllText(second, "%PDF-1.4\n");
            RunOnSta(() =>
            {
                var previousTheme = Theme.CurrentTheme;
                try
                {
                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        using var view = new WelcomeView { Size = new Size(900, 600) };
                        view.SetRecentFiles([first, second]);
                        view.CreateControl();
                        using var rest = new Bitmap(view.Width, view.Height);
                        view.DrawToBitmap(rest, view.ClientRectangle);
                        var row = Assert.Single(view.ItemBoundsForTest.Take(1));
                        var scale = view.DeviceDpi > 0 ? view.DeviceDpi / 96f : 1f;
                        var y = row.Top + (int)Math.Round(4 * scale);
                        var left = new Point(row.Left + (int)Math.Round(12 * scale), y);
                        var right = new Point(row.Right - (int)Math.Round(20 * scale), y);

                        view.SetHoverIndexForTest(0);
                        using var hover = new Bitmap(view.Width, view.Height);
                        view.DrawToBitmap(hover, view.ClientRectangle);
                        var hoverLeft = hover.GetPixel(left.X, left.Y);
                        var hoverRight = hover.GetPixel(right.X, right.Y);

                        Assert.NotEqual(rest.GetPixel(left.X, left.Y).ToArgb(), hoverLeft.ToArgb());
                        Assert.NotEqual(hoverLeft.ToArgb(), hoverRight.ToArgb());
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
    public void TabSwitcherRowsUseTheSameSoftGradientHoverAndQuietCloseReveal()
    {
        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            try
            {
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var popup = new TabSwitcherPopup();
                    popup.SetChromeScale(1f);
                    popup.UpdateTabs(
                        [
                            new DocumentTabItem("saved", "Saved.pdf", @"C:\docs\Saved.pdf"),
                            new DocumentTabItem("merged", "Merged report", @"C:\docs\Merged.pdf"),
                        ],
                        activeIndex: 0);
                    popup.StartPosition = FormStartPosition.Manual;
                    popup.Location = new Point(-4000, -4000);
                    popup.Show();
                    Application.DoEvents();
                    var listPanel = Field<Panel>(popup, "_listPanel");
                    var row = popup.RowsForTest[0];
                    using var rest = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height);
                    popup.DrawToBitmap(rest, popup.ClientRectangle);

                    popup.SetHoveredRowForTest(0);
                    using var hover = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height);
                    popup.DrawToBitmap(hover, popup.ClientRectangle);
                    var y = listPanel.Top + row.Top + 5;
                    var left = hover.GetPixel(listPanel.Left + row.Left + 12, y);
                    var right = hover.GetPixel(listPanel.Left + row.Right - 60, y);
                    var restLeft = rest.GetPixel(listPanel.Left + row.Left + 12, y);

                    Assert.NotEqual(restLeft.ToArgb(), left.ToArgb());
                    Assert.NotEqual(left.ToArgb(), right.ToArgb());

                    popup.SetHoveredRowForTest(0, overClose: true);
                    using var closeHover = new Bitmap(popup.ClientSize.Width, popup.ClientSize.Height);
                    popup.DrawToBitmap(closeHover, popup.ClientRectangle);
                    var closeRect = new Rectangle(row.Width - 30, (row.Height - 24) / 2, 24, 24);
                    var closePoint = new Point(listPanel.Left + closeRect.Left + 3, listPanel.Top + row.Top + closeRect.Top + 3);
                    Assert.NotEqual(hover.GetPixel(closePoint.X, closePoint.Y).ToArgb(), closeHover.GetPixel(closePoint.X, closePoint.Y).ToArgb());
                    popup.Close();
                }
            }
            finally
            {
                Theme.Apply(previousTheme);
            }
        });
    }
}
