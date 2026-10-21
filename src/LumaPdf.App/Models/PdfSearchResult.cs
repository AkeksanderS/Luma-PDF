namespace LumaPdf.Models;

public sealed record PdfSearchResult(int PageNumber, string Before, string Match, string After)
{
    public string Snippet => $"{Before}{Match}{After}";
}
