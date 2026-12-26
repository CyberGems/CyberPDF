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
    public void PdfAssociationHelperBuildsExplorerMergeCommandAndSubkey()
    {
        Assert.Equal(
            @"Software\Classes\SystemFileAssociations\.pdf\shell\CyberPDF.Merge",
            PdfAssociationHelper.MergeShellSubkey);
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

                        dialog.AddFilesForTest([b]);
                        Assert.True(mergeButton.Enabled);
                        Assert.Equal([a, b], dialog.SelectedPaths);

                        dialog.MoveItemForTest(1, -1);
                        Assert.Equal([b, a], dialog.SelectedPaths);

                        dialog.StartPosition = FormStartPosition.Manual;
                        dialog.Location = new Point(-4000, -4000);
                        dialog.Show();
                        Application.DoEvents();
                        using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                        dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                        Assert.True(bmp.Width > 0 && bmp.Height > 0);

                        dialog.RemoveItemForTest(0);
                        Assert.False(mergeButton.Enabled);
                        Assert.Equal([a], dialog.SelectedPaths);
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
}
