using System.Globalization;
using System.Security.Cryptography;
using System.Text;

// The PDF 1.4 standard security handler (R2/V1) is defined in terms of MD5 and
// RC4. This test helper implements that legacy specification on purpose; the
// warning is about using MD5 for new security designs, which this is not.
#pragma warning disable CA5351

namespace CyberPDF.Tests;

/// <summary>
/// Writes minimal but valid PDF files for the integration tests. Each page has a
/// real text stream, so text extraction and rendering have something to find
/// without shipping binary fixtures in the repository.
/// </summary>
internal static class PdfWriter
{
    /// <summary>
    /// Builds a document with the given number of pages and lines of text per
    /// page. Page size is A4 in points.
    /// </summary>
    public static string Write(string path, int pages, int linesPerPage = 20, int rotate = 0)
        => WriteDocument(path, pages, linesPerPage, rotate, outline: null);

    /// <summary>
    /// Builds a document with a two level outline: a chapter on the first page,
    /// a section under it on the second, and a second chapter on the last page.
    /// </summary>
    public static string WriteWithOutline(string path, int pages)
        => WriteDocument(path, pages, 1, 0, outline: new OutlinePlan(pages));

    private sealed record OutlinePlan(int Pages);

    private static string WriteDocument(string path, int pages, int linesPerPage, int rotate, OutlinePlan? outline)
    {
        var objects = new SortedDictionary<int, byte[]>();

        var fontId = 3 + pages * 2;
        var catalog = outline is null
            ? "<</Type/Catalog/Pages 2 0 R>>"
            : $"<</Type/Catalog/Pages 2 0 R/Outlines {fontId + 1} 0 R>>";
        objects[1] = Encoding.ASCII.GetBytes(catalog);

        var kids = string.Join(" ", Enumerable.Range(0, pages).Select(i => $"{3 + i * 2} 0 R"));
        objects[2] = Encoding.ASCII.GetBytes($"<</Type/Pages/Count {pages}/Kids[{kids}]>>");

        for (var i = 0; i < pages; i++)
        {
            var pageId = 3 + i * 2;
            var contentId = pageId + 1;
            var rotateEntry = rotate == 0 ? string.Empty : $"/Rotate {rotate}";
            objects[pageId] = Encoding.ASCII.GetBytes(
                $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]{rotateEntry}" +
                $"/Resources<</Font<</F1 {fontId} 0 R>>>>/Contents {contentId} 0 R>>");

            var content = new StringBuilder("BT /F1 11 Tf 50 800 Td 14 TL\n");
            for (var line = 1; line <= linesPerPage; line++)
            {
                content.Append(CultureInfo.InvariantCulture, $"({PageLine(i + 1, line)}) Tj T*\n");
            }
            content.Append("ET");
            var bytes = Encoding.ASCII.GetBytes(content.ToString());
            var stream = new List<byte>();
            stream.AddRange(Encoding.ASCII.GetBytes($"<</Length {bytes.Length}>>stream\n"));
            stream.AddRange(bytes);
            stream.AddRange(Encoding.ASCII.GetBytes("\nendstream"));
            objects[contentId] = stream.ToArray();
        }

        objects[fontId] = Encoding.ASCII.GetBytes("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>");

        if (outline is not null)
        {
            var root = fontId + 1;
            var chapterOne = root + 1;
            var section = chapterOne + 1;
            var chapterTwo = section + 1;
            var firstPage = 3;
            var secondPage = 5;
            var lastPage = 3 + (outline.Pages - 1) * 2;

            objects[root] = Encoding.ASCII.GetBytes(
                $"<</Type/Outlines/First {chapterOne} 0 R/Last {chapterTwo} 0 R/Count 3>>");
            objects[chapterOne] = Encoding.ASCII.GetBytes(
                $"<</Title(Chapter 1)/Parent {root} 0 R/First {section} 0 R/Last {section} 0 R" +
                $"/Next {chapterTwo} 0 R/Dest[{firstPage} 0 R/XYZ 0 842 0]/Count 1>>");
            objects[section] = Encoding.ASCII.GetBytes(
                $"<</Title(Section 1.1)/Parent {chapterOne} 0 R/Dest[{secondPage} 0 R/XYZ 0 842 0]>>");
            objects[chapterTwo] = Encoding.ASCII.GetBytes(
                $"<</Title(Chapter 2)/Parent {root} 0 R/Prev {chapterOne} 0 R" +
                $"/Dest[{lastPage} 0 R/XYZ 0 842 0]>>");
        }

        using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
        var offsets = new Dictionary<int, long>();
        output.Write(Encoding.ASCII.GetBytes("%PDF-1.7\n"));

        foreach (var (id, body) in objects)
        {
            offsets[id] = output.Position;
            output.Write(Encoding.ASCII.GetBytes($"{id} 0 obj\n"));
            output.Write(body);
            output.Write(Encoding.ASCII.GetBytes("\nendobj\n"));
        }

        var xrefPosition = output.Position;
        var maxId = objects.Keys.Max();
        output.Write(Encoding.ASCII.GetBytes($"xref\n0 {maxId + 1}\n"));
        output.Write(Encoding.ASCII.GetBytes("0000000000 65535 f \n"));
        for (var id = 1; id <= maxId; id++)
        {
            output.Write(Encoding.ASCII.GetBytes($"{offsets[id]:D10} 00000 n \n"));
        }
        output.Write(Encoding.ASCII.GetBytes(
            $"trailer\n<</Size {maxId + 1}/Root 1 0 R>>\nstartxref\n{xrefPosition}\n%%EOF\n"));

        return path;
    }

    private static string PageLine(int page, int line)
        => $"Page {page} line {line}: the quick brown fox jumps over the lazy dog";

    /// <summary>
    /// Writes a minimal password-protected PDF using the standard security
    /// handler with 40-bit RC4 (R2/V1), supported by every PDF reader including
    /// PDFium. Used to test the password paths that used to have no coverage.
    /// </summary>
    public static string WriteEncrypted(string path, int pages, string userPassword, string ownerPassword = "owner")
    {
        var fileId = Encoding.ASCII.GetBytes("CyberPDFTestID01");
        var paddedUser = PadPassword(userPassword);
        var paddedOwner = PadPassword(ownerPassword);

        // Algorithm 3 (R2): O is the padded user password encrypted with the
        // owner-password key; Algorithm 2 derives the file key; Algorithm 4
        // computes U by encrypting the padding string with that file key.
        var ownerKey = MD5.HashData(paddedOwner)[..5];
        var ownerValue = Rc4(ownerKey, paddedUser);
        var keyMaterial = new List<byte>();
        keyMaterial.AddRange(paddedUser);
        keyMaterial.AddRange(ownerValue);
        keyMaterial.AddRange(BitConverter.GetBytes(-44));
        keyMaterial.AddRange(fileId);
        var fileKey = MD5.HashData(keyMaterial.ToArray())[..5];
        var userValue = Rc4(fileKey, PaddingBytes);

        var objects = new SortedDictionary<int, byte[]>();
        var fontId = 3 + pages * 2;
        var encryptId = fontId + 1;
        objects[1] = Encoding.ASCII.GetBytes("<</Type/Catalog/Pages 2 0 R>>");
        var kids = string.Join(" ", Enumerable.Range(0, pages).Select(i => $"{3 + i * 2} 0 R"));
        objects[2] = Encoding.ASCII.GetBytes($"<</Type/Pages/Count {pages}/Kids[{kids}]>>");

        for (var i = 0; i < pages; i++)
        {
            var pageId = 3 + i * 2;
            var contentId = pageId + 1;
            objects[pageId] = Encoding.ASCII.GetBytes(
                $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]" +
                $"/Resources<</Font<</F1 {fontId} 0 R>>>>/Contents {contentId} 0 R>>");
            var content = $"BT /F1 12 Tf 50 800 Td ({PageLine(i + 1, 1)}) Tj ET";
            var encryptedContent = Rc4(ObjectKey(fileKey, contentId), Encoding.ASCII.GetBytes(content));
            var stream = new List<byte>();
            stream.AddRange(Encoding.ASCII.GetBytes($"<</Length {encryptedContent.Length}>>stream\n"));
            stream.AddRange(encryptedContent);
            stream.AddRange(Encoding.ASCII.GetBytes("\nendstream"));
            objects[contentId] = stream.ToArray();
        }

        objects[fontId] = Encoding.ASCII.GetBytes("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>");
        objects[encryptId] = Encoding.ASCII.GetBytes(
            $"<</Filter/Standard/V 1/R 2/Length 40/O <{Convert.ToHexString(ownerValue)}>/U <{Convert.ToHexString(userValue)}>/P -44>>");

        using var output = new FileStream(path, FileMode.Create, FileAccess.Write);
        var offsets = new Dictionary<int, long>();
        output.Write(Encoding.ASCII.GetBytes("%PDF-1.4\n"));
        foreach (var (id, body) in objects)
        {
            offsets[id] = output.Position;
            output.Write(Encoding.ASCII.GetBytes($"{id} 0 obj\n"));
            output.Write(body);
            output.Write(Encoding.ASCII.GetBytes("\nendobj\n"));
        }

        var xrefPosition = output.Position;
        var maxId = objects.Keys.Max();
        output.Write(Encoding.ASCII.GetBytes($"xref\n0 {maxId + 1}\n"));
        output.Write(Encoding.ASCII.GetBytes("0000000000 65535 f \n"));
        for (var id = 1; id <= maxId; id++)
        {
            output.Write(Encoding.ASCII.GetBytes($"{offsets[id]:D10} 00000 n \n"));
        }
        var idHex = Convert.ToHexString(fileId);
        output.Write(Encoding.ASCII.GetBytes(
            $"trailer\n<</Size {maxId + 1}/Root 1 0 R/Encrypt {encryptId} 0 R/ID[<{idHex}><{idHex}>]>>\n" +
            $"startxref\n{xrefPosition}\n%%EOF\n"));
        return path;
    }

    private static readonly byte[] PaddingBytes =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    private static byte[] PadPassword(string? password)
    {
        var padded = new byte[32];
        var bytes = Encoding.Latin1.GetBytes(password ?? string.Empty);
        var copied = Math.Min(bytes.Length, 32);
        Array.Copy(bytes, padded, copied);
        for (var i = copied; i < 32; i++)
        {
            padded[i] = PaddingBytes[i - copied];
        }
        return padded;
    }

    private static byte[] ObjectKey(byte[] fileKey, int objectNumber)
    {
        var input = new byte[fileKey.Length + 5];
        Array.Copy(fileKey, input, fileKey.Length);
        input[^5] = (byte)(objectNumber & 0xFF);
        input[^4] = (byte)((objectNumber >> 8) & 0xFF);
        input[^3] = (byte)((objectNumber >> 16) & 0xFF);
        var hash = MD5.HashData(input);
        return hash[..Math.Min(fileKey.Length + 5, 16)];
    }

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        var state = new byte[256];
        for (var i = 0; i < state.Length; i++)
        {
            state[i] = (byte)i;
        }
        var j = 0;
        for (var i = 0; i < state.Length; i++)
        {
            j = (j + state[i] + key[i % key.Length]) & 0xFF;
            (state[i], state[j]) = (state[j], state[i]);
        }
        var result = new byte[data.Length];
        var x = 0;
        j = 0;
        for (var k = 0; k < data.Length; k++)
        {
            x = (x + 1) & 0xFF;
            j = (j + state[x]) & 0xFF;
            (state[x], state[j]) = (state[j], state[x]);
            result[k] = (byte)(data[k] ^ state[(state[x] + state[j]) & 0xFF]);
        }
        return result;
    }
}
