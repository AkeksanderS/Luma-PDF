using LumaPdf.Models;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfTextSelectionTests
{
    [Fact]
    public void CopyText_CopiesPartialBoundaryLinesAndCompleteIntermediateLines()
    {
        IReadOnlyList<IReadOnlyList<PdfTextLine>> pages =
        [
            [new PdfTextLine("first", 0, 0, 1, 0.1), new PdfTextLine("second", 0, 0.1, 1, 0.1)],
            [new PdfTextLine("third", 0, 0, 1, 0.1), new PdfTextLine("fourth", 0, 0.1, 1, 0.1)]
        ];
        var selection = new PdfTextSelection(
            new PdfTextSelectionPosition(1, 0, 2),
            new PdfTextSelectionPosition(2, 1, 3));

        var text = PdfTextSelection.CopyText(pages, selection);

        Assert.Equal($"rst{Environment.NewLine}second{Environment.NewLine}third{Environment.NewLine}fou", text);
    }

    [Fact]
    public void GetLineRange_NormalizesReverseSelection()
    {
        var selection = new PdfTextSelection(
            new PdfTextSelectionPosition(2, 0, 2),
            new PdfTextSelectionPosition(1, 1, 1));

        var range = PdfTextSelection.GetLineRange(selection, pageNumber: 1, lineIndex: 1, lineLength: 6);

        Assert.Equal((1, 5), range);
    }
}
