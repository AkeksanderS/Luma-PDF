using LumaPdf.Models;
using UglyToad.PdfPig;

namespace LumaPdf.Services;

public sealed class PdfTextSearchService : IPdfTextSearchService
{
    private const int ContextLength = 45;
    private const int MaxResults = 10_000;

    public async Task<IReadOnlyList<PdfSearchResult>> SearchAsync(string filePath, string query, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(query);

        return await Task.Run(() =>
        {
            var validatedPath = PdfInputPolicy.ValidateFile(filePath);
            using var document = PdfDocument.Open(validatedPath);
            PdfInputPolicy.ValidatePageCount(document.NumberOfPages);
            var results = new List<PdfSearchResult>();

            for (var pageNumber = 1; pageNumber <= document.NumberOfPages; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var text = document.GetPage(pageNumber).Text;
                var searchFrom = 0;

                while ((searchFrom = text.IndexOf(query, searchFrom, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    var beforeStart = Math.Max(0, searchFrom - ContextLength);
                    var before = text[beforeStart..searchFrom];
                    if (beforeStart > 0)
                        before = "…" + before;

                    var afterStart = searchFrom + query.Length;
                    var afterLength = Math.Min(ContextLength, text.Length - afterStart);
                    var after = text.Substring(afterStart, afterLength);
                    if (afterStart + afterLength < text.Length)
                        after += "…";

                    results.Add(new PdfSearchResult(pageNumber, before, text.Substring(searchFrom, query.Length), after));
                    searchFrom += query.Length;
                    if (results.Count >= MaxResults)
                        return (IReadOnlyList<PdfSearchResult>)results;
                }
            }

            return (IReadOnlyList<PdfSearchResult>)results;
        }, cancellationToken);
    }
}
