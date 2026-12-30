using System.IO;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using LumaPdf.Models;
using LumaPdf.Services;

namespace LumaPdf.ViewModels;

public partial class PdfPageViewModel : ObservableObject, IDisposable
{
    private readonly PdfDocumentInfo _document;
    private readonly IPdfRenderingService _pdfService;
    private readonly IPdfTextLayerService _textLayerService;
    private CancellationTokenSource? _loadCancellation;
    private Task? _loadTask;
    private CancellationTokenSource? _textLoadCancellation;
    private Task? _textLoadTask;
    private double _loadingZoom;
    private PdfRenderPriority _loadingPriority;
    private double? _renderedZoom;
    private PdfiumRenderingService.PageGeometry? _geometry;
    private bool _hasLoadedText;
    private bool _disposed;

    public PdfPageViewModel(
        int pageNumber,
        PdfDocumentInfo document,
        IPdfRenderingService pdfService,
        IPdfTextLayerService textLayerService)
    {
        PageNumber = pageNumber;
        _document = document;
        _pdfService = pdfService;
        _textLayerService = textLayerService;
    }

    public int PageNumber { get; }
    public ObservableCollection<PdfTextLine> TextLines { get; } = [];
    [ObservableProperty] private double reservedWidth=525;
    [ObservableProperty] private double reservedHeight=680;
    public bool IsLoaded => PageImage is not null && _renderedZoom is not null;
    public bool HasLoadedText => _hasLoadedText;

    [ObservableProperty] private BitmapSource? pageImage;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusText = string.Empty;

    public Task EnsureLoadedAsync(double zoom, PdfRenderPriority priority = PdfRenderPriority.CurrentPage, CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return Task.CompletedTask;

        if (IsLoaded && Math.Abs(_renderedZoom!.Value - zoom) < 0.001)
            return Task.CompletedTask;

        if (_loadTask is { IsCompleted: false } && Math.Abs(_loadingZoom - zoom) < 0.001)
        {
            if (priority >= _loadingPriority)
                return _loadTask;
            _loadCancellation?.Cancel();
        }

        _loadCancellation?.Cancel();
        var cancellation = cancellationToken.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : new CancellationTokenSource();
        _loadCancellation = cancellation;
        _loadingZoom = zoom;
        _loadingPriority = priority;
        _loadTask = LoadAsync(zoom, priority, cancellation);
        return _loadTask;
    }

    internal void SetGeometry(PdfiumRenderingService.PageGeometry geometry, double zoom)
    {
        _geometry = geometry;
        try
        {
            var size = PdfiumRenderingService.MeasureSize(geometry, zoom);
            ReservedWidth = size.Width;
            ReservedHeight = size.Height;
        }
        catch (InvalidDataException)
        {
            // Keep the placeholder when the page exceeds the render budget.
        }
    }

    internal void UpdateReservedHeight(double zoom)
    {
        if (_geometry is null)
            return;
        try
        {
            var size = PdfiumRenderingService.MeasureSize(_geometry, zoom);
            ReservedWidth = size.Width;
            ReservedHeight = size.Height;
        }
        catch (InvalidDataException)
        {
            // The renderer will report the user-visible error; do not collapse the item.
        }
    }

    public Task EnsureTextLoadedAsync()
    {
        if (_disposed || _hasLoadedText)
            return Task.CompletedTask;

        if (_textLoadTask is { IsCompleted: false })
            return _textLoadTask;

        var cancellation = new CancellationTokenSource();
        _textLoadCancellation = cancellation;
        _textLoadTask = LoadTextAsync(cancellation);
        return _textLoadTask;
    }

    public void Invalidate(bool preserveImage = false)
    {
        _loadCancellation?.Cancel();
        _loadCancellation = null;
        _loadTask = null;
        _renderedZoom = null;
        if (!preserveImage)
            PageImage = null;
        IsBusy = false;
    }

    private async Task LoadAsync(double zoom, PdfRenderPriority priority, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        IsBusy = true;
        StatusText = "Загрузка страницы…";
        var renderTimer = Stopwatch.StartNew();

        try
        {
            var rendered = _pdfService is PdfiumRenderingService pdf
                ? await pdf.RenderMeasuredAsync(_document,PageNumber-1,zoom,token,null,priority)
                : await _pdfService.RenderPageAsync(_document,PageNumber-1,zoom,token);
            token.ThrowIfCancellationRequested();
            if (_disposed || !ReferenceEquals(_loadCancellation, cancellation))
                return;

            // When page geometry is known, its precomputed dimensions are the stable
            // layout contract. Publishing a bitmap must not resize the item and move
            // the scroll viewport, especially in mixed portrait/landscape documents.
            if (_geometry is null)
            {
                ReservedWidth = rendered.Width;
                ReservedHeight = rendered.Height;
            }
            PageImage = rendered;
            _renderedZoom = zoom;
            System.Diagnostics.Trace.TraceInformation(
                "Document page {0} rendered in {1:F0} ms",
                PageNumber,
                renderTimer.Elapsed.TotalMilliseconds);

            await EnsureTextLoadedAsync();
            token.ThrowIfCancellationRequested();
            if (_disposed || !ReferenceEquals(_loadCancellation, cancellation))
                return;

            StatusText = _document.FileName;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            StatusText = "Ошибка загрузки страницы";
            System.Diagnostics.Trace.TraceError(
                "PDF page {0} load failed ({1})",
                PageNumber,
                ex.GetType().Name);
        }
        finally
        {
            if (ReferenceEquals(_loadCancellation, cancellation))
            {
                IsBusy = false;
                _loadCancellation = null;
                _loadTask = null;
            }

            cancellation.Dispose();
        }
    }

    private async Task LoadTextAsync(CancellationTokenSource cancellation)
    {
        try
        {
            var textLines = await _textLayerService.GetPageLinesAsync(_document.FilePath, PageNumber, cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            if (_disposed || !ReferenceEquals(_textLoadCancellation, cancellation))
                return;

            TextLines.Clear();
            foreach (var line in textLines)
                TextLines.Add(line);
            _hasLoadedText = true;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError(
                "PDF text layer for page {0} failed ({1})",
                PageNumber,
                ex.GetType().Name);
            _hasLoadedText = true;
        }
        finally
        {
            if (ReferenceEquals(_textLoadCancellation, cancellation))
            {
                _textLoadCancellation = null;
                _textLoadTask = null;
            }

            cancellation.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _loadCancellation?.Cancel();
        _loadCancellation = null;
        _textLoadCancellation?.Cancel();
        _textLoadCancellation = null;
    }
}
