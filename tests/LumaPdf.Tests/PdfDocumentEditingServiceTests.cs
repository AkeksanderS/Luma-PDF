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
}
