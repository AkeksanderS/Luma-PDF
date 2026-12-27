using System.IO;
using System.Text;
using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public class SecurityLimitsTests
{
    [Fact]
    public void MeasureConvertsPointsToPixels() => Assert.Equal((1224, 1584), RenderBudget.Measure(612, 792, 144));

    [Theory]
    [InlineData(1.0, 110)]
    [InlineData(0.25, 28)]
    [InlineData(3.0, 330)]
    [InlineData(4.0, 420)]
    public void PdfiumZoomUsesBoundedDpi(double zoom, int expectedDpi) =>
        Assert.Equal(expectedDpi, PdfiumRenderingService.DpiForZoom(zoom));

    [Fact]
    public void PdfiumHeightUsesSameBudgetAsRendering()
    {
        var geometry = new PdfiumRenderingService.PageGeometry(612, 792);

        Assert.Equal(RenderBudget.Measure(612, 792, 110).Height,
            PdfiumRenderingService.MeasureHeight(geometry, 1));
        Assert.Equal(RenderBudget.Measure(612, 792, 220).Height,
            PdfiumRenderingService.MeasureHeight(geometry, 2));
    }

    [Fact]
    public void ExactBudgetIsAllowed() => Assert.Equal((8000, 4000), RenderBudget.Measure(8000, 4000, 72));

    [Theory]
    [InlineData(8001, 4000)]
    [InlineData(16385, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(0, 1)]
    [InlineData(1, -1)]
    public void RejectInvalidImage(double w, double h) =>
        Assert.Throws<InvalidDataException>(() => RenderBudget.Measure(w, h, 72));

    private static Task<string> Read(byte[] bytes) => OpenRequest.ReadAsync(new MemoryStream(bytes), default);

    [Theory]
    [InlineData("")]
    [InlineData(@"C:\Документы\Отчёт.pdf")]
    public async Task ReadValidRequest(string path) => Assert.Equal(path, await Read(Encoding.UTF8.GetBytes(path)));

    [Fact]
    public async Task RejectLargeRequest() => await Assert.ThrowsAsync<InvalidDataException>(() => Read(new byte[OpenRequest.MaxBytes + 1]));

    [Fact]
    public async Task RejectControl() => await Assert.ThrowsAsync<InvalidDataException>(() => Read([65, 0, 66]));

    [Fact]
    public async Task RejectMalformedUtf8() => await Assert.ThrowsAsync<DecoderFallbackException>(() => Read([255]));
}
