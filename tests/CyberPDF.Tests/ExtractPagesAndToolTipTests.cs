using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using CyberPDF.Common.I18n;
using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using CyberPDF.Core.Rendering;
using CyberPDF.UI;
using CyberPDF.UI.Controls;
using CyberPDF.UI.Theming;
using Xunit;

namespace CyberPDF.Tests;

public sealed class ExtractPagesAndToolTipTests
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
    public void EngineExtractsRequestedPagesAndRejectsInvalidRange()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-extract-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var srcPath = Path.Combine(dir, "source.pdf");
            var outPath = Path.Combine(dir, "extracted.pdf");
            var badOutPath = Path.Combine(dir, "bad.pdf");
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

            static PdfMergeResult ExtractSync(PdfEngine eng, PdfDocument d, string range, string dest)
            {
                using var done = new ManualResetEventSlim(false);
                PdfMergeResult? res = null;
                eng.ExtractPages(d, range, dest, r => { res = r; done.Set(); }, ex => { res = PdfMergeResult.Fail(dest, PdfOpenError.Unknown, ex.Message); done.Set(); });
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

            var source = OpenSync(engine, srcPath);
            Assert.True(source.Success && source.Document is not null);

            var extracted = ExtractSync(engine, source.Document!, "1, 3", outPath);
            Assert.True(extracted.Success, extracted.ErrorMessage);
            Assert.Equal(2, extracted.TotalPages);
            Assert.True(File.Exists(outPath));

            var reopened = OpenSync(engine, outPath);
            Assert.True(reopened.Success && reopened.Document is not null);
            Assert.Equal(["Page One", "Page Three"], ReadTextsSync(engine, reopened.Document!).Select(t => t.Trim()));

            var outOfRange = ExtractSync(engine, source.Document!, "1-99", badOutPath);
            Assert.False(outOfRange.Success);
            Assert.False(File.Exists(badOutPath));

            var syntaxError = ExtractSync(engine, source.Document!, "1,,3", badOutPath);
            Assert.False(syntaxError.Success);

            engine.CloseDocument(source.Document!);
            engine.CloseDocument(reopened.Document!);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ExtractPagesDialogValidatesRangesRendersAcrossThemesAndHandlesKeys()
    {
        RunOnSta(() =>
        {
            var prevLang = Strings.Current;
            var prevTheme = Theme.CurrentTheme;
            try
            {
                Strings.Current = Languages.English;
                foreach (var theme in AllThemes)
                {
                    Theme.Apply(theme, AccentTints.Cyan);
                    using var dialog = new ExtractPagesDialog(pageCount: 6, initialPageZeroBased: 1);
                    Assert.Equal("2", dialog.RangeTextForTest);
                    Assert.True(dialog.IsSaveEnabledForTest);

                    dialog.RangeTextForTest = "";
                    Assert.False(dialog.IsSaveEnabledForTest);

                    dialog.RangeTextForTest = "2-99";
                    Assert.False(dialog.IsSaveEnabledForTest);
                    Assert.Equal(Strings.Get("MergePageRangeInvalid"), dialog.ValidationTextForTest);

                    dialog.RangeTextForTest = "1-3, 5";
                    Assert.True(dialog.IsSaveEnabledForTest);
                    Assert.Equal("1-3,5", dialog.SelectedRange);

                    using var bmp = new Bitmap(dialog.ClientSize.Width, dialog.ClientSize.Height);
                    dialog.DrawToBitmap(bmp, dialog.ClientRectangle);
                    Assert.True(bmp.Width > 0 && bmp.Height > 0);
                }

                Theme.Apply(AppTheme.Default, AccentTints.Cyan);
                var processCmdKey = typeof(ExtractPagesDialog).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
                using (var escDialog = new ExtractPagesDialog(4, initialPageZeroBased: 0))
                {
                    escDialog.StartPosition = FormStartPosition.Manual;
                    escDialog.Location = new Point(-4000, -4000);
                    escDialog.Show();
                    Application.DoEvents();
                    Assert.True((bool)processCmdKey.Invoke(escDialog, [new Message(), Keys.Escape])!);
                    Assert.Equal(DialogResult.Cancel, escDialog.DialogResult);
                }
                using (var enterDialog = new ExtractPagesDialog(4, initialPageZeroBased: 2))
                {
                    enterDialog.StartPosition = FormStartPosition.Manual;
                    enterDialog.Location = new Point(-4000, -4000);
                    enterDialog.Show();
                    Application.DoEvents();
                    Assert.True((bool)processCmdKey.Invoke(enterDialog, [new Message(), Keys.Enter])!);
                    Assert.Equal(DialogResult.OK, enterDialog.DialogResult);
                    Assert.Equal("3", enterDialog.SelectedRange);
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
    public void ThemedToolTipRendersAcrossThemesWithAndWithoutShortcut()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-tip-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            RunOnSta(() =>
            {
                var prevTheme = Theme.CurrentTheme;
                try
                {
                    using var host = new Form
                    {
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-4000, -4000),
                        Size = new Size(300, 200),
                    };
                    var btnWithKey = new Button { Bounds = new Rectangle(20, 20, 40, 40) };
                    var btnPlain = new Button { Bounds = new Rectangle(80, 20, 40, 40) };
                    host.Controls.Add(btnWithKey);
                    host.Controls.Add(btnPlain);
                    host.Show();
                    Application.DoEvents();

                    using var tip = new ThemedToolTip();
                    tip.Attach(btnWithKey, () => "Zoom in", () => "Ctrl++");
                    tip.Attach(btnPlain, () => "Merge PDFs", null);

                    foreach (var theme in AllThemes)
                    {
                        Theme.Apply(theme, AccentTints.Cyan);
                        var p1 = Path.Combine(dir, $"tip-key-{theme}.png");
                        var p2 = Path.Combine(dir, $"tip-plain-{theme}.png");
                        tip.ShowNow(btnWithKey);
                        Application.DoEvents();
                        tip.CaptureTo(p1);
                        Assert.True(new FileInfo(p1).Length > 0);

                        tip.ShowNow(btnPlain);
                        Application.DoEvents();
                        tip.CaptureTo(p2);
                        Assert.True(new FileInfo(p2).Length > 0);
                    }
                }
                finally
                {
                    Theme.Apply(prevTheme);
                }
            });
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void HeartAndPageExtractIconsRenderSymmetricallyAndNonEmpty()
    {
        using var heartBmp = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(heartBmp))
        {
            ThemePainter.PrepareHighQuality(g);
            g.Clear(Color.Transparent);
            Icons.Draw(g, IconKind.Heart, new Rectangle(4, 4, 56, 56), Color.Crimson, 1.5f);
        }

        var leftCount = 0;
        var rightCount = 0;
        for (var y = 0; y < 64; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                if (heartBmp.GetPixel(x, y).A > 20) leftCount++;
                if (heartBmp.GetPixel(63 - x, y).A > 20) rightCount++;
            }
        }
        Assert.True(leftCount > 200 && rightCount > 200);
        Assert.InRange(Math.Abs(leftCount - rightCount), 0, 20);

        using var extractBmp = new Bitmap(48, 48);
        using (var g = Graphics.FromImage(extractBmp))
        {
            g.Clear(Color.Transparent);
            Icons.Draw(g, IconKind.PageExtract, new Rectangle(4, 4, 40, 40), Color.White, 1.5f);
        }
        var extractPixels = 0;
        for (var y = 0; y < 48; y++)
        {
            for (var x = 0; x < 48; x++)
            {
                if (extractBmp.GetPixel(x, y).A > 20) extractPixels++;
            }
        }
        Assert.True(extractPixels > 80);
    }

    [Fact]
    public void ThumbnailContextMenuIncludesExtractPages()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"cyberpdf-thumb-extract-{Guid.NewGuid():N}");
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
                    Assert.Contains(items, i => i.Text == Strings.Get("ExtractPages") && i.Icon == IconKind.PageExtract);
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
