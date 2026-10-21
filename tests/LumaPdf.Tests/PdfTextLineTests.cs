using LumaPdf.Models;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfTextLineTests
{
    [Fact]
    public void FromPdfCoordinates_NormalizesBoundsAndFlipsVerticalAxis()
    {
        var line = PdfTextLine.FromPdfCoordinates("text", 10, 80, 50, 60, 100, 100);

        Assert.Equal(0.1, line.Left);
        Assert.Equal(0.2, line.Top);
        Assert.Equal(0.4, line.Width);
        Assert.Equal(0.2, line.Height);
    }

    [Fact]
    public void FromPdfCoordinates_RejectsNonPositivePageSize()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PdfTextLine.FromPdfCoordinates("text", 0, 10, 10, 0, 0, 100));
    }
}
