using CyberPDF.Core.Documents;
using CyberPDF.Core.Text;
using Xunit;

namespace CyberPDF.Tests;

/// <summary>
/// Engine edge cases around document opening: password-protected files and
/// corrupt/truncated input. These run against real PDFium.
/// </summary>
[Collection("pdfium")]
public sealed class PdfEdgeCaseTests : IDisposable
{
    private readonly string _directory;

    public PdfEdgeCaseTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "cyberpdf-edge-" + Guid.NewGuid().ToString("N"));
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
    public void EncryptedDocumentRequiresPasswordThenAcceptsUserAndOwner()
    {
        var path = PdfWriter.WriteEncrypted(
            Path.Combine(_directory, "protected.pdf"),
            pages: 2,
            userPassword: "secret",
            ownerPassword: "owner");

        var missing = PdfDocument.Open(path);
        Assert.False(missing.Success);
        Assert.Equal(PdfOpenError.PasswordRequired, missing.Error);

        var wrong = PdfDocument.Open(path, "not-the-password");
        Assert.False(wrong.Success);
        Assert.Equal(PdfOpenError.WrongPassword, wrong.Error);

        var opened = PdfDocument.Open(path, "secret");
        Assert.True(opened.Success, $"Open failed: {opened.Error}");
        using (var document = opened.Document!)
        {
            Assert.Equal(2, document.PageCount);
            var layer = TextExtractor.Extract(document, 0);
            Assert.Contains("quick brown fox", layer.Text);
        }

        var owner = PdfDocument.Open(path, "owner");
        Assert.True(owner.Success, $"Owner password open failed: {owner.Error}");
        owner.Document?.Dispose();
    }

    [Fact]
    public void TruncatedDocumentReportsInvalidFormatCleanly()
    {
        var path = PdfWriter.Write(Path.Combine(_directory, "truncated.pdf"), pages: 2);
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes[..(bytes.Length / 2)]);

        var result = PdfDocument.Open(path);

        Assert.False(result.Success);
        Assert.Equal(PdfOpenError.InvalidFormat, result.Error);
    }
}
