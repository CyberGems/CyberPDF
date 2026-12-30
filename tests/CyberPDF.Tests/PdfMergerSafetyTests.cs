using CyberPDF.Common.Settings;
using CyberPDF.Core.Documents;
using Xunit;

namespace CyberPDF.Tests;

[Collection("pdfium")]
public sealed class PdfMergerSafetyTests : IDisposable
{
    private readonly string _directory;

    public PdfMergerSafetyTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "cyberpdf-merger-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void PageEditsRejectOutputEqualToTheSourceAndKeepTheFile()
    {
        var path = PdfWriter.Write(Path.Combine(_directory, "source.pdf"), pages: 3);
        var original = File.ReadAllBytes(path);
        using var document = PdfDocument.Open(path).Document!;

        var reorder = PdfMerger.ReorderPages(document, 0, 1, path);
        Assert.False(reorder.Success);
        Assert.True(File.Exists(path));

        var rotate = PdfMerger.RotatePage(document, 0, 1, path);
        Assert.False(rotate.Success);
        Assert.True(File.Exists(path));

        var delete = PdfMerger.DeletePage(document, 0, path);
        Assert.False(delete.Success);
        Assert.True(File.Exists(path));

        var extract = PdfMerger.ExtractPages(document, "1-2", path);
        Assert.False(extract.Success);
        Assert.True(File.Exists(path));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void MergeRejectsOutputEqualToOneOfTheSources()
    {
        var path = PdfWriter.Write(Path.Combine(_directory, "source.pdf"), pages: 2);
        var original = File.ReadAllBytes(path);

        var result = PdfMerger.Merge([new PdfMergeSource(path)], path);

        Assert.False(result.Success);
        Assert.True(File.Exists(path));
        Assert.Equal(original, File.ReadAllBytes(path));
    }
}
