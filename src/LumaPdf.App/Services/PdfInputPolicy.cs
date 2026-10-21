using System.IO;

namespace LumaPdf.Services;

/// <summary>
/// Applies inexpensive limits before an untrusted document reaches a PDF parser.
/// This is a first line of defence and does not replace parser-process isolation.
/// </summary>
public static class PdfInputPolicy
{
    public const long MaxFileSizeBytes = 500L * 1024 * 1024;
    public const int MaxPageCount = 10_000;
    private const int HeaderSearchLength = 1_024;

    public static string ValidateFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("Файл не найден.", fullPath);

        if (!Path.GetExtension(fullPath).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Можно открыть только файл PDF с расширением .pdf.");

        var fileInfo = new FileInfo(fullPath);
        if (fileInfo.Length == 0)
            throw new InvalidDataException("Файл PDF пуст.");
        if (fileInfo.Length > MaxFileSizeBytes)
            throw new InvalidDataException($"Размер PDF превышает безопасный предел {MaxFileSizeBytes / 1024 / 1024} МБ.");

        Span<byte> header = stackalloc byte[HeaderSearchLength];
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bytesRead = stream.Read(header);
        if (!ContainsPdfHeader(header[..bytesRead]))
            throw new InvalidDataException("Файл не похож на корректный PDF-документ.");

        return fullPath;
    }

    public static void ValidatePageCount(int pageCount)
    {
        if (pageCount < 1)
            throw new InvalidDataException("В PDF нет страниц.");
        if (pageCount > MaxPageCount)
            throw new InvalidDataException($"В PDF слишком много страниц. Максимум: {MaxPageCount:N0}.");
    }

    private static bool ContainsPdfHeader(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> signature = "%PDF-"u8;
        return bytes.IndexOf(signature) >= 0;
    }
}
