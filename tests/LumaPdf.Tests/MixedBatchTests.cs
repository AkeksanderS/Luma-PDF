using System.IO;
using LumaPdf.Services;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Xunit;

namespace LumaPdf.Tests;

public sealed class MixedBatchTests
{
    private static readonly ShapeCommand Shape = new(ShapeKind.Rectangle, 0.1, 0.1, 50, 50, PdfTextColor.Red);
    private static readonly TextCommand Text = new("Привет PDF", 0.2, 0.3, 18, PdfTextColor.Blue);

    [Fact]
    public void MixedHistory_PreservesRedoUntilConfirmed()
    {
        var batch = new ShapeBatch();
        batch.Add(Shape); batch.Add(Text); batch.Undo();
        Assert.False(batch.Add(Shape, () => false));
        Assert.Equal(new BatchCommand[] { Shape, Text }, batch.History);
        batch.Redo(); Assert.Equal(new BatchCommand[] { Shape, Text }, batch.Commands);
        batch.Undo(); Assert.False(batch.ConfirmSave(() => false));
        Assert.True(batch.Add(Text with { Text = "Другое" }, () => true));
        Assert.False(batch.CanRedo);
    }

    [Fact]
    public async Task MixedSave_ReopensTextAndShapesAndPreservesSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.AddPage(); pdf.Save(source); }
            var original = File.ReadAllBytes(source);
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 2, new BatchCommand[] { Text, Shape, Text with { Text = "Second", Y = 0.5 } }, output);
            Assert.Equal(original, File.ReadAllBytes(source));
            using (var pdf = PdfReader.Open(output, PdfDocumentOpenMode.Import))
            {
                Assert.Empty(pdf.Pages[0].Annotations);
                Assert.Single(pdf.Pages[1].Annotations);
            }
            using var extracted = UglyToad.PdfPig.PdfDocument.Open(output);
            Assert.Contains("Привет PDF", extracted.GetPage(2).Text);
            Assert.Contains("Second", extracted.GetPage(2).Text);
            Assert.Empty(extracted.GetPage(1).Text);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task SaveAfterUndo_OnlyActiveCommandsAreWritten()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var batch = new ShapeBatch(); batch.Add(Text); batch.Add(Shape); batch.Undo();
            await new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1, batch.Commands, output);
            using var result = PdfReader.Open(output, PdfDocumentOpenMode.Import);
            Assert.Empty(result.Pages[0].Annotations);
            using var extracted = UglyToad.PdfPig.PdfDocument.Open(output);
            Assert.Contains("Привет PDF", extracted.GetPage(1).Text);
            Assert.True(batch.CanRedo);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(5, 0.2, "Text")]
    [InlineData(73, 0.2, "Text")]
    [InlineData(12, 1, "Text")]
    [InlineData(12, 0.2, "bad\ntext")]
    public async Task InvalidLaterText_DoesNotPublishPartialPdf(double size, double x, string text)
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.pdf"); var output = Path.Combine(directory, "output.pdf");
        try
        {
            using (var pdf = new PdfDocument()) { pdf.AddPage(); pdf.Save(source); }
            var original = File.ReadAllBytes(source);
            await Assert.ThrowsAnyAsync<Exception>(() => new PdfDocumentEditingService().AddShapeBatchCopyAsync(source, 1,
                new BatchCommand[] { Shape, Text with { FontSize = size, X = x, Text = text } }, output));
            Assert.False(File.Exists(output)); Assert.Equal(original, File.ReadAllBytes(source));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally { Directory.Delete(directory, true); }
    }
}
