using LumaPdf.Models;

namespace LumaPdf.Services;

public interface IPdfTextSearchService
{
    Task<IReadOnlyList<PdfSearchResult>> SearchAsync(string filePath, string query, CancellationToken cancellationToken);
}
