using System.IO;
using LumaPdf.Services;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfDocumentEditingServiceTests
{
    [Fact]
    public async Task ValidEdit_DoesNotReplaceExistingDestination()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAsync<IOException>(() => new PdfDocumentEditingService().RotatePageCopyAsync(source, 1, 90, output));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(6, PdfTextColor.Black, 0, 0, 0)]
    [InlineData(12, PdfTextColor.Red, 1, 0, 0)]
    [InlineData(24, PdfTextColor.Blue, 0, 0, 1)]
    [InlineData(72, PdfTextColor.Green, 0, 0.502, 0)]
    public async Task AddTextCopyAsync_AppliesFontSizeAndColor(double size, PdfTextColor color, double red, double green, double blue)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            await new PdfDocumentEditingService().AddTextCopyAsync(source, 1, "Text", 0, 0, output, size, color);
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
            var letter = pdf.GetPage(1).Letters[0];
            Assert.InRange(letter.FontSize, size - 0.01, size + 0.01);
            var rgb = letter.Color.ToRGBValues();
            Assert.Equal(red, rgb.r, 2);
            Assert.Equal(green, rgb.g, 2);
            Assert.Equal(blue, rgb.b, 2);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(5.99)]
    [InlineData(72.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public async Task AddTextCopyAsync_RejectsInvalidFontSizeWithoutReplacingFiles(double size)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new PdfDocumentEditingService().AddTextCopyAsync(source, 1, "Text", 0, 0, output, size));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task AddTextCopyAsync_RejectsUnknownColor()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => new PdfDocumentEditingService().AddTextCopyAsync(source, 1, "Text", 0, 0, output, 12, (PdfTextColor)99));
            Assert.False(File.Exists(output));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0.25, 0.75)]
    public async Task AddTextCopyAsync_UsesSelectedPosition(double x, double y)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            await new PdfDocumentEditingService().AddTextCopyAsync(source, 1, "Text", x, y, output);
            using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
            var page = pdf.GetPage(1);
            var letter = page.Letters[0];
            Assert.InRange(letter.StartBaseLine.X, x * page.Width - 1, x * page.Width + 1);
            Assert.InRange(letter.StartBaseLine.Y, page.Height * (1 - y) - 20, page.Height * (1 - y));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(-0.01, 0)]
    [InlineData(0, 1.01)]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.PositiveInfinity)]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public async Task AddTextCopyAsync_RejectsInvalidOrNonFittingCoordinates(double x, double y)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        var existing = new byte[] { 1, 2, 3 };
        File.WriteAllBytes(output, existing);
        try
        {
            var action = () => new PdfDocumentEditingService().AddTextCopyAsync(source, 1, "Text", x, y, output);
            if (!double.IsFinite(x) || !double.IsFinite(y) || x < 0 || x > 1 || y < 0 || y > 1)
                await Assert.ThrowsAsync<ArgumentOutOfRangeException>(action);
            else
                await Assert.ThrowsAsync<InvalidOperationException>(action);
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task AddTextCopyAsync_AddsExtractableTextOnlyToSelectedPageAndPreservesSource()
    {
        var directory = CreateTestDirectory();
        var sourcePath = CreatePdf(directory, "source.pdf", 2);
        var outputPath = Path.Combine(directory, "text.pdf");
        var originalBytes = File.ReadAllBytes(sourcePath);
        try
        {
            await new PdfDocumentEditingService().AddTextCopyAsync(sourcePath, 2, "Привет PDF", 0.25, 0.75, outputPath);
            Assert.Equal(originalBytes, File.ReadAllBytes(sourcePath));
            using var output = UglyToad.PdfPig.PdfDocument.Open(outputPath);
            Assert.Equal(2, output.NumberOfPages);
            Assert.DoesNotContain("Привет", output.GetPage(1).Text);
            Assert.Contains("Привет PDF", output.GetPage(2).Text);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task AddTextCopyAsync_RejectsInvalidInputWithoutReplacingFiles()
    {
        var directory = CreateTestDirectory();
        var sourcePath = CreatePdf(directory, "source.pdf", 1);
        var outputPath = Path.Combine(directory, "output.pdf");
        var sourceBytes = File.ReadAllBytes(sourcePath);
        var existing = new byte[] { 1, 2, 3 };
        File.WriteAllBytes(outputPath, existing);
        var service = new PdfDocumentEditingService();
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddTextCopyAsync(sourcePath, 1, "Text", 0, 0, sourcePath));
            await Assert.ThrowsAsync<ArgumentException>(() => service.AddTextCopyAsync(sourcePath, 1, "bad\ntext", 0, 0, outputPath));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddTextCopyAsync(sourcePath, 2, "Text", 0, 0, outputPath));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddTextCopyAsync(sourcePath, 1, new string('W', 200), 0, 0, outputPath));
            Assert.Equal(sourceBytes, File.ReadAllBytes(sourcePath));
            Assert.Equal(existing, File.ReadAllBytes(outputPath));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddTextCopyAsync_RejectsRotatedOrCroppedPages(bool rotated)
    {
        var directory = CreateTestDirectory();
        var sourcePath = Path.Combine(directory, "source.pdf");
        var outputPath = Path.Combine(directory, "output.pdf");
        try
        {
            using (var source = new PdfDocument())
            {
                var page = source.AddPage();
                if (rotated)
                    page.Rotate = 90;
                else
                    page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XRect(10, 10, 200, 200));
                source.Save(sourcePath);
            }
            await Assert.ThrowsAsync<InvalidOperationException>(() => new PdfDocumentEditingService().AddTextCopyAsync(sourcePath, 1, "Text", 0, 0, outputPath));
            Assert.False(File.Exists(outputPath));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(0.999, false)]
    [InlineData(1.001, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public async Task AddTextCopyAsync_ValidatesUserUnitWithoutDamagingDestination(double userUnit, bool supported)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                document.AddPage().Elements.SetReal("/UserUnit", userUnit);
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            byte[] existing = [1, 2, 3];
            var service = new PdfDocumentEditingService();
            if (supported)
            {
                await service.AddTextCopyAsync(source, 1, "Text", 0, 0, output);
                using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
                Assert.Contains("Text", pdf.GetPage(1).Text);
            }
            else
            {
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddTextCopyAsync(source, 1, "Text", 0, 0, output));
                Assert.False(File.Exists(output));
                File.WriteAllBytes(output, existing);
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddTextCopyAsync(source, 1, "Text", 0, 0, output));
                Assert.Equal(existing, File.ReadAllBytes(output));
            }
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData("absent", true)]
    [InlineData("integer-one", true)]
    [InlineData("real-one", true)]
    [InlineData("zero", false)]
    [InlineData("negative", false)]
    [InlineData("other", false)]
    [InlineData("string", false)]
    [InlineData("null", false)]
    public async Task EditingOperations_ValidateUserUnit(string kind, bool supported)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                var elements = document.AddPage().Elements;
                switch (kind)
                {
                    case "integer-one": elements.SetInteger("/UserUnit", 1); break;
                    case "real-one": elements.SetReal("/UserUnit", 1); break;
                    case "zero": elements.SetInteger("/UserUnit", 0); break;
                    case "negative": elements.SetReal("/UserUnit", -1); break;
                    case "other": elements.SetReal("/UserUnit", 2); break;
                    case "string": elements.SetString("/UserUnit", "1"); break;
                    case "null": elements["/UserUnit"] = PdfNull.Value; break;
                }
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            var service = new PdfDocumentEditingService();
            for (var operation = 0; operation < 3; operation++)
            {
                var output = Path.Combine(directory, $"output{operation}.pdf");
                Task Edit() => operation switch
                {
                    0 => service.AddTextCopyAsync(source, 1, "Text", 0, 0, output),
                    1 => service.AddRectangleCopyAsync(source, 1, 0, 0, output),
                    _ => service.AddEllipseCopyAsync(source, 1, 0, 0, output)
                };
                if (supported)
                {
                    await Edit();
                    Assert.True(File.Exists(output));
                }
                else
                {
                    byte[] existing = [1, 2, 3];
                    await Assert.ThrowsAsync<InvalidOperationException>(Edit);
                    Assert.False(File.Exists(output));
                    File.WriteAllBytes(output, existing);
                    await Assert.ThrowsAsync<InvalidOperationException>(Edit);
                    Assert.Equal(existing, File.ReadAllBytes(output));
                }
            }
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(false, "/Square")]
    [InlineData(true, "/Circle")]
    public async Task AddShapeCopyAsync_SavesStandardAnnotationAndPreservesSource(bool ellipse, string subtype)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 2);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        try
        {
            var service = new PdfDocumentEditingService();
            if (ellipse) await service.AddEllipseCopyAsync(source, 2, 0.25, 0.25, output);
            else await service.AddRectangleCopyAsync(source, 2, 0.25, 0.25, output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var pdf = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Empty(pdf.Pages[0].Annotations);
            Assert.Single(pdf.Pages[1].Annotations);
            var annotation = pdf.Pages[1].Annotations[0];
            Assert.Equal(subtype, annotation.Elements.GetName("/Subtype"));
            Assert.Equal(pdf.Pages[1].Width.Point * 0.25, annotation.Rectangle.X1, 2);
            Assert.Equal(pdf.Pages[1].Height.Point * 0.75 - 50, annotation.Rectangle.Y1, 2);
            Assert.Equal(100, annotation.Rectangle.X2 - annotation.Rectangle.X1, 2);
            Assert.Equal(50, annotation.Rectangle.Y2 - annotation.Rectangle.Y1, 2);
            using var image = PDFtoImage.Conversion.ToImage(File.ReadAllBytes(output), 1, options: new PDFtoImage.RenderOptions(WithAnnotations: true));
            var hasRed = false;
            for (var y = 0; y < image.Height && !hasRed; y++)
                for (var x = 0; x < image.Width && !hasRed; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    hasRed = pixel.Red > 150 && pixel.Green < 100 && pixel.Blue < 100;
                }
            Assert.True(hasRed, "PDFium не отобразил красную аннотацию.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddShapeCopyAsync_CustomSizeAndColorRenderInRealPdf(bool ellipse)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        try
        {
            var service = new PdfDocumentEditingService();
            if (ellipse) await service.AddEllipseCopyAsync(source, 1, 0.2, 0.2, output, 160, 80, PdfTextColor.Blue);
            else await service.AddRectangleCopyAsync(source, 1, 0.2, 0.2, output, 160, 80, PdfTextColor.Blue);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var pdf = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Single(pdf.Pages[0].Annotations);
            var annotation = pdf.Pages[0].Annotations[0];
            Assert.Equal(160, annotation.Rectangle.X2 - annotation.Rectangle.X1, 2);
            Assert.Equal(80, annotation.Rectangle.Y2 - annotation.Rectangle.Y1, 2);
            Assert.Equal(ellipse ? "/Circle" : "/Square", annotation.Elements.GetName("/Subtype"));
            using var image = PDFtoImage.Conversion.ToImage(File.ReadAllBytes(output), 0, options: new PDFtoImage.RenderOptions(WithAnnotations: true));
            var hasBlue = false;
            for (var y = 0; y < image.Height && !hasBlue; y++)
                for (var x = 0; x < image.Width && !hasBlue; x++)
                {
                    var pixel = image.GetPixel(x, y);
                    hasBlue = pixel.Blue > 150 && pixel.Red < 100 && pixel.Green < 100;
                }
            Assert.True(hasBlue, "PDFium не отобразил синий контур.");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(double.NaN, 50)]
    [InlineData(9, 50)]
    [InlineData(501, 50)]
    [InlineData(100, double.PositiveInfinity)]
    [InlineData(100, 9)]
    [InlineData(100, 501)]
    public async Task AddShapeCopyAsync_RejectsInvalidDimensions(double width, double height)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddRectangleCopyAsync(source, 1, 0, 0, output, width, height));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddEllipseCopyAsync(source, 1, 0, 0, output, width, height));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task AddRectangleCopyAsync_RejectsInvalidPlacementWithoutReplacingFiles()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddRectangleCopyAsync(source, 1, double.NaN, 0, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddRectangleCopyAsync(source, 1, 1, 1, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddRectangleCopyAsync(source, 1, 0, 0, source));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task AddEllipseCopyAsync_RejectsUnsupportedPagesWithoutReplacingOutput(int kind)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        byte[] existing = [1, 2, 3];
        try
        {
            using (var document = new PdfDocument())
            {
                var page = document.AddPage();
                if (kind == 0) page.Rotate = 90;
                if (kind == 1) page.CropBox = new PdfRectangle(new PdfSharp.Drawing.XRect(10, 10, 200, 200));
                if (kind == 2) page.MediaBox = new PdfRectangle(new PdfSharp.Drawing.XRect(10, 10, 300, 400));
                if (kind == 3) page.Elements.SetReal("/UserUnit", 2);
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            File.WriteAllBytes(output, existing);
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddEllipseCopyAsync(source, 1, 0, 0, output));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task AddEllipseCopyAsync_RejectsInvalidPlacementWithoutReplacingFiles()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddEllipseCopyAsync(source, 1, double.NaN, 0, output));
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.AddEllipseCopyAsync(source, 2, 0, 0, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddEllipseCopyAsync(source, 1, 1, 1, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddEllipseCopyAsync(source, 1, 0, 0, source));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PageInsertion_PreservesOutlineAndItsDestination(bool duplicate)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                document.AddPage();
                var target = document.AddPage();
                document.Outlines.Add("Chapter", target);
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            var service = new PdfDocumentEditingService();
            if (duplicate) await service.DuplicatePagesCopyAsync(source, "1", output);
            else await service.InsertBlankPageCopyAsync(source, 1, output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Modify);
            Assert.Single(result.Outlines);
            Assert.Equal("Chapter", result.Outlines[0].Title);
            var destinationPage = Assert.IsType<PdfPage>(result.Outlines[0].DestinationPage);
            Assert.Equal(result.Pages[2].Reference, destinationPage.Reference);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PageInsertion_WithMultipleFormFields_PreservesFormOrRefusesSafely(bool duplicate)
    {
        var directory = CreateTestDirectory();
        var source = CreateFormPdf(directory);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        try
        {
            var service = new PdfDocumentEditingService();
            if (duplicate)
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DuplicatePagesCopyAsync(source, "1", output));
                Assert.Contains("форм", error.Message, StringComparison.OrdinalIgnoreCase);
                Assert.False(File.Exists(output));
                byte[] existing = [1, 2, 3];
                File.WriteAllBytes(output, existing);
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.DuplicatePagesCopyAsync(source, "2", output));
                Assert.Equal(existing, File.ReadAllBytes(output));
            }
            else
            {
                await service.InsertBlankPageCopyAsync(source, 1, output);
                using var result = PdfReader.Open(output, PdfDocumentOpenMode.Modify);
                var fields = result.Internals.Catalog.Elements.GetDictionary("/AcroForm")!.Elements.GetArray("/Fields")!;
                Assert.Equal(2, fields.Elements.Count);
                var first = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)fields.Elements[0]).Value;
                var second = (PdfDictionary)((PdfSharp.Pdf.Advanced.PdfReference)fields.Elements[1]).Value;
                Assert.Equal("alpha", first.Elements.GetString("/V"));
                Assert.Equal("beta", second.Elements.GetString("/V"));
                var firstKids = first.Elements.GetArray("/Kids")!;
                var secondKids = second.Elements.GetArray("/Kids")!;
                Assert.Equal(2, firstKids.Elements.Count);
                Assert.Single(secondKids.Elements);
                Assert.Equal(2, result.Pages[0].Annotations.Count);
                Assert.Empty(result.Pages[1].Annotations);
                Assert.Single(result.Pages[2].Annotations);
                Assert.Equal(result.Pages[0].Annotations[0].Reference, firstKids.Elements[0]);
                Assert.Equal(result.Pages[2].Annotations[0].Reference, firstKids.Elements[1]);
                Assert.Equal(result.Pages[0].Annotations[1].Reference, secondKids.Elements[0]);
                using var independent = UglyToad.PdfPig.PdfDocument.Open(output);
                Assert.Equal(3, independent.NumberOfPages);
                Assert.True(independent.TryGetForm(out var form));
                Assert.Equal(2, form!.Fields.Count);
            }
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task DuplicatePagesCopyAsync_InsertsDuplicatesAfterSelectedPagesAndPreservesSource()
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                for (var i = 1; i <= 4; i++)
                    document.AddPage().Width = PdfSharp.Drawing.XUnit.FromPoint(100 * i);
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().DuplicatePagesCopyAsync(source, "3-4,1,3", output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Equal(new double[] { 100, 100, 200, 300, 300, 400, 400 },
                Enumerable.Range(0, result.Pages.Count).Select(i => result.Pages[i].Width.Point).ToArray());
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task ReorderPagesCopyAsync_SavesRequestedOrderAndPreservesSource()
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "reordered.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                for (var i = 1; i <= 4; i++)
                    document.AddPage().Width = PdfSharp.Drawing.XUnit.FromPoint(100 * i);
                document.Save(source);
            }

            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().ReorderPagesCopyAsync(source, [4, 2, 1, 3], output);

            Assert.Equal(original, File.ReadAllBytes(source));
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Equal(new double[] { 400, 200, 100, 300 },
                Enumerable.Range(0, result.Pages.Count).Select(index => result.Pages[index].Width.Point).ToArray());
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(new[] { 1, 2, 2 })]
    [InlineData(new[] { 1, 2 })]
    [InlineData(new[] { 1, 2, 4 })]
    public async Task ReorderPagesCopyAsync_RejectsInvalidOrderWithoutChangingFiles(int[] pageOrder)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 3);
        var output = Path.Combine(directory, "reordered.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                new PdfDocumentEditingService().ReorderPagesCopyAsync(source, pageOrder, output));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void ValidatePageOrder_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => PdfDocumentEditingService.ValidatePageOrder(null!, 3));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2-1")]
    [InlineData("3")]
    [InlineData("abc")]
    public async Task DuplicatePagesCopyAsync_RejectsInvalidRangeWithoutChangingFiles(string range)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 2);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAnyAsync<ArgumentException>(() => new PdfDocumentEditingService().DuplicatePagesCopyAsync(source, range, output));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task DuplicatePagesCopyAsync_RejectsSourceAsDestination()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 1);
        var original = File.ReadAllBytes(source);
        try
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => new PdfDocumentEditingService().DuplicatePagesCopyAsync(source, "1", source));
            Assert.Equal(original, File.ReadAllBytes(source));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task DuplicatePagesCopyAsync_RejectsOutputOverPageLimitWithoutReplacingDestination()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", PdfInputPolicy.MaxPageCount / 2 + 1);
        var output = Path.Combine(directory, "output.pdf");
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => new PdfDocumentEditingService().DuplicatePagesCopyAsync(source, $"1-{PdfInputPolicy.MaxPageCount / 2 + 1}", output));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData("absent", true, 0)]
    [InlineData("one", true, 1)]
    [InlineData("other", true, 2)]
    [InlineData("negative", false, 0)]
    [InlineData("zero", false, 0)]
    [InlineData("string", false, 0)]
    [InlineData("null", false, 0)]
    public async Task InsertBlankPageCopyAsync_ValidatesAndPreservesUserUnit(string kind, bool supported, double expected)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                var elements = document.AddPage().Elements;
                switch (kind)
                {
                    case "one": elements.SetInteger("/UserUnit", 1); break;
                    case "other": elements.SetReal("/UserUnit", 2); break;
                    case "negative": elements.SetReal("/UserUnit", -2); break;
                    case "zero": elements.SetReal("/UserUnit", 0); break;
                    case "string": elements.SetString("/UserUnit", "1"); break;
                    case "null": elements["/UserUnit"] = PdfNull.Value; break;
                }
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            var service = new PdfDocumentEditingService();
            if (supported)
            {
                await service.InsertBlankPageCopyAsync(source, 1, output);
                using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
                Assert.Equal(kind != "absent", result.Pages[1].Elements.ContainsKey("/UserUnit"));
                if (kind != "absent") Assert.Equal(expected, result.Pages[1].Elements.GetReal("/UserUnit"));
            }
            else
            {
                byte[] existing = [1, 2, 3];
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.InsertBlankPageCopyAsync(source, 1, output));
                Assert.False(File.Exists(output));
                File.WriteAllBytes(output, existing);
                await Assert.ThrowsAsync<InvalidOperationException>(() => service.InsertBlankPageCopyAsync(source, 1, output));
                Assert.Equal(existing, File.ReadAllBytes(output));
            }
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task InsertBlankPageCopyAsync_InsertsEmptyPageWithSelectedGeometry(int selected)
    {
        var directory = CreateTestDirectory();
        var source = Path.Combine(directory, "source.pdf");
        var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var document = new PdfDocument())
            {
                var first = document.AddPage();
                first.MediaBox = new PdfRectangle(new PdfSharp.Drawing.XRect(10, 20, 300, 400));
                first.CropBox = new PdfRectangle(new PdfSharp.Drawing.XRect(30, 40, 200, 250));
                first.Rotate = 90;
                first.Elements.SetReal("/UserUnit", 2);
                first.Annotations.Add(new PdfSharp.Pdf.Annotations.PdfTextAnnotation { Contents = "note" });
                document.AddPage().Width = PdfSharp.Drawing.XUnit.FromPoint(500);
                document.Save(source);
            }
            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().InsertBlankPageCopyAsync(source, selected, output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Equal(3, result.Pages.Count);
            var reference = result.Pages[selected - 1];
            var blank = result.Pages[selected];
            Assert.Equal(reference.MediaBox.ToString(), blank.MediaBox.ToString());
            Assert.Equal(reference.EffectiveCropBoxReadOnly.ToString(), blank.EffectiveCropBoxReadOnly.ToString());
            Assert.Equal(reference.Rotate, blank.Rotate);
            Assert.Equal(reference.Elements.GetReal("/UserUnit"), blank.Elements.GetReal("/UserUnit"));
            Assert.Empty(blank.Annotations);
            Assert.Equal(500, result.Pages[selected == 1 ? 2 : 1].Width.Point);
            using var content = UglyToad.PdfPig.PdfDocument.Open(output);
            Assert.Empty(content.GetPage(selected + 1).Letters);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task InsertBlankPageCopyAsync_RejectsInvalidPageWithoutChangingFiles(int page)
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", 2);
        var output = Path.Combine(directory, "output.pdf");
        var original = File.ReadAllBytes(source);
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            var service = new PdfDocumentEditingService();
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.InsertBlankPageCopyAsync(source, page, output));
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.InsertBlankPageCopyAsync(source, 1, source));
            Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task InsertBlankPageCopyAsync_RejectsOutputOverPageLimit()
    {
        var directory = CreateTestDirectory();
        var source = CreatePdf(directory, "source.pdf", PdfInputPolicy.MaxPageCount);
        var output = Path.Combine(directory, "output.pdf");
        byte[] existing = [1, 2, 3];
        File.WriteAllBytes(output, existing);
        try
        {
            await Assert.ThrowsAsync<InvalidDataException>(() => new PdfDocumentEditingService().InsertBlankPageCopyAsync(source, 1, output));
            Assert.Equal(existing, File.ReadAllBytes(output));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { Directory.Delete(directory, recursive: true); }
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

    private static string CreateFormPdf(string directory)
    {
        // Separate field and widget dictionaries, with one field represented on both pages.
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [8 0 R 9 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Annots [10 0 R] >>",
            "<< /Fields [6 0 R 7 0 R] /NeedAppearances true >>",
            "<< /FT /Tx /T (first) /V (alpha) /Kids [8 0 R 10 0 R] >>",
            "<< /FT /Tx /T (second) /V (beta) /Kids [9 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Rect [10 10 100 30] /Parent 6 0 R /P 3 0 R >>",
            "<< /Type /Annot /Subtype /Widget /Rect [10 40 100 60] /Parent 7 0 R /P 3 0 R >>",
            "<< /Type /Annot /Subtype /Widget /Rect [10 10 100 30] /Parent 6 0 R /P 4 0 R >>"
        ];
        var text = new System.Text.StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(text.Length);
            text.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = text.Length;
        text.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) text.Append($"{offset:D10} 00000 n \n");
        text.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        var path = Path.Combine(directory, "form.pdf");
        File.WriteAllText(path, text.ToString(), System.Text.Encoding.ASCII);
        return path;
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
