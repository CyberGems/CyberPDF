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
                    viewer.Visible = true;
                    viewer.Size = new Size(900, 600);
                    searchBar.Visible = true;

                    var layoutMethod = typeof(MainWindow).GetMethod("LayoutSearchPill", BindingFlags.Instance | BindingFlags.NonPublic)!;

                    searchResults.Text = string.Empty;
                    layoutMethod.Invoke(window, null);
                    var emptyWidth = searchBar.Width;
                    Assert.False(searchResults.Visible);
                    Assert.InRange(Math.Abs((viewer.ClientSize.Width - searchBar.Width) / 2 - searchBar.Left), 0, 2);

                    searchResults.Text = "1 of 10";
                    layoutMethod.Invoke(window, null);
                    Assert.True(searchResults.Visible);
                    Assert.True(searchBar.Width > emptyWidth);
                    Assert.InRange(Math.Abs((viewer.ClientSize.Width - searchBar.Width) / 2 - searchBar.Left), 0, 2);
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
    public void ToolbarIconsRenderNonEmptyPixelsAcrossAllThemesAndDpis()
    {
        var kinds = new[]
        {
            IconKind.Open,
            IconKind.SidePanel,
            IconKind.ZoomOut,
            IconKind.ZoomIn,
            IconKind.FitWidth,
            IconKind.FitPage,
            IconKind.SinglePage,
            IconKind.ContinuousPage,
            IconKind.TwoPages,
            IconKind.InvertColors,
            IconKind.RotateLeft,
            IconKind.RotateRight,
            IconKind.Hand,
            IconKind.TextCursor,
            IconKind.Copy,
            IconKind.Highlight,
            IconKind.Bookmark,
            IconKind.BookmarkFilled,
            IconKind.Search,
            IconKind.Save,
            IconKind.Print,
            IconKind.Settings,
            IconKind.ThemeDefault,
            IconKind.ThemeGray,
            IconKind.ThemeLight,
        };

        foreach (var theme in new[] { AppTheme.Default, AppTheme.Gray, AppTheme.Light })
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
}
