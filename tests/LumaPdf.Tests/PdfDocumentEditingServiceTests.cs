using System.IO;
using LumaPdf.Services;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfDocumentEditingServiceTests
{
    [Fact]
    public async Task AddNoteCopyAsync_SavesAndReopensAnnotationWithoutChangingSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.pdf");
        var outputPath = Path.Combine(directory, "with-note.pdf");

        try
        {
            using (var source = new PdfDocument())
            {
                source.AddPage();
                source.AddPage();
                source.Save(sourcePath);
            }

            await new PdfDocumentEditingService().AddNoteCopyAsync(sourcePath, 2, "Тестовая заметка", 0.25, 0.75, outputPath);

            using var original = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Import);
            using var edited = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(2, original.Pages.Count);
            Assert.Equal(0, original.Pages[1].Annotations.Count);
            Assert.Equal(2, edited.Pages.Count);
            Assert.Single(edited.Pages[1].Annotations);
            Assert.Equal("Тестовая заметка", edited.Pages[1].Annotations[0].Contents);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RotatePageCopyAsync_ChangesOnlySelectedPageRotation()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var sourcePath = Path.Combine(directory, "source.pdf");
        var outputPath = Path.Combine(directory, "rotated.pdf");

        try
        {
            using (var source = new PdfDocument())
            {
                source.AddPage();
                source.AddPage();
                source.Save(sourcePath);
            }

            await new PdfDocumentEditingService().RotatePageCopyAsync(sourcePath, 2, 90, outputPath);

            using var original = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Import);
            using var rotated = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(0, original.Pages[1].Rotate);
            Assert.Equal(0, rotated.Pages[0].Rotate);
            Assert.Equal(90, rotated.Pages[1].Rotate);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExtractPagesCopyAsync_CopiesRequestedRangesOnly()
    {
        var directory = CreateTestDirectory();
        var sourcePath = CreatePdf(directory, "source.pdf", pageCount: 4);
        var outputPath = Path.Combine(directory, "extracted.pdf");

        try
        {
            await new PdfDocumentEditingService().ExtractPagesCopyAsync(sourcePath, "1, 3-4", outputPath);

            using var output = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(3, output.Pages.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RemovePagesCopyAsync_CreatesCopyWithoutSelectedPages()
    {
        var directory = CreateTestDirectory();
        var sourcePath = CreatePdf(directory, "source.pdf", pageCount: 4);
        var outputPath = Path.Combine(directory, "remaining.pdf");

        try
        {
            await new PdfDocumentEditingService().RemovePagesCopyAsync(sourcePath, "2-3", outputPath);

            using var original = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Import);
            using var output = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(4, original.Pages.Count);
            Assert.Equal(2, output.Pages.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task RotatePagesCopyAsync_RotatesOnlySelectedRange()
    {
        var directory = CreateTestDirectory();
        var sourcePath = CreatePdf(directory, "source.pdf", pageCount: 3);
        var outputPath = Path.Combine(directory, "rotated.pdf");

        try
        {
            await new PdfDocumentEditingService().RotatePagesCopyAsync(sourcePath, "1,3", 90, outputPath);

            using var output = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(90, output.Pages[0].Rotate);
            Assert.Equal(0, output.Pages[1].Rotate);
            Assert.Equal(90, output.Pages[2].Rotate);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task MergeCopiesAsync_CombinesAllInputDocuments()
    {
        var directory = CreateTestDirectory();
        var firstPath = CreatePdf(directory, "first.pdf", pageCount: 1);
        var secondPath = CreatePdf(directory, "second.pdf", pageCount: 2);
        var outputPath = Path.Combine(directory, "merged.pdf");

        try
        {
            await new PdfDocumentEditingService().MergeCopiesAsync([firstPath, secondPath], outputPath);

            using var output = PdfReader.Open(outputPath, PdfDocumentOpenMode.Import);
            Assert.Equal(3, output.Pages.Count);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTestDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"LumaPdfTests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static string CreatePdf(string directory, string fileName, int pageCount)
    {
        var path = Path.Combine(directory, fileName);
        using var document = new PdfDocument();
        for (var page = 0; page < pageCount; page++)
            document.AddPage();
        document.Save(path);
        return path;
    }
}
