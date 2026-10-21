using System.IO;

namespace LumaPdf.Models;

public sealed record PdfDocumentInfo(string FilePath, int PageCount)
{
    public string FileName => Path.GetFileName(FilePath);
}
