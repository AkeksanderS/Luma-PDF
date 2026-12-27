using System.IO;
using System.Text;
using LumaPdf.Models;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PageOcrServiceTests
{
    [Fact]
    public void Measure_UsesPrototypeDpi() => Assert.Equal((1700, 2200), PageOcrService.Measure(612, 792, 10000));

    [Theory]
    [InlineData(0, 100, 10000)]
    [InlineData(double.NaN, 100, 10000)]
    [InlineData(3601, 100, 20000)]
    [InlineData(360, 360, 999)]
    [InlineData(1801, 1800, 10000)]
    public void Measure_RejectsInvalidOrOversizedPages(double width, double height, uint limit) =>
        Assert.Throws<InvalidDataException>(() => PageOcrService.Measure(width, height, limit));

    [Fact]
    public void Measure_AllowsExactPixelBudget() => Assert.Equal((5000, 5000), PageOcrService.Measure(1800, 1800, 10000));

    [Fact]
    public async Task Recognize_RejectsInvalidPageAndHonorsPreCanceledRequest()
    {
        var service = new PageOcrService();
        var document = new PdfDocumentInfo("unused.pdf", 1);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RecognizeAsync(document, 0, "en-US", CancellationToken.None));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RecognizeAsync(document, 1, "en-US", cancellation.Token));
    }

    [Fact]
    public async Task Recognize_RealPdfPage_WhenEnglishOcrIsInstalled()
    {
        if (!PageOcrService.Languages().Any(language => language.LanguageTag.Equals("en-US", StringComparison.OrdinalIgnoreCase)))
            Assert.Skip("Windows English OCR is not installed.");
        var path = Path.Combine(Path.GetTempPath(), $"luma-ocr-{Guid.NewGuid():N}.pdf");
        const string content = "BT /F1 32 Tf 60 700 Td (Hello world from Windows OCR) Tj ET";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>", "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>", $"<< /Length {content.Length} >>\nstream\n{content}\nendstream"];
        using (var stream = new MemoryStream())
        {
            void Write(string value) { var bytes = Encoding.ASCII.GetBytes(value); stream.Write(bytes); }
            Write("%PDF-1.4\n");
            var offsets = new List<long>();
            for (int i = 0; i < objects.Length; i++) { offsets.Add(stream.Position); Write($"{i + 1} 0 obj\n{objects[i]}\nendobj\n"); }
            long xref = stream.Position;
            Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
            foreach (long offset in offsets) Write($"{offset:0000000000} 00000 n \n");
            Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
            await File.WriteAllBytesAsync(path, stream.ToArray(), TestContext.Current.CancellationToken);
        }
        try
        {
            var result = await new PageOcrService().RecognizeAsync(new PdfDocumentInfo(path, 1), 1, "en-US", CancellationToken.None);
            Assert.Contains("Hello world", result, StringComparison.OrdinalIgnoreCase);
        }
        finally { File.Delete(path); }
    }
}
