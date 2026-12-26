using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.Core.Text;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PageReorderAndUnsavedTests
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

    private static void WriteMultiPagePdf(string path, IReadOnlyList<string> pageTexts)
    {
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
        };
        var kids = new StringBuilder();
        for (var i = 0; i < pageTexts.Count; i++)
        {
            if (i > 0) kids.Append(' ');
            kids.Append(CultureInfo.InvariantCulture, $"{4 + i * 2} 0 R");
        }
        objects.Add($"<</Type/Pages/Kids[{kids}]/Count {pageTexts.Count}>>");
        objects.Add("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>");
        foreach (var text in pageTexts)
        {
            var stream = $"BT /F1 18 Tf 20 120 Td ({text}) Tj ET";
            var contentObj = objects.Count + 2;
            objects.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 300 200]/Resources<</Font<</F1 3 0 R>>>>/Contents {contentObj} 0 R>>");
            objects.Add($"<</Length {stream.Length}>>stream\n{stream}\nendstream");
        }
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

    [Fact]
    public void PdfPageOrderBuildsReorderedIndicesRangesAndMapsAnnotations()
    {
        var order = PdfPageOrder.BuildReorderedIndices(5, 0, 2);
        Assert.Equal([1, 2, 0, 3, 4], order);
        Assert.Equal("2-3,1,4-5", PdfPageOrder.ToPdfiumPageRange(order));

        var back = PdfPageOrder.BuildReorderedIndices(4, 3, 0);
        Assert.Equal([3, 0, 1, 2], back);
        Assert.Equal("4,1-3", PdfPageOrder.ToPdfiumPageRange(back));

        Assert.Equal("1-4", PdfPageOrder.ToPdfiumPageRange(PdfPageOrder.BuildReorderedIndices(4, 2, 2)));
        Assert.Equal(string.Empty, PdfPageOrder.ToPdfiumPageRange([]));

        // Moving 0 -> 2: 0 becomes 2, 1 becomes 0, 2 becomes 1, 3 stays 3.
        Assert.Equal(2, PdfPageOrder.MapPageIndex(0, 0, 2));
        Assert.Equal(0, PdfPageOrder.MapPageIndex(1, 0, 2));
        Assert.Equal(1, PdfPageOrder.MapPageIndex(2, 0, 2));
        Assert.Equal(3, PdfPageOrder.MapPageIndex(3, 0, 2));

        // Moving 3 -> 1: 3 becomes 1, 1 becomes 2, 2 becomes 3, 0 stays 0.
        Assert.Equal(0, PdfPageOrder.MapPageIndex(0, 3, 1));
        Assert.Equal(2, PdfPageOrder.MapPageIndex(1, 3, 1));
        Assert.Equal(3, PdfPageOrder.MapPageIndex(2, 3, 1));
        Assert.Equal(1, PdfPageOrder.MapPageIndex(3, 3, 1));
    }

    [Fact]
    public void EngineReordersRealPdfPagesInExactRequestedOrder()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-reorder-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var srcPath = Path.Combine(dir, "source.pdf");
            var out1 = Path.Combine(dir, "out1.pdf");
            var out2 = Path.Combine(dir, "out2.pdf");
            WriteMultiPagePdf(srcPath, ["Page One", "Page Two", "Page Three", "Page Four"]);

            using var engine = new PdfEngine(16 * 1024 * 1024);

            static PdfOpenResult OpenSync(PdfEngine eng, string p)
            {
                using var done = new ManualResetEventSlim(false);
                PdfOpenResult? res = null;
                eng.OpenDocument(p, null, r => { res = r; done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                return res!;
            }

            static PdfReorderResult ReorderSync(PdfEngine eng, PdfDocument d, int from, int to, string outPath)
            {
                using var done = new ManualResetEventSlim(false);
                PdfReorderResult? res = null;
                eng.ReorderPages(d, from, to, outPath, r => { res = r; done.Set(); }, ex => { res = PdfReorderResult.Fail(ex.Message); done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                return res!;
            }

            static string[] ReadTextsSync(PdfEngine eng, PdfDocument d)
            {
                var texts = new string[d.PageCount];
                for (var i = 0; i < d.PageCount; i++)
                {
                    using var done = new ManualResetEventSlim(false);
                    var idx = i;
                    eng.GetTextLayer(d, idx, t => { texts[idx] = t.Text; done.Set(); }, _ => done.Set());
                    Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                }
                return texts;
            }

            var opened = OpenSync(engine, srcPath);
            Assert.True(opened.Success && opened.Document is not null);

            // Move 0 -> 2: [Two, Three, One, Four]
            var first = ReorderSync(engine, opened.Document!, 0, 2, out1);
            Assert.True(first.Success && first.Document is not null, first.ErrorMessage);
            var firstTexts = ReadTextsSync(engine, first.Document!);
            Assert.Equal(["Page Two", "Page Three", "Page One", "Page Four"], firstTexts.Select(t => t.Trim()));

            // Move 3 -> 0: [Four, Two, Three, One]
            var second = ReorderSync(engine, first.Document!, 3, 0, out2);
            Assert.True(second.Success && second.Document is not null, second.ErrorMessage);
            var secondTexts = ReadTextsSync(engine, second.Document!);
            Assert.Equal(["Page Four", "Page Two", "Page Three", "Page One"], secondTexts.Select(t => t.Trim()));

            engine.CloseDocument(opened.Document!);
            engine.CloseDocument(first.Document!);
            engine.CloseDocument(second.Document!);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SidePanelSupportsDragReorderEscapeCancelAndPlainClick()
    {
        RunOnSta(() =>
        {
            using var engine = new PdfEngine(8 * 1024 * 1024);
            using var panel = new SidePanel(engine) { Size = new Size(190, 700) };
            panel.CreateControl();

            var thumbType = typeof(SidePanel).GetNestedType("ThumbnailSlot", BindingFlags.NonPublic)!;
            var thumbs = (IList)typeof(SidePanel)
                .GetField("_thumbnails", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(panel)!;
            for (var i = 0; i < 4; i++)
            {
                thumbs.Add(Activator.CreateInstance(thumbType, i, 120)!);
            }

            var mouseDown = typeof(SidePanel).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var mouseMove = typeof(SidePanel).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var mouseUp = typeof(SidePanel).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var keyDown = typeof(SidePanel).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var clickedPages = new List<int>();
            var reorders = new List<(int From, int To)>();
            panel.PageRequested += (_, p) => clickedPages.Add(p);
            panel.PageReorderRequested += (_, move) => reorders.Add(move);

            // Plain click on page 0 fires PageRequested without reorder.
            mouseDown.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 90, 0)]);
            mouseUp.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 90, 0)]);
            Assert.Equal([0], clickedPages);
            Assert.Empty(reorders);

            // Drag page 0 down past page 2 midpoint -> reorder (0, 2).
            mouseDown.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 90, 0)]);
            mouseMove.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 0, 80, 120, 0)]);
            Assert.True(panel.IsDraggingPage);
            mouseMove.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 0, 80, 460, 0)]);
            mouseUp.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 460, 0)]);
            Assert.False(panel.IsDraggingPage);
            Assert.Equal([(0, 2)], reorders);

            // Dragging and pressing Escape cancels with no reorder.
            reorders.Clear();
            mouseDown.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 90, 0)]);
            mouseMove.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 0, 80, 400, 0)]);
            Assert.True(panel.IsDraggingPage);
            keyDown.Invoke(panel, [new KeyEventArgs(Keys.Escape)]);
            Assert.False(panel.IsDraggingPage);
            mouseUp.Invoke(panel, [new MouseEventArgs(MouseButtons.Left, 1, 80, 400, 0)]);
            Assert.Empty(reorders);
        });
    }

    [Fact]
    public void UnsavedDocumentDialogRendersAcrossThemesAndHandlesKeysAndLocales()
    {
        RunOnSta(() =>
        {
            var prevLang = Strings.Current;
            var prevTheme = Theme.CurrentTheme;
            try
            {
                foreach (var (lang, expectedDiscard, expectedDiscardAll) in new[]
                {
                    (Languages.English, "Discard", "Discard all"),
                    (Languages.Spanish, "Descartar", "Descartar todo"),
                })
                {
                    Strings.Current = lang;
                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        using var single = new UnsavedDocumentDialog("Merged document", unsavedCount: 1);
                        Assert.Equal(expectedDiscard, single.DiscardButtonTextForTest);
                        using (var bmp = new Bitmap(single.ClientSize.Width, single.ClientSize.Height))
                        {
                            single.DrawToBitmap(bmp, single.ClientRectangle);
                            Assert.True(bmp.Width > 0 && bmp.Height > 0);
                        }

                        using var multi = new UnsavedDocumentDialog("Merged document", unsavedCount: 3);
                        Assert.Equal(expectedDiscardAll, multi.DiscardButtonTextForTest);
                        Assert.Contains("3", multi.DescriptionTextForTest);
                        using (var bmp = new Bitmap(multi.ClientSize.Width, multi.ClientSize.Height))
                        {
                            multi.DrawToBitmap(bmp, multi.ClientRectangle);
                            Assert.True(bmp.Width > 0 && bmp.Height > 0);
                        }
                    }
                }

                Strings.Current = Languages.English;
                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                var processCmdKey = typeof(UnsavedDocumentDialog).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;

                using (var escDialog = new UnsavedDocumentDialog("Report.pdf"))
                {
                    escDialog.StartPosition = FormStartPosition.Manual;
                    escDialog.Location = new Point(-4000, -4000);
                    escDialog.Show();
                    Application.DoEvents();
                    var msg = new Message();
                    Assert.True((bool)processCmdKey.Invoke(escDialog, [msg, Keys.Escape])!);
                    Assert.Equal(UnsavedDocumentChoice.Cancel, escDialog.Choice);
                }

                using (var enterDialog = new UnsavedDocumentDialog("Report.pdf"))
                {
                    enterDialog.StartPosition = FormStartPosition.Manual;
                    enterDialog.Location = new Point(-4000, -4000);
                    enterDialog.Show();
                    Application.DoEvents();
                    enterDialog.ActiveControl = null;
                    var msg = new Message();
                    Assert.True((bool)processCmdKey.Invoke(enterDialog, [msg, Keys.Enter])!);
                    Assert.Equal(UnsavedDocumentChoice.Save, enterDialog.Choice);
                }
            }
            finally
            {
                Strings.Current = prevLang;
                Theme.Apply(prevTheme);
            }
        });
    }

    [Fact]
    public void ExplorerMergeOpensSidePanelOnThumbnailsWithoutChangingSavedPreference()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-panel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pdfPath = Path.Combine(dir, "merged.pdf");
            WriteMultiPagePdf(pdfPath, ["Page 1", "Page 2"]);

            RunOnSta(() =>
            {
                var store = new SettingsStore(dir);
                var settings = new AppSettings
                {
                    Language = "en",
                    SidePanelOpen = false,
                    SidePanelTab = 1,
                };
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var window = new MainWindow(engine, settings, store);

                using var done = new ManualResetEventSlim(false);
                PdfOpenResult? opened = null;
                engine.OpenDocument(pdfPath, null, r => { opened = r; done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                Assert.True(opened is { Success: true, Document: not null });

                var pending = (Dictionary<string, (string SuggestedDir, int SourceCount, int TotalPages)>)
                    typeof(MainWindow).GetField("_pendingUnsavedMergeMeta", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
                pending[Path.GetFullPath(pdfPath)] = (dir, 2, 2);

                var onOpened = typeof(MainWindow).GetMethod("OnDocumentOpened", BindingFlags.Instance | BindingFlags.NonPublic)!;
                onOpened.Invoke(window, [pdfPath, opened!, false]);

                var sidePanel = (SidePanel)typeof(MainWindow)
                    .GetField("_sidePanel", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(window)!;
                var visibleProp = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.True((bool)visibleProp.Invoke(sidePanel, [2])!);
                Assert.Equal(0, sidePanel.Mode);
                Assert.False(settings.SidePanelOpen);
                Assert.Equal(1, settings.SidePanelTab);
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PdfPageOrderBuildsWithoutPageAndMapsDeleteIndices()
    {
        Assert.Equal([0, 2, 3], PdfPageOrder.BuildWithoutPage(4, 1));
        Assert.Equal([1, 2], PdfPageOrder.BuildWithoutPage(3, 0));
        Assert.Equal([0, 1], PdfPageOrder.BuildWithoutPage(3, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageOrder.BuildWithoutPage(1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfPageOrder.BuildWithoutPage(3, 3));

        Assert.Equal(0, PdfPageOrder.MapPageIndexAfterDelete(0, 1));
        Assert.Equal(-1, PdfPageOrder.MapPageIndexAfterDelete(1, 1));
        Assert.Equal(1, PdfPageOrder.MapPageIndexAfterDelete(2, 1));
        Assert.Equal(2, PdfPageOrder.MapPageIndexAfterDelete(3, 1));
    }

    [Fact]
    public void EngineRotatesAndDeletesSinglePdfPage()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-edit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var srcPath = Path.Combine(dir, "source.pdf");
            var rotPath = Path.Combine(dir, "rotated.pdf");
            var delPath = Path.Combine(dir, "deleted.pdf");
            var failDelPath = Path.Combine(dir, "fail-del.pdf");
            WriteMultiPagePdf(srcPath, ["Page One", "Page Two", "Page Three"]);

            using var engine = new PdfEngine(16 * 1024 * 1024);

            static PdfOpenResult OpenSync(PdfEngine eng, string p)
            {
                using var done = new ManualResetEventSlim(false);
                PdfOpenResult? res = null;
                eng.OpenDocument(p, null, r => { res = r; done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                return res!;
            }

            static PdfReorderResult RotateSync(PdfEngine eng, PdfDocument d, int pageIndex, int delta, string outPath)
            {
                using var done = new ManualResetEventSlim(false);
                PdfReorderResult? res = null;
                eng.RotatePage(d, pageIndex, delta, outPath, r => { res = r; done.Set(); }, ex => { res = PdfReorderResult.Fail(ex.Message); done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                return res!;
            }

            static PdfReorderResult DeleteSync(PdfEngine eng, PdfDocument d, int pageIndex, string outPath)
            {
                using var done = new ManualResetEventSlim(false);
                PdfReorderResult? res = null;
                eng.DeletePage(d, pageIndex, outPath, r => { res = r; done.Set(); }, ex => { res = PdfReorderResult.Fail(ex.Message); done.Set(); });
                Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                return res!;
            }

            static string[] ReadTextsSync(PdfEngine eng, PdfDocument d)
            {
                var texts = new string[d.PageCount];
                for (var i = 0; i < d.PageCount; i++)
                {
                    using var done = new ManualResetEventSlim(false);
                    var idx = i;
                    eng.GetTextLayer(d, idx, t => { texts[idx] = t.Text; done.Set(); }, _ => done.Set());
                    Assert.True(done.Wait(TimeSpan.FromSeconds(10)));
                }
                return texts;
            }

            var opened = OpenSync(engine, srcPath);
            Assert.True(opened.Success && opened.Document is not null);
            var origPage0 = opened.Document!.GetPageSize(0);
            var origPage1 = opened.Document!.GetPageSize(1);
            Assert.True(origPage0.Width > origPage0.Height);

            // Rotate only page 1 by +90 degrees -> width and height swap on page 1 only.
            var rotated = RotateSync(engine, opened.Document!, 1, 1, rotPath);
            Assert.True(rotated.Success && rotated.Document is not null, rotated.ErrorMessage);
            var afterPage0 = rotated.Document!.GetPageSize(0);
            var afterPage1 = rotated.Document!.GetPageSize(1);
            Assert.Equal(origPage0.Width, afterPage0.Width, 1);
            Assert.Equal(origPage1.Height, afterPage1.Width, 1);
            Assert.Equal(origPage1.Width, afterPage1.Height, 1);

            // Delete page 1 -> [Page One, Page Three]
            var deleted = DeleteSync(engine, rotated.Document!, 1, delPath);
            Assert.True(deleted.Success && deleted.Document is not null, deleted.ErrorMessage);
            Assert.Equal(2, deleted.Document!.PageCount);
            Assert.Equal(["Page One", "Page Three"], ReadTextsSync(engine, deleted.Document!).Select(t => t.Trim()));

            // Deleting the last remaining page must fail cleanly.
            var deletedToOne = DeleteSync(engine, deleted.Document!, 0, Path.Combine(dir, "one-left.pdf"));
            Assert.True(deletedToOne.Success && deletedToOne.Document is not null);
            Assert.Equal(1, deletedToOne.Document!.PageCount);
            var refused = DeleteSync(engine, deletedToOne.Document!, 0, failDelPath);
            Assert.False(refused.Success);

            engine.CloseDocument(opened.Document!);
            engine.CloseDocument(rotated.Document!);
            engine.CloseDocument(deleted.Document!);
            engine.CloseDocument(deletedToOne.Document!);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SidePanelThumbnailContextMenuExposesActionsAndDisablesDeleteOnSinglePage()
    {
        RunOnSta(() =>
        {
            var prevLang = Strings.Current;
            try
            {
                Strings.Current = Languages.English;
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var panel = new SidePanel(engine) { Size = new Size(190, 500) };
                panel.CreateControl();

                var thumbType = typeof(SidePanel).GetNestedType("ThumbnailSlot", BindingFlags.NonPublic)!;
                var thumbs = (IList)typeof(SidePanel)
                    .GetField("_thumbnails", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(panel)!;
                thumbs.Add(Activator.CreateInstance(thumbType, 0, 120)!);

                using (var singleMenu = panel.BuildThumbnailContextMenu(0))
                {
                    var items = singleMenu.Items.OfType<ToolStripMenuItem>().ToList();
                    Assert.Equal(4, items.Count);
                    Assert.Equal(Strings.Get("PageRotateLeft"), items[0].Text);
                    Assert.True(items[0].Enabled);
                    Assert.Equal(Strings.Get("PageRotateRight"), items[1].Text);
                    Assert.True(items[1].Enabled);
                    Assert.Equal(Strings.Get("ExtractPages"), items[2].Text);
                    Assert.True(items[2].Enabled);
                    Assert.Equal(Strings.Get("PageDelete"), items[3].Text);
                    Assert.False(items[3].Enabled);
                }

                thumbs.Add(Activator.CreateInstance(thumbType, 1, 120)!);
                var rotated = new List<(int Page, int Delta)>();
                var extracted = new List<int>();
                var deleted = new List<int>();
                panel.PageRotateRequested += (_, args) => rotated.Add(args);
                panel.PageExtractRequested += (_, page) => extracted.Add(page);
                panel.PageDeleteRequested += (_, page) => deleted.Add(page);

                using (var multiMenu = panel.BuildThumbnailContextMenu(1))
                {
                    var items = multiMenu.Items.OfType<ToolStripMenuItem>().ToList();
                    Assert.True(items[3].Enabled);
                    items[0].PerformClick();
                    items[1].PerformClick();
                    items[2].PerformClick();
                    items[3].PerformClick();
                }

                Assert.Equal([(1, -1), (1, 1)], rotated);
                Assert.Equal([1], extracted);
                Assert.Equal([1], deleted);
            }
            finally
            {
                Strings.Current = prevLang;
            }
        });
    }

    [Fact]
    public void TabStripDragClampsInsideOccupiedBandAndSkipsSingleTab()
    {
        RunOnSta(() =>
        {
            using var strip = new TabStrip { Size = new Size(960, 32) };
            strip.CreateControl();

            // Single tab: drag must not start.
            strip.SetTabs([new DocumentTabItem("a", "one.pdf", "C:\\one.pdf")], 0);
            strip.BeginDragAndPaintForTest(0, 900);
            Assert.False(strip.IsDraggingForTest);
            strip.EndDragForTest();

            // Two tabs: dragging right past the + button clamps strictly left of +.
            strip.SetTabs([
                new DocumentTabItem("a", "one.pdf", "C:\\one.pdf"),
                new DocumentTabItem("b", "two.pdf", "C:\\two.pdf"),
            ], 0);
            strip.BeginDragAndPaintForTest(0, 920);
            Assert.True(strip.IsDraggingForTest);
            Assert.False(strip.DragGhostRectForTest.IsEmpty);
            Assert.True(
                strip.DragGhostRectForTest.Right <= strip.AddButtonRectForTest.Left,
                $"Ghost right {strip.DragGhostRectForTest.Right} must stay <= + button left {strip.AddButtonRectForTest.Left}");
            strip.EndDragForTest();
        });
    }

    [Fact]
    public void ThemedContextMenuRendersHeartAccentAndDangerAcrossAllThemes()
    {
        RunOnSta(() =>
        {
            var prevTheme = Theme.CurrentTheme;
            try
            {
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var menu = ThemedContextMenu.Create(
                        new ContextMenuItem("Donate", () => { }, IconKind.Heart, heartAccent: true),
                        ContextMenuItem.Separator(),
                        new ContextMenuItem("Save As", () => { }, IconKind.Save) { InputGestureText = "Ctrl+S" },
                        ContextMenuItem.Separator(),
                        ContextMenuItem.DangerItem("Exit", () => { }, IconKind.Power));
                    ThemedContextMenu.ApplyNonTrayMetrics(menu);
                    var items = menu.Items.OfType<ToolStripMenuItem>().ToList();
                    Assert.True(((ThemedContextMenu.MenuItemVisual)items[0].Tag!).HeartAccent);
                    Assert.True(((ThemedContextMenu.MenuItemVisual)items[2].Tag!).Danger);
                    Assert.Equal(IconKind.Power, ((ThemedContextMenu.MenuItemVisual)items[2].Tag!).Icon);
                    using var bmp = new Bitmap(Math.Max(1, menu.Width), Math.Max(1, menu.Height));
                    menu.DrawToBitmap(bmp, new Rectangle(0, 0, menu.Width, menu.Height));
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
                }
            }
            finally
            {
                Theme.Apply(prevTheme);
            }
        });
    }

    [Fact]
    public void TextEditingKeyGuardAndThumbnailMenuUndoRedoShortcuts()
    {
        Assert.True(TextFieldContextMenu.IsTextEditingKey(Keys.Z, control: true));
        Assert.True(TextFieldContextMenu.IsTextEditingKey(Keys.Left, control: false));
        Assert.False(TextFieldContextMenu.IsTextEditingKey(Keys.Z, control: false));
        Assert.False(TextFieldContextMenu.IsTextEditingKey(Keys.F5, control: false));

        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-thumb-menu-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            RunOnSta(() =>
            {
                var prevLang = Strings.Current;
                try
                {
                    Strings.Current = Languages.English;
                    var store = new SettingsStore(dir);
                    using var engine = new PdfEngine(8 * 1024 * 1024);
                    using var window = new MainWindow(engine, store.Load(), store);
                    var items = window.BuildThumbnailContextMenuItems(0);
                    var undo = Assert.Single(items, i => i.Text == Strings.Get("Undo"));
                    var redo = Assert.Single(items, i => i.Text == Strings.Get("Redo"));
                    Assert.Equal("Ctrl+Z", undo.InputGestureText);
                    Assert.Equal("Ctrl+Shift+Z", redo.InputGestureText);
                    Assert.False(undo.Enabled);
                    Assert.False(redo.Enabled);
                }
                finally
                {
                    Strings.Current = prevLang;
                }
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
