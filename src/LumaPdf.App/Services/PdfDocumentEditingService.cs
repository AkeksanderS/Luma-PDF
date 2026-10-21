using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Annotations;

namespace LumaPdf.Services;

public sealed class PdfDocumentEditingService
{
    public Task RotatePageCopyAsync(string sourcePath, int oneBasedPage, int degrees, string destinationPath) =>
        Task.Run(() => RotatePageCopy(sourcePath, oneBasedPage, degrees, destinationPath));

    public Task AddNoteCopyAsync(string sourcePath, int oneBasedPage, string contents, double normalizedX, double normalizedY, string destinationPath) =>
        Task.Run(() => AddNoteCopy(sourcePath, oneBasedPage, contents, normalizedX, normalizedY, destinationPath));

    private static void AddNoteCopy(string sourcePath, int oneBasedPage, string contents, double normalizedX, double normalizedY, string destinationPath)
    {
        if (!double.IsFinite(normalizedX) || normalizedX is < 0 or > 1 || !double.IsFinite(normalizedY) || normalizedY is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(normalizedX), "Координаты заметки должны находиться внутри страницы.");

        var source = PdfInputPolicy.ValidateFile(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");

        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify))
            {
                PdfInputPolicy.ValidatePageCount(document.Pages.Count);
                if (oneBasedPage < 1 || oneBasedPage > document.Pages.Count)
                    throw new ArgumentOutOfRangeException(nameof(oneBasedPage));

                var page = document.Pages[oneBasedPage - 1];
                var size = Math.Min(24, Math.Min(page.Width.Point, page.Height.Point));
                if (size <= 0)
                    throw new InvalidDataException("Некорректный размер страницы PDF.");
                var left = Math.Clamp(normalizedX * page.Width.Point - size / 2, 0, page.Width.Point - size);
                var bottom = Math.Clamp((1 - normalizedY) * page.Height.Point - size / 2, 0, page.Height.Point - size);
                var annotation = new PdfTextAnnotation
                {
                    Title = "Luma PDF",
                    Subject = "Заметка",
                    Contents = contents,
                    Icon = PdfTextAnnotationIcon.Note,
                    Rectangle = new PdfSharp.Pdf.PdfRectangle(new XRect(left, bottom, size, size))
                };
                page.Annotations.Add(annotation);
                document.Save(temporaryPath);
            }

            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (oneBasedPage > check.Pages.Count || check.Pages[oneBasedPage - 1].Annotations.Count == 0)
                    throw new InvalidDataException("Проверка сохранённой заметки не пройдена.");
            }

            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void RotatePageCopy(string sourcePath, int oneBasedPage, int degrees, string destinationPath)
    {
        if (degrees is not (90 or -90))
            throw new ArgumentOutOfRangeException(nameof(degrees));

        var source = PdfInputPolicy.ValidateFile(sourcePath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");

        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            int expectedRotation;
            using (var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify))
            {
                PdfInputPolicy.ValidatePageCount(document.Pages.Count);
                if (oneBasedPage < 1 || oneBasedPage > document.Pages.Count)
                    throw new ArgumentOutOfRangeException(nameof(oneBasedPage));

                var page = document.Pages[oneBasedPage - 1];
                expectedRotation = ((page.Rotate + degrees) % 360 + 360) % 360;
                page.Rotate = expectedRotation;
                document.Save(temporaryPath);
            }

            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (oneBasedPage > check.Pages.Count || check.Pages[oneBasedPage - 1].Rotate != expectedRotation)
                    throw new InvalidDataException("Проверка поворота страницы не пройдена.");
            }

            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
