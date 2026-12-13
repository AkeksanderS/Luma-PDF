using System.IO;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using PDFtoImage;
using LumaPdf.Models;

namespace LumaPdf.Services;

public sealed class PdfiumRenderingService : IPdfRenderingService
{
    private readonly PdfRenderQueue _renderQueue = new();

    public async Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken)
    {
        var validatedPath = PdfInputPolicy.ValidateFile(filePath);

        var count = await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(validatedPath);
            return Conversion.GetPageCount(stream);
        }, cancellationToken);

        PdfInputPolicy.ValidatePageCount(count);

        return new PdfDocumentInfo(validatedPath, count);
    }

    public async Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken)
    {
        var dpi = Math.Clamp((int)Math.Round(110 * zoom), 45, 420);
        return await RenderAsync(document, zeroBasedPage, new RenderOptions(Dpi: dpi), $"{zoom:P0} zoom", PdfRenderPriority.CurrentPage, cancellationToken);
    }

    public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken) =>
        RenderAsync(document, zeroBasedPage, new RenderOptions(Dpi: 72, Width: 140, Height: 180, WithAspectRatio: true), "thumbnail", PdfRenderPriority.Thumbnail, cancellationToken);

    private Task<BitmapSource> RenderAsync(PdfDocumentInfo document, int zeroBasedPage, RenderOptions options, string renderKind, PdfRenderPriority priority, CancellationToken cancellationToken) =>
        _renderQueue.EnqueueAsync(priority, token => RenderCoreAsync(document, zeroBasedPage, options, renderKind, token), cancellationToken);

    private static async Task<BitmapSource> RenderCoreAsync(PdfDocumentInfo document, int zeroBasedPage, RenderOptions options, string renderKind, CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var validatedPath = PdfInputPolicy.ValidateFile(document.FilePath);
                using var pdfStream = File.OpenRead(validatedPath);
                if (options.Width is null || options.Height is null)
                {
                    var size = Conversion.GetPageSize(pdfStream, zeroBasedPage, leaveOpen: true);
                    var target = RenderBudget.Measure(size.Width, size.Height, options.Dpi);
                    options = options with { Width = target.Width, Height = target.Height, WithAspectRatio = false };
                    pdfStream.Position = 0;
                    cancellationToken.ThrowIfCancellationRequested();
                }
                using var imageStream = new MemoryStream();
                Conversion.SavePng(imageStream, pdfStream, zeroBasedPage, password: null, options: options);
                cancellationToken.ThrowIfCancellationRequested();

                imageStream.Position = 0;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = imageStream;
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }, cancellationToken);
        }
        finally
        {
            System.Diagnostics.Trace.TraceInformation("PDFium rendered page {0} ({1}) in {2:F0} ms", zeroBasedPage + 1, renderKind, timer.Elapsed.TotalMilliseconds);
        }
    }
}
