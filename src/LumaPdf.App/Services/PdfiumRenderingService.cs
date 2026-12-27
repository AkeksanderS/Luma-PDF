using System.IO;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using PDFtoImage;
using LumaPdf.Models;

namespace LumaPdf.Services;

public sealed class PdfiumRenderingService : IPdfRenderingService
{
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,SheetMetrics> Sheets = new();
    private readonly PdfRenderQueue _renderQueue = PdfRenderQueue.Shared;

    public async Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken)
    {
        var validatedPath = PdfInputPolicy.ValidateFile(filePath);

        var count = await _renderQueue.EnqueueAsync(PdfRenderPriority.CurrentPage, token => Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(validatedPath);
            return Conversion.GetPageCount(stream);
        }, token), cancellationToken);

        PdfInputPolicy.ValidatePageCount(count);

        return new PdfDocumentInfo(validatedPath, count);
    }

    public Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken) =>
        RenderMeasuredAsync(document,zeroBasedPage,zoom,cancellationToken,null);

    public async Task<BitmapSource> RenderMeasuredAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken, IProgress<int>? height)
    {
        var dpi = Math.Clamp((int)Math.Round(110 * zoom), 28, 420);
        return await RenderAsync(document, zeroBasedPage, new RenderOptions(Dpi: dpi, WithAnnotations: true), $"{zoom:P0} zoom", PdfRenderPriority.CurrentPage, cancellationToken,height);
    }

    public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken) =>
        RenderAsync(document, zeroBasedPage, new RenderOptions(Dpi: 72, Width: 140, Height: 180, WithAspectRatio: true, WithAnnotations: true), "thumbnail", PdfRenderPriority.Thumbnail, cancellationToken);

    private Task<BitmapSource> RenderAsync(PdfDocumentInfo document, int zeroBasedPage, RenderOptions options, string renderKind, PdfRenderPriority priority, CancellationToken cancellationToken,IProgress<int>? height=null) =>
        _renderQueue.EnqueueAsync(priority, token => RenderCoreAsync(document, zeroBasedPage, options, renderKind, token,height), cancellationToken);

    private static async Task<BitmapSource> RenderCoreAsync(PdfDocumentInfo document, int zeroBasedPage, RenderOptions options, string renderKind, CancellationToken cancellationToken,IProgress<int>? height)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            return await Task.Run(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var validatedPath = PdfInputPolicy.ValidateFile(document.FilePath);
                using var pdfStream = File.OpenRead(validatedPath);
                SheetMetrics? sheet=null;
                if (options.Width is null || options.Height is null)
                {
                    var size = Conversion.GetPageSize(pdfStream, zeroBasedPage, leaveOpen: true);
                    sheet=new(size.Width,size.Height);
                    var target = RenderBudget.Measure(size.Width, size.Height, options.Dpi);
                    height?.Report(target.Height);
                    options = options with { Width = target.Width, Height = target.Height, WithAspectRatio = false };
                    pdfStream.Position = 0;
                    cancellationToken.ThrowIfCancellationRequested();
                }
                using var imageStream = new MemoryStream();
                Conversion.SavePng(imageStream, pdfStream, zeroBasedPage, password: null, options: options);
                cancellationToken.ThrowIfCancellationRequested();

                imageStream.Position = 0;
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = imageStream;
                bitmap.EndInit();
                bitmap.Freeze();
                if(sheet!=null)Sheets.Add(bitmap,sheet);
                if (!Views.MainWindow.DarkPaper) return (BitmapSource)bitmap;
                var source=new FormatConvertedBitmap(bitmap,System.Windows.Media.PixelFormats.Bgra32,null,0);
                int stride=source.PixelWidth*4;
                var data=new byte[checked(stride*source.PixelHeight)];
                source.CopyPixels(data,stride,0);
                for(int i=0;i<data.Length;i+=4)
                {
                    if((i&65535)==0)cancellationToken.ThrowIfCancellationRequested();
                    int b=data[i],g=data[i+1],r=data[i+2];
                    if(Math.Max(b,Math.Max(g,r))-Math.Min(b,Math.Min(g,r))>24)continue;
                    int shade=229-(r+g+b)*69/255;
                    data[i]=(byte)(shade+7);data[i+1]=(byte)(shade+2);data[i+2]=(byte)shade;
                }
                var night=BitmapSource.Create(source.PixelWidth,source.PixelHeight,source.DpiX,source.DpiY,source.Format,null,data,stride);
                night.Freeze();if(sheet!=null)Sheets.Add(night,sheet);return night;
            }, cancellationToken);
        }
        finally
        {
            System.Diagnostics.Trace.TraceInformation("PDFium rendered page {0} ({1}) in {2:F0} ms", zeroBasedPage + 1, renderKind, timer.Elapsed.TotalMilliseconds);
        }
    }
}
