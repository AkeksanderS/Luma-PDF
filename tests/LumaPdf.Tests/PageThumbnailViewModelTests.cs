using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PageThumbnailViewModelTests
{
    [Fact]
    public async Task EnsurePreviewAsync_RetriesTransientFailureAndDisplaysThumbnail()
    {
        var renderer = new ThumbnailRenderer(failuresBeforeSuccess: 1);
        var thumbnail = new PageThumbnailViewModel(1, new PdfDocumentInfo("sample.pdf", 1), renderer);

        await thumbnail.EnsurePreviewAsync();

        Assert.NotNull(thumbnail.Preview);
        Assert.False(thumbnail.PreviewLoadFailed);
        Assert.Equal(2, renderer.ThumbnailRenderCount);
    }

    [Fact]
    public async Task RetryPreviewCommand_RetriesAfterAutomaticAttemptsFail()
    {
        var renderer = new ThumbnailRenderer(failuresBeforeSuccess: 2);
        var thumbnail = new PageThumbnailViewModel(1, new PdfDocumentInfo("sample.pdf", 1), renderer);

        await thumbnail.EnsurePreviewAsync();
        Assert.Null(thumbnail.Preview);
        Assert.True(thumbnail.PreviewLoadFailed);

        await thumbnail.RetryPreviewCommand.ExecuteAsync(null);

        Assert.NotNull(thumbnail.Preview);
        Assert.False(thumbnail.PreviewLoadFailed);
        Assert.Equal(3, renderer.ThumbnailRenderCount);
    }

    private sealed class ThumbnailRenderer(int failuresBeforeSuccess) : IPdfRenderingService
    {
        public int ThumbnailRenderCount { get; private set; }

        public Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(new PdfDocumentInfo(filePath, 1));

        public Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken) =>
            Task.FromResult(CreateBitmap());

        public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken)
        {
            ThumbnailRenderCount++;
            return ThumbnailRenderCount <= failuresBeforeSuccess
                ? Task.FromException<BitmapSource>(new IOException("Temporary render failure."))
                : Task.FromResult(CreateBitmap());
        }

        private static BitmapSource CreateBitmap()
        {
            var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 0, 0 }, 4);
            bitmap.Freeze();
            return bitmap;
        }
    }
}
