using System.IO;
using System.Text;

namespace LumaPdf.Services;

public static class OpenRequest
{
    public const int MaxBytes = 128 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static async Task<string> ReadAsync(Stream stream, CancellationToken token)
    {
        byte[] data = new byte[MaxBytes + 1];
        int used = 0;
        while (used < data.Length)
        {
            int count = await stream.ReadAsync(data.AsMemory(used), token);
            if (count == 0) break;
            used += count;
        }
        if (used > MaxBytes) throw new InvalidDataException("Request too long.");
        string path = Utf8.GetString(data, 0, used);
        if (path.Length > 32767 || path.Any(char.IsControl))
            throw new InvalidDataException("Invalid path.");
        return path;
    }
}
