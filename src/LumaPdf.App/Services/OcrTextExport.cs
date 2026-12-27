using System.IO;
using System.Text;

namespace LumaPdf.Services;

internal static class OcrTextExport
{
    internal static void Save(string destination, string sourcePdf, string text)
    {
        var path = Path.GetFullPath(destination);
        if (!string.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(path, Path.GetFullPath(sourcePdf), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Выберите отдельный файл с расширением .txt.");

        // Never replace an existing entry: it may alias the source document.
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(text);
            File.Move(temporary, path, false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
