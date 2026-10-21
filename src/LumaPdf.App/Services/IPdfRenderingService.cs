using System.Windows.Media.Imaging;
using LumaPdf.Models;

namespace LumaPdf.Services;

public interface IPdfRenderingService
{
    Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken);
    Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken);
    Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken);
}
