using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using LumaPdf.Models;
using PDFtoImage;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace LumaPdf.Services;

internal sealed class PageOcrService
{
    internal const long MaxPixels = 25_000_000;
    private static readonly SemaphoreSlim OcrGate = new(1, 1);
    internal static (int Width, int Height) Measure(double widthPoints, double heightPoints, uint engineLimit)
    {
        var limit = Math.Min(10_000d, engineLimit);
        double w = Math.Ceiling(widthPoints * 200 / 72), h = Math.Ceiling(heightPoints * 200 / 72);
        if (!double.IsFinite(w) || !double.IsFinite(h) || w < 1 || h < 1 || w > limit || h > limit || w * h > MaxPixels)
            throw new InvalidDataException("Страница слишком велика для OCR при 200 dpi (максимум 10 000 пикселей по стороне и 25 Мп).");
        return ((int)w, (int)h);
    }

    internal static IReadOnlyList<Language> Languages() => OcrEngine.AvailableRecognizerLanguages.ToArray();

    internal async Task<string> RecognizeAsync(PdfDocumentInfo document, int page, string languageTag, CancellationToken token)
    {
        if (page < 1 || page > document.PageCount) throw new ArgumentOutOfRangeException(nameof(page));
        await OcrGate.WaitAsync(token);
        try { return await RecognizeCoreAsync(document, page, languageTag, token); }
        finally { OcrGate.Release(); }
    }

    private static async Task<string> RecognizeCoreAsync(PdfDocumentInfo document, int page, string languageTag, CancellationToken token)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new Language(languageTag))
            ?? throw new InvalidOperationException("Выбранный язык OCR недоступен в Windows.");
        var png = await PdfRenderQueue.Shared.EnqueueAsync(PdfRenderPriority.CurrentPage, ct => Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var input = File.OpenRead(PdfInputPolicy.ValidateFile(document.FilePath));
            var size = Conversion.GetPageSize(input, page - 1, leaveOpen: true);
            var (width, height) = Measure(size.Width, size.Height, OcrEngine.MaxImageDimension);
            input.Position = 0;
            ct.ThrowIfCancellationRequested();
            using var output = new MemoryStream();
            Conversion.SavePng(output, input, page - 1, options: new RenderOptions(Dpi: 200, Width: width, Height: height, WithAspectRatio: false, WithAnnotations: true));
            ct.ThrowIfCancellationRequested();
            return output.ToArray();
        }, ct), token);
        token.ThrowIfCancellationRequested();
        using var stream = new InMemoryRandomAccessStream();
        using (var output = stream.GetOutputStreamAt(0))
        {
            await output.WriteAsync(png.AsBuffer());
            await output.FlushAsync();
        }
        token.ThrowIfCancellationRequested();
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        token.ThrowIfCancellationRequested();
        var result = await engine.RecognizeAsync(bitmap);
        token.ThrowIfCancellationRequested();
        return result.Text;
    }
}
