using System.IO;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf.IO;
using PDFtoImage;

namespace LumaPdf.Services;

// The PDF and encoded image are each capped independently; PDFsharp and PDFium
// also allocate working memory, so these limits are not a process-wide memory cap.
internal sealed class PdfBatchPreviewService
{
    internal const int MaxEncodedBytes = 128 * 1024 * 1024;
    internal const long MaxPreviewPixels = 4_000_000;
    private static readonly SemaphoreSlim PreparationSlots = new(1, 1);
    private readonly Func<Stream, BitmapSource> _decode;

    internal PdfBatchPreviewService() : this(Decode) { }
    internal PdfBatchPreviewService(Func<Stream, BitmapSource> decode) => _decode = decode;

    internal Task<BitmapSource> RenderAsync(PdfBatchSnapshot snapshot, int oneBasedPage,
        IEnumerable<BatchCommand> commands, int dpi, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(commands);
        cancellationToken.ThrowIfCancellationRequested();
        if (dpi is < 1 or > 420) throw new ArgumentOutOfRangeException(nameof(dpi));
        var items = commands.Take(ShapeBatch.MaxCommands + 1).ToArray();
        if (items.Length > ShapeBatch.MaxCommands)
            throw new InvalidOperationException($"В пакете допускается не более {ShapeBatch.MaxCommands} команд.");

        return RenderCoreAsync(snapshot, oneBasedPage, items, dpi, cancellationToken);
    }

    private async Task<BitmapSource> RenderCoreAsync(PdfBatchSnapshot snapshot, int oneBasedPage,
        BatchCommand[] items, int dpi, CancellationToken cancellationToken)
    {
        await PreparationSlots.WaitAsync(cancellationToken);
        try
        {
            using var pdf = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                using var input = snapshot.OpenRead();
                var prepared = new MemoryStream();
                try
                {
                    using var document = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
                    PdfDocumentEditingService.ApplyBatch(document, oneBasedPage, items, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    using var boundedPdf = new BoundedWriteStream(prepared, PdfBatchSnapshot.MaxBytes);
                    document.Save(boundedPdf, false);
                    cancellationToken.ThrowIfCancellationRequested();
                    return prepared;
                }
                catch { prepared.Dispose(); throw; }
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            using var image = await PdfRenderQueue.Shared.EnqueueOwnedAsync(PdfRenderPriority.CurrentPage, token => Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                pdf.Position = 0;
                var size = Conversion.GetPageSize(pdf, oneBasedPage - 1, leaveOpen: true);
                var target = MeasurePreview(size.Width, size.Height, dpi);
                token.ThrowIfCancellationRequested();
                pdf.Position = 0;
                var encoded = new MemoryStream();
                try
                {
                    using (var boundedImage = new BoundedWriteStream(encoded, MaxEncodedBytes))
                        Conversion.SavePng(boundedImage, pdf, oneBasedPage - 1, password: null,
                            options: new RenderOptions(Dpi: dpi, Width: target.Width, Height: target.Height, WithAspectRatio: false, WithAnnotations: true));
                    token.ThrowIfCancellationRequested();
                    return encoded;
                }
                catch { encoded.Dispose(); throw; }
            }, token), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var bitmap = await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                image.Position = 0;
                return _decode(image);
            }, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return bitmap;
        }
        finally { PreparationSlots.Release(); }
    }

    internal static (int Width, int Height) MeasurePreview(double widthPoints, double heightPoints, int dpi)
    {
        var size = RenderBudget.Measure(widthPoints, heightPoints, dpi);
        if ((long)size.Width * size.Height > MaxPreviewPixels)
            throw new InvalidDataException("Предпросмотр превышает 4 Мп; сохранение пакета по-прежнему доступно.");
        return size;
    }

    private static BitmapSource Decode(Stream image)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = image;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
