using LumaPdf.Models;

namespace LumaPdf.Services;

public interface IPdfTextLayerService
{
    Task<IReadOnlyList<PdfTextLine>> GetPageLinesAsync(string filePath, int pageNumber, CancellationToken cancellationToken);
}
