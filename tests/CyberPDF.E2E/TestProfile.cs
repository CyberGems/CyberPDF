using System.Globalization;
using System.Text;
using CyberPDF.Common.Settings;

namespace CyberPDF.E2E;

/// <summary>
/// Throwaway profile for one end-to-end run. Every file the app writes lives
/// under <see cref="Root"/>, which is passed through
/// <see cref="AppPaths.UserDataDirEnvVar"/>, so the real profile is never
/// touched. The folder is removed on dispose even when the test failed.
/// </summary>
internal sealed class TestProfile : IDisposable
{
    public TestProfile()
    {
        Root = Path.Combine(Path.GetTempPath(), "cyberpdf-e2e-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string SettingsFile => Path.Combine(Root, "settings.json");

    public SettingsStore Store => new(SettingsFile);

    /// <summary>Writes a two-page PDF whose second page contains <paramref name="needle"/>.</summary>
    public string WritePdf(string needle)
    {
        var path = Path.Combine(Root, "e2e.pdf");
        File.WriteAllBytes(path, BuildPdf("alpha", needle));
        return path;
    }

    /// <summary>Writes a named two-page PDF with distinct text on each page.</summary>
    public string WriteNamedPdf(string fileName, string firstPageText, string secondPageText)
    {
        var path = Path.Combine(Root, fileName);
        File.WriteAllBytes(path, BuildPdf(firstPageText, secondPageText));
        return path;
    }

    /// <summary>Settings plus the newest app log, for a failure message.</summary>
    public string Describe()
    {
        var builder = new StringBuilder();
        builder.AppendLine(CultureInfo.InvariantCulture, $"profile: {Root}");
        builder.AppendLine(File.Exists(SettingsFile)
            ? File.ReadAllText(SettingsFile)
            : "(no settings.json)");

        var logs = Path.Combine(Root, "logs");
        if (Directory.Exists(logs))
        {
            foreach (var log in Directory.GetFiles(logs).OrderByDescending(File.GetLastWriteTimeUtc).Take(1))
            {
                builder.AppendLine(CultureInfo.InvariantCulture, $"--- {Path.GetFileName(log)} ---");
                builder.AppendLine(File.ReadAllText(log));
            }
        }
        return builder.ToString();
    }

    public void Dispose()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
                return;
            }
            catch (IOException)
            {
                Thread.Sleep(200);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    // Minimal but structurally valid two-page PDF. Offsets are computed while
    // building, so the xref table is exact and PDFium parses it without repair.
    private static byte[] BuildPdf(string firstPageText, string secondPageText)
    {
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Kids[3 0 R 5 0 R]/Count 2>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 7 0 R>>>>/Contents 4 0 R>>",
            Stream(TextContent(firstPageText)),
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Resources<</Font<</F1 7 0 R>>>>/Contents 6 0 R>>",
            Stream(TextContent(secondPageText)),
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>",
        };

        var body = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>(objects.Count);
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(body.Length);
            body.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }

        var xrefStart = body.Length;
        body.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            body.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }
        body.Append(CultureInfo.InvariantCulture,
            $"trailer\n<</Size {objects.Count + 1}/Root 1 0 R>>\nstartxref\n{xrefStart}\n%%EOF\n");

        // Every byte written is ASCII, so one char is one byte and the offsets
        // collected above stay valid in the encoded output.
        return Encoding.ASCII.GetBytes(body.ToString());
    }

    private static string TextContent(string text)
        => $"BT /F1 24 Tf 72 720 Td ({text}) Tj ET";

    private static string Stream(string content)
        => $"<</Length {Encoding.ASCII.GetByteCount(content)}>>stream\n{content}\nendstream";
}
