using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Common.Shell;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Services;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PdfMergeTests
{
    private static readonly AppTheme[] AllThemes = [AppTheme.Default, AppTheme.Gray, AppTheme.Light];

    private static void WriteMinimalPdf(string path, string text) =>
        WriteMinimalMultiPagePdf(path, [text], 300, 200);

    private static void WriteMinimalMultiPagePdf(string path, IReadOnlyList<string> pageTexts, int width, int height)
    {
        var objects = new List<string>();
        // 1: Catalog, 2: Pages, 3: Font
        objects.Add("<</Type/Catalog/Pages 2 0 R>>");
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
            objects.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {width} {height}]/Resources<</Font<</F1 3 0 R>>>>/Contents {contentObj} 0 R>>");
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
    public async Task PdfEngineMergesTwoRealPdfsIntoOneValidDocument()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var first = Path.Combine(tempDir, "multi.pdf");
            WriteMinimalMultiPagePdf(first, ["page-one", "page-two"], 595, 842);
            var second = Path.Combine(tempDir, "single.pdf");
            WriteMinimalPdf(second, "merged-page");
            var output = Path.Combine(tempDir, "combined.pdf");

            using var engine = new PdfEngine(8 * 1024 * 1024);
            var tcs = new TaskCompletionSource<PdfMergeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.True(engine.MergeDocuments([new PdfMergeSource(first), new PdfMergeSource(second)], output, tcs.SetResult));
            var result = await tcs.Task;

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(3, result.TotalPages);
            Assert.True(File.Exists(output));

            var reopenedTcs = new TaskCompletionSource<PdfOpenResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine.OpenDocument(output, null, reopenedTcs.SetResult);
            var reopened = await reopenedTcs.Task;
            Assert.True(reopened.Success);
            Assert.NotNull(reopened.Document);
            Assert.Equal(3, reopened.Document!.PageCount);
            Assert.Equal(595f, reopened.Document.GetPageSize(0).Width, 1f);
            Assert.Equal(842f, reopened.Document.GetPageSize(0).Height, 1f);
            Assert.Equal(300f, reopened.Document.GetPageSize(2).Width, 1f);
            Assert.Equal(200f, reopened.Document.GetPageSize(2).Height, 1f);
            engine.CloseDocument(reopened.Document);

            // Confirm no leftover .tmp files remain.
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task PdfEngineMergeReportsNotFoundForMissingSource()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-missing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var missing = Path.Combine(tempDir, "does-not-exist.pdf");
            var output = Path.Combine(tempDir, "combined.pdf");

            using var engine = new PdfEngine(8 * 1024 * 1024);
            var tcs = new TaskCompletionSource<PdfMergeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine.MergeDocuments([new PdfMergeSource(missing)], output, tcs.SetResult);
            var result = await tcs.Task;

            Assert.False(result.Success);
            Assert.Equal(missing, result.FailedFilePath);
            Assert.Equal(PdfOpenError.NotFound, result.OpenError);
            Assert.False(File.Exists(output));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void SingleInstanceRoundTripsMergePayload()
    {
        var encodedSingle = SingleInstance.EncodeMergePayload([@"C:\docs\a.pdf"]);
        Assert.True(SingleInstance.TryDecodeMergePayload(encodedSingle, out var singlePaths));
        Assert.Equal([@"C:\docs\a.pdf"], singlePaths);

        var encodedMany = SingleInstance.EncodeMergePayload([@"C:\docs\one.pdf", @"D:\work\two.pdf"]);
        Assert.True(SingleInstance.TryDecodeMergePayload(encodedMany, out var manyPaths));
        Assert.Equal([@"C:\docs\one.pdf", @"D:\work\two.pdf"], manyPaths);

        Assert.False(SingleInstance.TryDecodeMergePayload(@"C:\docs\plain.pdf", out _));
        Assert.False(SingleInstance.TryDecodeMergePayload(string.Empty, out _));
        Assert.False(SingleInstance.TryDecodeMergePayload(SingleInstance.MergePayloadPrefix, out _));
    }

    [Fact]
    public void PdfPageRangeParserValidatesAndNormalizesRanges()
    {
        var all = PdfPageRangeParser.Parse(null, 6);
        Assert.True(all.IsValid);
        Assert.True(all.IsAllPages);
        Assert.Null(all.NormalizedRange);
        Assert.Equal(6, all.SelectedPageCount);

        var blank = PdfPageRangeParser.Parse("   ", 4);
        Assert.True(blank.IsValid);
        Assert.True(blank.IsAllPages);
        Assert.Equal(4, blank.SelectedPageCount);

        var combo = PdfPageRangeParser.Parse(" 1 - 3 , 5 , 2-2 ", 6);
        Assert.True(combo.IsValid);
        Assert.False(combo.IsAllPages);
        Assert.Equal("1-3,5,2", combo.NormalizedRange);
        Assert.Equal(5, combo.SelectedPageCount);

        var unknownMax = PdfPageRangeParser.Parse("1-2, 5");
        Assert.True(unknownMax.IsValid);
        Assert.Equal("1-2,5", unknownMax.NormalizedRange);
        Assert.Equal(3, unknownMax.SelectedPageCount);

        var outOfRange = PdfPageRangeParser.Parse("1-7", 6);
        Assert.False(outOfRange.IsValid);
        Assert.Equal(PdfPageRangeError.OutOfRange, outOfRange.Error);

        var singleOutOfRange = PdfPageRangeParser.Parse("9", 6);
        Assert.False(singleOutOfRange.IsValid);
        Assert.Equal(PdfPageRangeError.OutOfRange, singleOutOfRange.Error);

        foreach (var bad in new[] { "0", "-1", "3-1", "1,,3", "1,", ",2", "1-2-3", "abc", "1-" })
        {
            var invalid = PdfPageRangeParser.Parse(bad, 6);
            Assert.False(invalid.IsValid, $"Expected '{bad}' to be invalid.");
            Assert.Equal(PdfPageRangeError.Syntax, invalid.Error);
        }
    }

    [Fact]
    public async Task PdfEngineMergesDocumentsWithPerFilePageRangesAndRejectsInvalidRange()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-ranges-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var first = Path.Combine(tempDir, "four.pdf");
            WriteMinimalMultiPagePdf(first, ["one", "two", "three", "four"], 595, 842);
            var second = Path.Combine(tempDir, "two.pdf");
            WriteMinimalMultiPagePdf(second, ["alpha", "beta"], 300, 200);
            var output = Path.Combine(tempDir, "ranged.pdf");

            using var engine = new PdfEngine(8 * 1024 * 1024);
            var tcs = new TaskCompletionSource<PdfMergeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            Assert.True(engine.MergeDocuments(
                [new PdfMergeSource(first, PageRange: "1-2, 4"), new PdfMergeSource(second, PageRange: "2")],
                output,
                tcs.SetResult));
            var result = await tcs.Task;

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(4, result.TotalPages);
            Assert.True(File.Exists(output));

            var reopenedTcs = new TaskCompletionSource<PdfOpenResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine.OpenDocument(output, null, reopenedTcs.SetResult);
            var reopened = await reopenedTcs.Task;
            Assert.True(reopened.Success);
            Assert.NotNull(reopened.Document);
            Assert.Equal(4, reopened.Document!.PageCount);
            Assert.Equal(595f, reopened.Document.GetPageSize(2).Width, 1f);
            Assert.Equal(300f, reopened.Document.GetPageSize(3).Width, 1f);
            Assert.Equal(200f, reopened.Document.GetPageSize(3).Height, 1f);
            engine.CloseDocument(reopened.Document);

            var badOutput = Path.Combine(tempDir, "bad-ranged.pdf");
            var badTcs = new TaskCompletionSource<PdfMergeResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine.MergeDocuments([new PdfMergeSource(first, PageRange: "1-9")], badOutput, badTcs.SetResult);
            var badResult = await badTcs.Task;
            Assert.False(badResult.Success);
            Assert.Equal(first, badResult.FailedFilePath);
            Assert.Equal(PdfOpenError.InvalidFormat, badResult.OpenError);
            Assert.False(File.Exists(badOutput));
            Assert.Empty(Directory.GetFiles(tempDir, "*.tmp"));
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void PdfAssociationHelperBuildsExplorerOpenAndMergeCommandsAndSubkeys()
    {
        Assert.Equal(
            @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.Merge",
            PdfAssociationHelper.LegacyMergeShellSubkey);
        Assert.Equal(
            @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.01.Open",
            PdfAssociationHelper.OpenShellSubkey);
        Assert.Equal(
            @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.02.Merge",
            PdfAssociationHelper.MergeShellSubkey);
        Assert.True(string.CompareOrdinal(PdfAssociationHelper.OpenShellSubkey, PdfAssociationHelper.MergeShellSubkey) < 0);
        Assert.Equal(0x20, PdfAssociationHelper.CommandFlagSeparatorBefore);
        Assert.Equal(0x40, PdfAssociationHelper.CommandFlagSeparatorAfter);
        Assert.Equal(
            "\"C:\\Apps\\CyberPDF.exe\" \"%1\"",
            PdfAssociationHelper.BuildOpenCommand(@"C:\Apps\CyberPDF.exe"));
        Assert.Equal(
            "\"C:\\Apps\\CyberPDF.exe\" --merge \"%1\"",
            PdfAssociationHelper.BuildMergeCommand(@"C:\Apps\CyberPDF.exe"));
    }

    [Fact]
    public void MergeDocumentsDialogRendersAcrossAllThemesAndSupportsReordering()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-dlg-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var a = Path.Combine(tempDir, "a.pdf");
            var b = Path.Combine(tempDir, "b.pdf");
            WriteMinimalPdf(a, "A");
            WriteMinimalPdf(b, "B");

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
                        using var dialog = new MergeDocumentsDialog(engine, [a, b], [a]);
                        var mergeButton = (KeyHintButton)typeof(MergeDocumentsDialog)
                            .GetField("_mergeButton", BindingFlags.Instance | BindingFlags.NonPublic)!
                            .GetValue(dialog)!;
                        Assert.False(mergeButton.Enabled);
                        Assert.IsType<UndoableTextBox>(dialog.ActiveRangeEditorForTest);

                        dialog.AddFilesForTest([b]);
                        Assert.True(mergeButton.Enabled);
                        Assert.Equal([a, b], dialog.SelectedPaths);

                        dialog.MoveItemForTest(1, -1);
                        Assert.Equal([b, a], dialog.SelectedPaths);

                        dialog.ReorderItemForTest(0, 1);
                        Assert.Equal([a, b], dialog.SelectedPaths);

                        dialog.SetPageRangeForTest(0, "1");
                        Assert.True(mergeButton.Enabled);
                        Assert.Equal("1", dialog.SelectedSources[0].PageRange);

                        dialog.SetPageRangeForTest(0, "3-1");
                        Assert.False(mergeButton.Enabled);

                        dialog.SetPageRangeForTest(0, string.Empty);
                        Assert.True(mergeButton.Enabled);
                        Assert.Null(dialog.SelectedSources[0].PageRange);

                        dialog.StartPosition = FormStartPosition.Manual;
                        dialog.Location = new Point(-4000, -4000);
                        dialog.Show();
                        Application.DoEvents();
                        using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                        dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);

                        dialog.RemoveItemForTest(0);
                        Assert.False(mergeButton.Enabled);
                        Assert.Equal([b], dialog.SelectedPaths);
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
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void MergeDocumentsDialogPreselectsOpenTabsAndPersistsOpenAfterSave()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"cyberpdf-merge-prefs-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var a = Path.Combine(tempDir, "a.pdf");
            var b = Path.Combine(tempDir, "b.pdf");
            WriteMinimalPdf(a, "A");
            WriteMinimalPdf(b, "B");

            var settingsPath = Path.Combine(tempDir, "settings.json");
            var store = new SettingsStore(settingsPath);
            var defaults = new AppSettings();
            Assert.True(defaults.MergeOpenAfterSave);
            defaults.MergeOpenAfterSave = false;
            store.Save(defaults);
            var loaded = store.Load();
            Assert.False(loaded.MergeOpenAfterSave);

            RunOnSta(() =>
            {
                using var engine = new PdfEngine(8 * 1024 * 1024);
                using var dialog = new MergeDocumentsDialog(engine, [a, b], initialPaths: null, openMergedAfterSave: loaded.MergeOpenAfterSave);
                var addTabsButton = (ToolButton)typeof(MergeDocumentsDialog)
                    .GetField("_addTabsButton", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;
                var mergeButton = (KeyHintButton)typeof(MergeDocumentsDialog)
                    .GetField("_mergeButton", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .GetValue(dialog)!;

                Assert.Equal([a, b], dialog.SelectedPaths);
                Assert.False(addTabsButton.Enabled);
                Assert.True(mergeButton.Enabled);
                Assert.False(dialog.OpenMergedDocument);

                dialog.RemoveItemForTest(0);
                Assert.True(addTabsButton.Enabled);
                Assert.False(mergeButton.Enabled);
            });
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TabStripDrawsInactiveTabsShorterWithSofterFillAcrossAllThemes()
    {
        static double Luminance(Color c) => 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;

        RunOnSta(() =>
        {
            var previousTheme = Theme.CurrentTheme;
            try
            {
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    var bgLum = Luminance(Theme.Bg);
                    var inactiveLum = Luminance(Theme.TabInactiveFill);
                    var surfaceAltLum = Luminance(Theme.SurfaceAlt);
                    var minLum = Math.Min(bgLum, surfaceAltLum);
                    var maxLum = Math.Max(bgLum, surfaceAltLum);
                    Assert.True(
                        inactiveLum > minLum && inactiveLum < maxLum,
                        $"Expected TabInactiveFill ({inactiveLum}) between Bg ({bgLum}) and SurfaceAlt ({surfaceAltLum}) for {theme}.");

                    using var strip = new TabStrip { Size = new Size(700, 32) };
                    strip.SetTabs(
                        [
                            new DocumentTabItem("k1", "Inactive.pdf", @"C:\docs\Inactive.pdf"),
                            new DocumentTabItem("k2", "Active.pdf", @"C:\docs\Active.pdf"),
                        ],
                        activeIndex: 1);
                    using var bmp = new Bitmap(strip.Width, strip.Height);
                    strip.DrawToBitmap(bmp, new Rectangle(0, 0, strip.Width, strip.Height));

                    var tabRects = (List<Rectangle>)typeof(TabStrip)
                        .GetField("_tabRects", BindingFlags.Instance | BindingFlags.NonPublic)!
                        .GetValue(strip)!;
                    Assert.Equal(2, tabRects.Count);
                    var inactive = tabRects[0];
                    var active = tabRects[1];
                    Assert.True(inactive.Height < active.Height, $"Expected inactive height {inactive.Height} < active height {active.Height}.");
                    Assert.True(inactive.Top > active.Top, $"Expected inactive top {inactive.Top} > active top {active.Top}.");
                    Assert.Equal(active.Bottom, inactive.Bottom);
                }
            }
            finally
            {
                Theme.Apply(previousTheme);
            }
        });
    }
}
