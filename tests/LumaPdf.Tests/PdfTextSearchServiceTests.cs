using System.IO;
using System.Text;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfTextSearchServiceTests
{
    [Fact]
    public async Task SearchAsync_FindsMatchesAndReturnsPageContext()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var filePath = Path.Combine(directory, "searchable.pdf");

        try
        {
            File.WriteAllBytes(filePath, CreateTextPdf(
                "First page contains LumaSearchToken here.",
                "Second page has another lumasearchtoken match."));

            var results = await new PdfTextSearchService().SearchAsync(filePath, "LumaSearchToken", CancellationToken.None);

            Assert.Equal(2, results.Count);
            Assert.Equal(new[] { 1, 2 }, results.Select(result => result.PageNumber));
            Assert.Contains("contains", results[0].Before, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("LumaSearchToken", results[0].Match);
            Assert.Contains("here", results[0].After, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("lumasearchtoken", results[1].Match);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static byte[] CreateTextPdf(params string[] pageTexts)
    {
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            $"<</Type/Pages/Kids[{string.Join(" ", Enumerable.Range(0, pageTexts.Length).Select(index => $"{3 + index * 2} 0 R"))}]/Count {pageTexts.Length}>>"
        };

        for (var index = 0; index < pageTexts.Length; index++)
        {
            var pageId = 3 + index * 2;
            var contentId = pageId + 1;
            objects.Add($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Resources<</Font<</F1 {3 + pageTexts.Length * 2} 0 R>>>>/Contents {contentId} 0 R>>");
            var content = $"BT /F1 12 Tf 50 750 Td ({pageTexts[index]}) Tj ET";
            objects.Add($"<</Length {Encoding.ASCII.GetByteCount(content)}>>\nstream\n{content}\nendstream");
        }

        objects.Add("<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>");
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var index = 0; index < objects.Count; index++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
            pdf.Append($"{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }

        var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
        pdf.Append($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1))
            pdf.Append($"{offset:D10} 00000 n \n");
        pdf.Append($"trailer\n<</Size {offsets.Count}/Root 1 0 R>>\nstartxref\n{xrefOffset}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
