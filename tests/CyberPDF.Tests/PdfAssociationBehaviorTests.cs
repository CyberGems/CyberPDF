using CyberPDF.Common.Shell;
using Xunit;

namespace CyberPDF.Tests;

public sealed class PdfAssociationBehaviorTests
{
    [Fact]
    public void OtherUserChoiceWinsOverStaleProgrammaticProgId()
    {
        Assert.False(PdfAssociationHelper.MatchesDefaultHandler(
            PdfAssociationHelper.ProgId,
            null,
            "MSEdgePDF",
            null,
            @"C:\Apps\CyberPDF\CyberPDF.exe"));
    }

    [Fact]
    public void UserChoiceMatchingProgIdStillVerifiesTheCommand()
    {
        Assert.False(PdfAssociationHelper.MatchesDefaultHandler(
            null,
            null,
            PdfAssociationHelper.ProgId,
            "\"C:\\Other\\OtherReader.exe\" \"%1\"",
            @"C:\Apps\CyberPDF\CyberPDF.exe"));
    }

    [Fact]
    public void NormalizeExecutablePathStripsSurroundingQuotesAndWhitespace()
    {
        Assert.Equal(
            @"C:\Apps\CyberPDF\CyberPDF.exe",
            PdfAssociationHelper.NormalizeExecutablePath("\"C:\\Apps\\CyberPDF\\CyberPDF.exe\""));
        Assert.Equal(
            @"C:\Apps\CyberPDF\CyberPDF.exe",
            PdfAssociationHelper.NormalizeExecutablePath("  \"C:\\Apps\\CyberPDF\\CyberPDF.exe\"  "));
    }
}
