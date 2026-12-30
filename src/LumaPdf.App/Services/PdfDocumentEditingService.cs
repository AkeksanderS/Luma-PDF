using System.IO;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Annotations;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Fonts;

namespace LumaPdf.Services;

public enum PdfTextColor { Black, Red, Blue, Green }

public sealed class PdfDocumentEditingService
{
    public const double MinTextFontSize = 6;
    public const double MaxTextFontSize = 72;

    public Task AddTextCopyAsync(string sourcePath, int oneBasedPage, string text, double normalizedX, double normalizedY, string destinationPath, double fontSize = 12, PdfTextColor color = PdfTextColor.Black) =>
        Task.Run(() => AddTextCopy(sourcePath, oneBasedPage, text, normalizedX, normalizedY, destinationPath, fontSize, color));

    public Task RotatePageCopyAsync(string sourcePath, int oneBasedPage, int degrees, string destinationPath) =>
        Task.Run(() => RotatePageCopy(sourcePath, oneBasedPage, degrees, destinationPath));

    public Task AddNoteCopyAsync(string sourcePath, int oneBasedPage, string contents, double normalizedX, double normalizedY, string destinationPath) =>
        Task.Run(() => AddNoteCopy(sourcePath, oneBasedPage, contents, normalizedX, normalizedY, destinationPath));

    public Task AddRectangleCopyAsync(string sourcePath, int oneBasedPage, double normalizedX, double normalizedY, string destinationPath, double width = 100, double height = 50, PdfTextColor color = PdfTextColor.Red) =>
        Task.Run(() => AddShapeCopy(sourcePath, oneBasedPage, normalizedX, normalizedY, destinationPath, false, width, height, color));

    public Task AddEllipseCopyAsync(string sourcePath, int oneBasedPage, double normalizedX, double normalizedY, string destinationPath, double width = 100, double height = 50, PdfTextColor color = PdfTextColor.Red) =>
        Task.Run(() => AddShapeCopy(sourcePath, oneBasedPage, normalizedX, normalizedY, destinationPath, true, width, height, color));

    public async Task AddShapeBatchCopyAsync(string sourcePath, int oneBasedPage, IEnumerable<BatchCommand> commands, string destinationPath)
    {
        var items = CopyBatchCommands(commands);
        var snapshot = await PdfBatchSnapshot.CreateAsync(sourcePath);
        await Task.Run(() => AddShapeBatchCopy(snapshot, sourcePath, oneBasedPage, items, destinationPath));
    }

    internal Task AddShapeBatchCopyAsync(PdfBatchSnapshot snapshot, string sourcePath, int oneBasedPage, IEnumerable<BatchCommand> commands, string destinationPath)
    {
        var items = CopyBatchCommands(commands);
        return Task.Run(() => AddShapeBatchCopy(snapshot, sourcePath, oneBasedPage, items, destinationPath));
    }

    private static BatchCommand[] CopyBatchCommands(IEnumerable<BatchCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        var items = commands.Take(ShapeBatch.MaxCommands + 1).ToArray();
        if (items.Length > ShapeBatch.MaxCommands)
            throw new InvalidOperationException($"В пакете допускается не более {ShapeBatch.MaxCommands} команд.");
        return items;
    }

    public Task MergeCopiesAsync(IEnumerable<string> sourcePaths, string destinationPath) =>
        Task.Run(() => MergeCopies(sourcePaths, destinationPath));

    public Task ExtractPagesCopyAsync(string sourcePath, string pageRange, string destinationPath) =>
        Task.Run(() => CopySelectedPages(sourcePath, pageRange, destinationPath, removeSelected: false));

    public Task RemovePagesCopyAsync(string sourcePath, string pageRange, string destinationPath) =>
        Task.Run(() => CopySelectedPages(sourcePath, pageRange, destinationPath, removeSelected: true));

    public Task DuplicatePagesCopyAsync(string sourcePath, string pageRange, string destinationPath) =>
        Task.Run(() => DuplicatePagesCopy(sourcePath, pageRange, destinationPath));

    public Task ReorderPagesCopyAsync(string sourcePath, IReadOnlyList<int> pageOrder, string destinationPath) =>
        Task.Run(() => ReorderPagesCopy(sourcePath, pageOrder, destinationPath));

    public Task InsertBlankPageCopyAsync(string sourcePath, int oneBasedPage, string destinationPath) =>
        Task.Run(() => InsertBlankPageCopy(sourcePath, oneBasedPage, destinationPath));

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

    private static void DuplicatePagesCopy(string sourcePath, string pageRange, string destinationPath)
    {
        var source = PdfInputPolicy.ValidateFile(sourcePath);
        SaveModifiedDocument(source, destinationPath, output =>
        {
            using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            PdfInputPolicy.ValidatePageCount(input.Pages.Count);
            var selectedPages = ParsePageRange(pageRange, input.Pages.Count).ToHashSet();
            PdfInputPolicy.ValidatePageCount(checked(input.Pages.Count + selectedPages.Count));

            // Imported widgets are not added to the original AcroForm field tree.
            if (output.Internals.Catalog.Elements.ContainsKey("/AcroForm"))
                throw new InvalidOperationException("Дублирование страниц PDF с интерактивными формами не поддерживается: поля могут быть повреждены.");

            foreach (var pageNumber in selectedPages.OrderByDescending(page => page))
                output.Pages.Insert(pageNumber, input.Pages[pageNumber - 1]);
        });
    }

    private static void ReorderPagesCopy(string sourcePath, IReadOnlyList<int> pageOrder, string destinationPath)
    {
        ArgumentNullException.ThrowIfNull(pageOrder);
        var source = PdfInputPolicy.ValidateFile(sourcePath);
        var requestedOrder = pageOrder.ToArray();

        SaveNewDocument(destinationPath, [source], output =>
        {
            using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
            PdfInputPolicy.ValidatePageCount(input.Pages.Count);
            ValidatePageOrder(requestedOrder, input.Pages.Count);

            foreach (var pageNumber in requestedOrder)
                output.AddPage(input.Pages[pageNumber - 1]);
        }, expectedMinimumPages: 1, expectedPageCount: requestedOrder.Length);
    }

    internal static void ValidatePageOrder(IReadOnlyList<int> pageOrder, int pageCount)
    {
        ArgumentNullException.ThrowIfNull(pageOrder);
        PdfInputPolicy.ValidatePageCount(pageCount);
        if (pageOrder.Count != pageCount || pageOrder.Any(page => page < 1 || page > pageCount) ||
            pageOrder.Distinct().Count() != pageCount)
            throw new ArgumentException("Порядок должен содержать каждый номер страницы ровно один раз.", nameof(pageOrder));
    }

    private static void InsertBlankPageCopy(string sourcePath, int oneBasedPage, string destinationPath)
    {
        var source = PdfInputPolicy.ValidateFile(sourcePath);
        SaveModifiedDocument(source, destinationPath, output =>
        {
            PdfInputPolicy.ValidatePageCount(output.Pages.Count);
            if (oneBasedPage < 1 || oneBasedPage > output.Pages.Count)
                throw new ArgumentOutOfRangeException(nameof(oneBasedPage));
            PdfInputPolicy.ValidatePageCount(checked(output.Pages.Count + 1));

            var page = output.Pages[oneBasedPage - 1];
            var userUnit = ReadUserUnit(page);
            if (userUnit is { } unit && (!double.IsFinite(unit) || unit <= 0))
                throw new InvalidOperationException("Некорректное значение UserUnit страницы.");
            var blank = output.Pages.Insert(oneBasedPage);
            blank.MediaBox = page.MediaBox;
            blank.CropBox = page.EffectiveCropBoxReadOnly;
            blank.Rotate = page.Rotate;
            if (userUnit is { } value)
                blank.Elements.SetReal("/UserUnit", value);
        });
    }

    private static double? ReadUserUnit(PdfPage page)
    {
        if (!page.Elements.ContainsKey("/UserUnit"))
            return null;
        var item = page.Elements["/UserUnit"];
        if (item is PdfReference reference)
            item = reference.Value;
        return item switch
        {
            PdfInteger integer => integer.Value,
            PdfReal real => real.Value,
            PdfIntegerObject integer => integer.Value,
            PdfRealObject real => real.Value,
            _ => throw new InvalidOperationException("Некорректное значение UserUnit страницы.")
        };
    }

    private static void SaveModifiedDocument(string source, string destinationPath, Action<PdfDocument> write, Action<PdfDocument>? verify = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");
        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            int expectedPages;
            using (var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify))
            {
                write(document);
                expectedPages = document.Pages.Count;
                document.Save(temporaryPath);
            }
            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (check.Pages.Count != expectedPages)
                    throw new InvalidDataException("Проверка сохранённого PDF не пройдена.");
                verify?.Invoke(check);
            }
            File.Move(temporaryPath, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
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

    private static void SaveNewDocument(string destinationPath, IReadOnlyCollection<string> sourcePaths, Action<PdfDocument> write, int expectedMinimumPages, int? expectedPageCount = null)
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
                if (expectedPageCount is { } expected && output.Pages.Count != expected)
                    throw new InvalidDataException("Проверка количества страниц перед сохранением не пройдена.");
                output.Save(temporaryPath);
            }

            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (check.Pages.Count < expectedMinimumPages)
                    throw new InvalidDataException("Проверка сохранённого PDF не пройдена.");
                if (expectedPageCount is { } expected && check.Pages.Count != expected)
                    throw new InvalidDataException("Проверка количества страниц сохранённого PDF не пройдена.");
            }

            File.Move(temporaryPath, destination, overwrite: false);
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

    private static void AddTextCopy(string sourcePath, int oneBasedPage, string text, double normalizedX, double normalizedY, string destinationPath, double fontSize, PdfTextColor color)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200 || text.Any(char.IsControl))
            throw new ArgumentException("Введите одну строку текста длиной до 200 символов.", nameof(text));
        if (!double.IsFinite(fontSize) || fontSize < MinTextFontSize || fontSize > MaxTextFontSize)
            throw new ArgumentOutOfRangeException(nameof(fontSize), "Размер шрифта должен быть от 6 до 72 пт.");
        var brush = color switch
        {
            PdfTextColor.Black => XBrushes.Black,
            PdfTextColor.Red => XBrushes.Red,
            PdfTextColor.Blue => XBrushes.Blue,
            PdfTextColor.Green => XBrushes.Green,
            _ => throw new ArgumentOutOfRangeException(nameof(color))
        };
        if (!double.IsFinite(normalizedX) || normalizedX is < 0 or > 1 || !double.IsFinite(normalizedY) || normalizedY is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(normalizedX), "Координаты должны быть от 0 до 1.");

        var source = PdfInputPolicy.ValidateFile(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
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
                var media = page.MediaBox;
                var crop = page.EffectiveCropBoxReadOnly;
                if (page.Rotate % 360 != 0 || media.X1 != 0 || media.Y1 != 0 ||
                    crop.X1 != media.X1 || crop.Y1 != media.Y1 || crop.X2 != media.X2 || crop.Y2 != media.Y2 ||
                    ReadUserUnit(page) is not (null or 1))
                    throw new InvalidOperationException("Добавление текста поддерживается только на неповёрнутых и необрезанных страницах с обычным масштабом.");

                using (var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
                {
                    var font = TextFont.Create(fontSize);
                    var size = graphics.MeasureString(text, font);
                    var width = page.Width.Point;
                    var height = page.Height.Point;
                    var x = normalizedX * width;
                    var y = normalizedY * height;
                    if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 ||
                        !double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width <= 0 || size.Height <= 0 ||
                        size.Width + 1 > width - x || size.Height + 1 > height - y)
                        throw new InvalidOperationException("Текст не помещается в выбранном месте страницы.");
                    graphics.DrawString(text, font, brush, new XRect(x, y, size.Width + 1, size.Height + 1), XStringFormats.TopLeft);
                }
                document.Save(temporaryPath);
            }
            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (oneBasedPage > check.Pages.Count)
                    throw new InvalidDataException("Проверка сохранённого PDF не пройдена.");
            }
            File.Move(temporaryPath, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static class TextFont
    {
        static TextFont()
        {
            GlobalFontSettings.UseWindowsFontsUnderWindows = true;
        }

        internal static XFont Create(double size) => new("Arial", size, XFontStyleEx.Regular);
    }

    private static void AddShapeBatchCopy(PdfBatchSnapshot snapshot, string sourcePath, int oneBasedPage, IReadOnlyList<BatchCommand> commands, string destinationPath)
    {
        if (commands.Count == 0) throw new ArgumentException("Пакет фигур пуст.", nameof(commands));
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(Path.GetFullPath(sourcePath), destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");
        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".lumapdf-batch-{Guid.NewGuid():N}.tmp");
        var created = false;
        try
        {
            int firstIndex, expectedPages;
            using (var input = snapshot.OpenRead())
            using (var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify))
            {
                firstIndex = ApplyBatch(document, oneBasedPage, commands, CancellationToken.None);
                expectedPages = document.Pages.Count;
                using var file = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                created = true;
                using var output = new BoundedWriteStream(file, PdfBatchSnapshot.MaxBytes);
                document.Save(output, false);
            }
            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (check.Pages.Count != expectedPages) throw new InvalidDataException("Проверка пакета фигур не пройдена.");
                var annotations = check.Pages[oneBasedPage - 1].Annotations;
                var shapes = commands.OfType<ShapeCommand>().ToArray();
                if (annotations.Count != firstIndex + shapes.Length) throw new InvalidDataException("Проверка пакета фигур не пройдена.");
                for (var i = 0; i < shapes.Length; i++)
                    if (annotations[firstIndex + i].Elements.GetName("/Subtype") != (shapes[i].Kind == ShapeKind.Ellipse ? "/Circle" : "/Square"))
                        throw new InvalidDataException("Проверка пакета фигур не пройдена.");
            }
            File.Move(temporaryPath, destination, overwrite: false);
            created = false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(temporaryPath); }
                catch (Exception ex) { throw new IOException($"Не удалось удалить временный файл пакета: {temporaryPath}", ex); }
            }
        }
    }

    internal static int ApplyBatch(PdfDocument document, int oneBasedPage, IReadOnlyList<BatchCommand> commands, CancellationToken cancellationToken)
    {
        PdfInputPolicy.ValidatePageCount(document.Pages.Count);
        if (oneBasedPage < 1 || oneBasedPage > document.Pages.Count) throw new ArgumentOutOfRangeException(nameof(oneBasedPage));
        var page = document.Pages[oneBasedPage - 1];
        var firstIndex = page.Annotations.Count;
        foreach (var command in commands)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (command)
            {
                case ShapeCommand shape: AddShapeAnnotation(document, page, shape); break;
                case TextCommand text: AddBatchText(page, text); break;
                default: throw new ArgumentException("Неизвестная команда пакета.", nameof(commands));
            }
        }
        return firstIndex;
    }

    private static void AddBatchText(PdfPage page, TextCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Text) || command.Text.Length > 200 || command.Text.Any(char.IsControl))
            throw new ArgumentException("Введите одну строку текста длиной до 200 символов.");
        if (!double.IsFinite(command.FontSize) || command.FontSize is < MinTextFontSize or > MaxTextFontSize)
            throw new ArgumentOutOfRangeException(nameof(command.FontSize));
        if (!double.IsFinite(command.X) || command.X is < 0 or > 1 || !double.IsFinite(command.Y) || command.Y is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(command.X));
        var brush = command.Color switch
        {
            PdfTextColor.Black => XBrushes.Black, PdfTextColor.Red => XBrushes.Red,
            PdfTextColor.Blue => XBrushes.Blue, PdfTextColor.Green => XBrushes.Green,
            _ => throw new ArgumentOutOfRangeException(nameof(command.Color))
        };
        var media = page.MediaBox;
        var crop = page.EffectiveCropBoxReadOnly;
        if (page.Rotate % 360 != 0 || media.X1 != 0 || media.Y1 != 0 ||
            crop.X1 != media.X1 || crop.Y1 != media.Y1 || crop.X2 != media.X2 || crop.Y2 != media.Y2 || ReadUserUnit(page) is not (null or 1))
            throw new InvalidOperationException("Текст поддерживается только на неповёрнутых и необрезанных страницах с обычным масштабом.");
        using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var font = TextFont.Create(command.FontSize);
        var size = graphics.MeasureString(command.Text, font);
        var width = page.Width.Point; var height = page.Height.Point;
        var x = command.X * width; var y = command.Y * height;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 ||
            !double.IsFinite(size.Width) || !double.IsFinite(size.Height) || size.Width <= 0 || size.Height <= 0 ||
            size.Width + 1 > width - x || size.Height + 1 > height - y)
            throw new InvalidOperationException("Текст не помещается в выбранном месте страницы.");
        graphics.DrawString(command.Text, font, brush, new XRect(x, y, size.Width + 1, size.Height + 1), XStringFormats.TopLeft);
    }

    private static void AddShapeAnnotation(PdfDocument document, PdfPage page, ShapeCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.IsDefined(command.Kind)) throw new ArgumentOutOfRangeException(nameof(command.Kind));
        if (!double.IsFinite(command.Width) || command.Width is < 10 or > 500) throw new ArgumentOutOfRangeException(nameof(command.Width));
        if (!double.IsFinite(command.Height) || command.Height is < 10 or > 500) throw new ArgumentOutOfRangeException(nameof(command.Height));
        if (!double.IsFinite(command.X) || command.X is < 0 or > 1 || !double.IsFinite(command.Y) || command.Y is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(command.X));
        var color = command.Color switch
        {
            PdfTextColor.Black => XColors.Black, PdfTextColor.Red => XColors.Red,
            PdfTextColor.Blue => XColors.Blue, PdfTextColor.Green => XColors.Green,
            _ => throw new ArgumentOutOfRangeException(nameof(command.Color))
        };
        var media = page.MediaBox;
        var crop = page.EffectiveCropBoxReadOnly;
        if (page.Rotate % 360 != 0 || media.X1 != 0 || media.Y1 != 0 ||
            crop.X1 != media.X1 || crop.Y1 != media.Y1 || crop.X2 != media.X2 || crop.Y2 != media.Y2 || ReadUserUnit(page) is not (null or 1))
            throw new InvalidOperationException("Фигуры поддерживаются только на неповёрнутых и необрезанных страницах с обычным масштабом.");
        var width = page.Width.Point;
        var height = page.Height.Point;
        var left = command.X * width;
        var top = command.Y * height;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0 || left + command.Width > width || top + command.Height > height)
            throw new InvalidOperationException("Фигура не помещается в выбранном месте.");
        var annotation = new RectangleAnnotation(document)
        {
            Rectangle = new PdfRectangle(new XRect(left, height - top - command.Height, command.Width, command.Height)),
            Color = color, Flags = PdfAnnotationFlags.Print
        };
        annotation.Elements.SetName("/Subtype", command.Kind == ShapeKind.Ellipse ? "/Circle" : "/Square");
        page.Annotations.Add(annotation);
    }

    private static void AddShapeCopy(string sourcePath, int oneBasedPage, double normalizedX, double normalizedY, string destinationPath, bool ellipse, double rectangleWidth, double rectangleHeight, PdfTextColor color)
    {
        var shape = ellipse ? "Эллипс" : "Прямоугольник";
        var subtype = ellipse ? "/Circle" : "/Square";
        if (!double.IsFinite(rectangleWidth) || rectangleWidth is < 10 or > 500)
            throw new ArgumentOutOfRangeException(nameof(rectangleWidth));
        if (!double.IsFinite(rectangleHeight) || rectangleHeight is < 10 or > 500)
            throw new ArgumentOutOfRangeException(nameof(rectangleHeight));
        var shapeColor = color switch
        {
            PdfTextColor.Black => XColors.Black,
            PdfTextColor.Red => XColors.Red,
            PdfTextColor.Blue => XColors.Blue,
            PdfTextColor.Green => XColors.Green,
            _ => throw new ArgumentOutOfRangeException(nameof(color))
        };
        if (!double.IsFinite(normalizedX) || normalizedX is < 0 or > 1 || !double.IsFinite(normalizedY) || normalizedY is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(normalizedX));
        var source = PdfInputPolicy.ValidateFile(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        var destination = Path.GetFullPath(destinationPath);
        if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Сохранение поверх исходного файла запрещено.");
        var directory = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("Некорректный путь сохранения.");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        try
        {
            int index;
            using (var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify))
            {
                PdfInputPolicy.ValidatePageCount(document.Pages.Count);
                if (oneBasedPage < 1 || oneBasedPage > document.Pages.Count)
                    throw new ArgumentOutOfRangeException(nameof(oneBasedPage));
                var page = document.Pages[oneBasedPage - 1];
                var media = page.MediaBox;
                var crop = page.EffectiveCropBoxReadOnly;
                if (page.Rotate % 360 != 0 || media.X1 != 0 || media.Y1 != 0 ||
                    crop.X1 != media.X1 || crop.Y1 != media.Y1 || crop.X2 != media.X2 || crop.Y2 != media.Y2 ||
                    ReadUserUnit(page) is not (null or 1))
                    throw new InvalidOperationException($"{shape} поддерживается только на неповёрнутых и необрезанных страницах с обычным масштабом.");
                var width = page.Width.Point;
                var height = page.Height.Point;
                var left = normalizedX * width;
                var top = normalizedY * height;
                if (!double.IsFinite(width) || !double.IsFinite(height) || left + rectangleWidth > width || top + rectangleHeight > height)
                    throw new InvalidOperationException($"{shape} не помещается в выбранном месте.");
                var annotation = new RectangleAnnotation(document)
                {
                    Rectangle = new PdfRectangle(new XRect(left, height - top - rectangleHeight, rectangleWidth, rectangleHeight)),
                    Color = shapeColor,
                    Flags = PdfAnnotationFlags.Print
                };
                annotation.Elements.SetName("/Subtype", subtype);
                index = page.Annotations.Count;
                page.Annotations.Add(annotation);
                document.Save(temporaryPath);
            }
            using (var check = PdfReader.Open(temporaryPath, PdfDocumentOpenMode.Import))
            {
                if (oneBasedPage > check.Pages.Count || check.Pages[oneBasedPage - 1].Annotations.Count <= index ||
                    check.Pages[oneBasedPage - 1].Annotations[index].Elements.GetName("/Subtype") != subtype)
                    throw new InvalidDataException("Проверка сохранённой аннотации не пройдена.");
            }
            File.Move(temporaryPath, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private sealed class RectangleAnnotation(PdfDocument document) : PdfAnnotation(document);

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

            File.Move(temporaryPath, destination, overwrite: false);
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

            File.Move(temporaryPath, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
