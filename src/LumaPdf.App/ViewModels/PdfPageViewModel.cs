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
    private double? _renderedZoom;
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
    [ObservableProperty] private double reservedHeight=680;
    public bool IsLoaded => PageImage is not null && _renderedZoom is not null;
    public bool HasLoadedText => _hasLoadedText;

    [ObservableProperty] private BitmapSource? pageImage;
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private string statusText = string.Empty;

    public Task EnsureLoadedAsync(double zoom)
    {
        if (_disposed)
            return Task.CompletedTask;

        if (IsLoaded && Math.Abs(_renderedZoom!.Value - zoom) < 0.001)
            return Task.CompletedTask;

        if (_loadTask is { IsCompleted: false } && Math.Abs(_loadingZoom - zoom) < 0.001)
            return _loadTask;

        _loadCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _loadCancellation = cancellation;
        _loadingZoom = zoom;
        _loadTask = LoadAsync(zoom, cancellation);
        return _loadTask;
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

    public void Invalidate()
    {
        _loadCancellation?.Cancel();
        _loadCancellation = null;
        _loadTask = null;
        _renderedZoom = null;
        PageImage = null;
        IsBusy = false;
    }

    private async Task LoadAsync(double zoom, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        IsBusy = true;
        StatusText = "Загрузка страницы…";
        var renderTimer = Stopwatch.StartNew();

        try
        {
            var progress=new Progress<int>(height=>
            {
                if(!token.IsCancellationRequested && ReferenceEquals(_loadCancellation,cancellation)) ReservedHeight=height;
            });
            var rendered = _pdfService is PdfiumRenderingService pdf
                ? await pdf.RenderMeasuredAsync(_document,PageNumber-1,zoom,token,progress)
                : await _pdfService.RenderPageAsync(_document,PageNumber-1,zoom,token);
            token.ThrowIfCancellationRequested();
            if (_disposed || !ReferenceEquals(_loadCancellation, cancellation))
                return;

            ReservedHeight=rendered.Height;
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
