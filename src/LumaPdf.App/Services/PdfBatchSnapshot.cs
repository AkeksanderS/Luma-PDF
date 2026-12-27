using System.IO;

namespace LumaPdf.Services;

internal sealed class PdfBatchSnapshot
{
    internal const int MaxBytes = 128 * 1024 * 1024;
    private readonly byte[] _bytes;
    private PdfBatchSnapshot(byte[] bytes) => _bytes = bytes;

    public static Task<PdfBatchSnapshot> CreateAsync(string source) => Task.Run(async () =>
    {
        var path = PdfInputPolicy.ValidateFile(source);
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (input.Length <= 0 || input.Length > MaxBytes)
            throw new InvalidDataException("Размер PDF превышает бюджет снимка (128 МБ) или файл пуст.");
        var bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes);
        if (input.ReadByte() != -1) throw new IOException("Размер PDF изменился во время чтения.");
        return new PdfBatchSnapshot(bytes);
    });

    public Stream OpenRead() => new MemoryStream(_bytes, writable: false);
}
