using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Annotations;

namespace LumaPdf.Services;

public sealed class PdfDocumentEditingService
{
    public Task RotatePageCopyAsync(string sourcePath, int oneBasedPage, int degrees, string destinationPath) =>
        Task.Run(() => RotatePageCopy(sourcePath, oneBasedPage, degrees, destinationPath));

    public Task AddNoteCopyAsync(string sourcePath, int oneBasedPage, string contents, double normalizedX, double normalizedY, string destinationPath) =>
        Task.Run(() => AddNoteCopy(sourcePath, oneBasedPage, contents, normalizedX, normalizedY, destinationPath));

    public Task MergeCopiesAsync(IEnumerable<string> sourcePaths, string destinationPath) =>
        Task.Run(() => MergeCopies(sourcePaths, destinationPath));

    public Task ExtractPagesCopyAsync(string sourcePath, string pageRange, string destinationPath) =>
        Task.Run(() => CopySelectedPages(sourcePath, pageRange, destinationPath, removeSelected: false));

    public Task RemovePagesCopyAsync(string sourcePath, string pageRange, string destinationPath) =>
        Task.Run(() => CopySelectedPages(sourcePath, pageRange, destinationPath, removeSelected: true));

    public Task RotatePagesCopyAsync(string sourcePath, string pageRange, int degrees, string destinationPath) =>
        Task.Run(() => RotatePagesCopy(sourcePath, pageRange, degrees, destinationPath));

    private static void MergeCopies(IEnumerable<string> sourcePaths, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);
        var sources = sourcePaths.Select(PdfInputPolicy.ValidateFile).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (sources.Length < 2)
            throw new InvalidOperationException("Для объединения выберите не менее двух разных PDF-файлов.");

        SaveNewDocument(destinationPath, sources, output =>
        {
            foreach (var source in sources)
            {
                using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
                PdfInputPolicy.ValidatePageCount(input.Pages.Count);
                PdfInputPolicy.ValidatePageCount(checked(output.Pages.Count + input.Pages.Count));
                foreach (var page in input.Pages)
                    output.AddPage(page);
            }
        }, expectedMinimumPages: 2);
    }

    private static void CopySelectedPages(string sourcePath, string pageRange, string destinationPath, bool removeSelected)
    {
        var source = PdfInputPolicy.ValidateFile(sourcePath);
        SaveNewDocument(destinationPath, [source], output =>
        {
            using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            PdfInputPolicy.ValidatePageCount(input.Pages.Count);
            var selectedPages = ParsePageRange(pageRange, input.Pages.Count);
            var selectedPageSet = selectedPages.ToHashSet();
            var pagesToCopy = Enumerable.Range(1, input.Pages.Count)
                .Where(page => removeSelected ? !selectedPageSet.Contains(page) : selectedPageSet.Contains(page));

            foreach (var pageNumber in pagesToCopy)
                output.AddPage(input.Pages[pageNumber - 1]);
        }, expectedMinimumPages: 1);
    }

    private static void RotatePagesCopy(string sourcePath, string pageRange, int degrees, string destinationPath)
    {
        if (degrees is not (90 or -90))
            throw new ArgumentOutOfRangeException(nameof(degrees));

        var source = PdfInputPolicy.ValidateFile(sourcePath);
        SaveNewDocument(destinationPath, [source], output =>
        {
            using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            PdfInputPolicy.ValidatePageCount(input.Pages.Count);
            var selectedPages = ParsePageRange(pageRange, input.Pages.Count).ToHashSet();

            for (var pageNumber = 1; pageNumber <= input.Pages.Count; pageNumber++)
            {
                var page = output.AddPage(input.Pages[pageNumber - 1]);
                if (selectedPages.Contains(pageNumber))
                    page.Rotate = ((page.Rotate + degrees) % 360 + 360) % 360;
            }
        }, expectedMinimumPages: 1);
    }

    private static void SaveNewDocument(string destinationPath, IReadOnlyCollection<string> sourcePaths, Action<PdfDocument> write, int expectedMinimumPages)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var destination = Path.GetFullPath(destinationPath);
        if (sourcePaths.Any(source => string.Equals(source, destination, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");

        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = new PdfDocument())
            {
                write(output);
                if (output.Pages.Count < expectedMinimumPages)
                    throw new InvalidOperationException("После операции в документе не осталось страниц.");
                output.Save(temporaryPath);
            }

            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (check.Pages.Count < expectedMinimumPages)
                    throw new InvalidDataException("Проверка сохранённого PDF не пройдена.");
            }

            File.Move(temporaryPath, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static IReadOnlyList<int> ParsePageRange(string pageRange, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(pageRange))
            throw new ArgumentException("Укажите страницы: например, 1-3,5,8-10.", nameof(pageRange));

        var pages = new SortedSet<int>();
        foreach (var part in pageRange.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var bounds = part.Split('-', StringSplitOptions.TrimEntries);
            if (bounds.Length is < 1 or > 2 || !int.TryParse(bounds[0], out var first))
                throw new ArgumentException("Диапазон страниц должен выглядеть так: 1-3,5,8-10.", nameof(pageRange));

            var last = first;
            if (bounds.Length == 2 && !int.TryParse(bounds[1], out last))
                throw new ArgumentException("Диапазон страниц должен выглядеть так: 1-3,5,8-10.", nameof(pageRange));
            if (first < 1 || last < first || last > pageCount)
                throw new ArgumentOutOfRangeException(nameof(pageRange), $"Укажите страницы от 1 до {pageCount}.");

            for (var page = first; page <= last; page++)
                pages.Add(page);
        }

        if (pages.Count == 0)
            throw new ArgumentException("Укажите хотя бы одну страницу.", nameof(pageRange));
        return pages.ToArray();
    }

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
