using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfPageViewModelTests
{
    [Fact]
    public void SetGeometry_UsesRenderBudgetForTheRequestedZoom()
    {
        var page = CreatePage(new ControlledRenderer());
        var geometry = new PdfiumRenderingService.PageGeometry(612, 792);

        page.SetGeometry(geometry, 1);
        var initial = RenderBudget.Measure(612, 792, 110);
        Assert.Equal(initial.Width, page.ReservedWidth);
        Assert.Equal(initial.Height, page.ReservedHeight);

        page.UpdateReservedHeight(2);
        var zoomed = RenderBudget.Measure(612, 792, 220);
        Assert.Equal(zoomed.Width, page.ReservedWidth);
        Assert.Equal(zoomed.Height, page.ReservedHeight);
    }

    [Theory]
    [InlineData(612, 792)]
    [InlineData(792, 612)]
    public async Task LoadedBitmap_DoesNotChangeMeasuredPageLayout(double widthPoints, double heightPoints)
    {
        var page = CreatePage(new ControlledRenderer());
        page.SetGeometry(new PdfiumRenderingService.PageGeometry(widthPoints, heightPoints), 1);
        var width = page.ReservedWidth;
        var height = page.ReservedHeight;

        await page.EnsureLoadedAsync(1, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(width, page.ReservedWidth);
        Assert.Equal(height, page.ReservedHeight);
    }

    [Fact]
    public void MixedOrientationGeometry_ReservesDistinctStableShapes()
    {
        var portrait = CreatePage(new ControlledRenderer());
        var landscape = CreatePage(new ControlledRenderer());

        portrait.SetGeometry(new PdfiumRenderingService.PageGeometry(612, 792), 1);
        landscape.SetGeometry(new PdfiumRenderingService.PageGeometry(792, 612), 1);

        Assert.True(portrait.ReservedHeight > portrait.ReservedWidth);
        Assert.True(landscape.ReservedWidth > landscape.ReservedHeight);
        Assert.Equal(portrait.ReservedWidth, landscape.ReservedHeight);
        Assert.Equal(portrait.ReservedHeight, landscape.ReservedWidth);
    }

    [Fact]
    public async Task InvalidateWithPreserveImage_KeepsPreviousBitmapUntilReplacementIsReady()
    {
        var renderer = new ControlledRenderer();
        var page = CreatePage(renderer);

        await page.EnsureLoadedAsync(1, cancellationToken: TestContext.Current.CancellationToken);
        var previous = page.PageImage;
        Assert.NotNull(previous);

        page.Invalidate(preserveImage: true);
        Assert.Same(previous, page.PageImage);

        await page.EnsureLoadedAsync(1.1, cancellationToken: TestContext.Current.CancellationToken);
        Assert.NotSame(previous, page.PageImage);
    }

    [Fact]
    public async Task CanceledRender_DoesNotPublishItsBitmap()
    {
        var renderer = new ControlledRenderer { BlockNextRender = true };
        var page = CreatePage(renderer);
        var loading = page.EnsureLoadedAsync(1, cancellationToken: TestContext.Current.CancellationToken);
        await renderer.RenderStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        page.Invalidate();
        renderer.ReleaseRender.TrySetResult();
        await loading.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        Assert.Null(page.PageImage);
        Assert.False(page.IsBusy);
    }

    private static PdfPageViewModel CreatePage(ControlledRenderer renderer) =>
        new(1, new PdfDocumentInfo("sample.pdf", 1), renderer, new EmptyTextLayer());

    private sealed class EmptyTextLayer : IPdfTextLayerService
    {
        public Task<IReadOnlyList<PdfTextLine>> GetPageLinesAsync(string filePath, int pageNumber, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PdfTextLine>>([]);
    }

    private sealed class ControlledRenderer : IPdfRenderingService
    {
        public bool BlockNextRender { get; set; }
        public TaskCompletionSource RenderStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseRender { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(new PdfDocumentInfo(filePath, 1));

        public async Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken)
        {
            if (BlockNextRender)
            {
                BlockNextRender = false;
                RenderStarted.SetResult();
                await ReleaseRender.Task.WaitAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return CreateBitmap((int)Math.Round(zoom * 100));
        }

        public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken) =>
            Task.FromResult<BitmapSource>(CreateBitmap(1));

        private static BitmapSource CreateBitmap(int size)
        {
            var bitmap = BitmapSource.Create(Math.Max(1, size), 1, 96, 96, PixelFormats.Bgra32, null, new byte[Math.Max(1, size) * 4], Math.Max(1, size) * 4);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
