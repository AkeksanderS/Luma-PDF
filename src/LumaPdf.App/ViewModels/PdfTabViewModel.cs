using System.Windows.Media.Imaging;
using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using LumaPdf.Models;
using LumaPdf.Services;

namespace LumaPdf.ViewModels;

public partial class PdfTabViewModel : ObservableObject, IDisposable
{
    private readonly IPdfRenderingService _pdfService;
    private readonly IPdfTextLayerService _textLayerService;
    private CancellationTokenSource? _renderCancellation;
    private bool _disposed;

    public PdfTabViewModel(PdfDocumentInfo document, IPdfRenderingService pdfService, IPdfTextLayerService textLayerService)
    {
        Document = document;
        _pdfService = pdfService;
        _textLayerService = textLayerService;
        Thumbnails = new ObservableCollection<PageThumbnailViewModel>(
            Enumerable.Range(1, document.PageCount)
                .Select(page => new PageThumbnailViewModel(page, document, pdfService)));
    }

    public PdfDocumentInfo Document { get; }
    public ObservableCollection<PageThumbnailViewModel> Thumbnails { get; }
    public ObservableCollection<PdfTextLine> TextLines { get; } = [];
    public string Title => Document.FileName;
    public string ToolTip => Document.FilePath;
    public string PageCounter => $"{CurrentPage} / {Document.PageCount}";
    public string ZoomLabel => $"{Zoom:P0}";

    [ObservableProperty] private BitmapSource? pageImage;
    [ObservableProperty] private int currentPage = 1;
    [ObservableProperty] private string pageInput = "1";
    [ObservableProperty] private double zoom = 1.0;
    [ObservableProperty] private string statusText = string.Empty;
    [ObservableProperty] private bool isBusy;

    partial void OnCurrentPageChanged(int value) => OnPropertyChanged(nameof(PageCounter));
    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomLabel));

    public async Task InitializeAsync() => await LoadPageAsync(CancellationToken.None);

    public async Task GoToPageAsync()
    {
        if (int.TryParse(PageInput, out var page))
            await NavigateAsync(page);
        else
            PageInput = CurrentPage.ToString();
    }

    public async Task NavigateAsync(int page)
    {
        if (page < 1 || page > Document.PageCount || page == CurrentPage) return;
        CurrentPage = page;
        PageInput = page.ToString();
        TextLines.Clear();
        await RefreshPageAsync();
    }

    public async Task ChangeZoomAsync(double newZoom)
    {
        if (Math.Abs(Zoom - newZoom) < 0.001) return;
        Zoom = newZoom;
        await RefreshPageAsync();
    }

    public async Task FitToWidthAsync(double availableWidth)
    {
        if (PageImage is null || availableWidth <= 0) return;
        await ChangeZoomAsync(Math.Clamp(Zoom * (availableWidth / PageImage.Width), 0.25, 3.0));
    }

    public async Task FitPageAsync(double availableWidth, double availableHeight)
    {
        if (PageImage is null || availableWidth <= 0 || availableHeight <= 0) return;
        var scale = Math.Min(availableWidth / PageImage.Width, availableHeight / PageImage.Height);
        await ChangeZoomAsync(Math.Clamp(Zoom * scale, 0.25, 3.0));
    }

    private async Task RefreshPageAsync()
    {
        _renderCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _renderCancellation = cancellation;
        try
        {
            await LoadPageAsync(cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            StatusText = "Ошибка отрисовки страницы";
            System.Diagnostics.Trace.TraceError("PDF render failed ({0}): {1}", ex.GetType().Name, ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_renderCancellation, cancellation))
            {
                IsBusy = false;
                _renderCancellation = null;
            }
            cancellation.Dispose();
        }
    }

    private async Task LoadPageAsync(CancellationToken cancellationToken)
    {
        if (_disposed) return;
        IsBusy = true;
        StatusText = "Загрузка страницы…";
        var page = CurrentPage;
        var zoomAtStart = Zoom;
        var renderTimer = Stopwatch.StartNew();
        var rendered = await _pdfService.RenderPageAsync(Document, page - 1, zoomAtStart, cancellationToken);
        System.Diagnostics.Trace.TraceInformation("Main page {0} rendered in {1:F0} ms ({2})", page, renderTimer.Elapsed.TotalMilliseconds, Document.FilePath);
        cancellationToken.ThrowIfCancellationRequested();
        if (_disposed || page != CurrentPage || Math.Abs(zoomAtStart - Zoom) > 0.001) return;
        PageImage = rendered;
        StatusText = Document.FileName;
        IsBusy = false;

        try
        {
            var textTimer = Stopwatch.StartNew();
            var textLines = await _textLayerService.GetPageLinesAsync(Document.FilePath, page, cancellationToken);
            System.Diagnostics.Trace.TraceInformation("Text layer for page {0} extracted in {1:F0} ms ({2} lines, {3})", page, textTimer.Elapsed.TotalMilliseconds, textLines.Count, Document.FilePath);
            cancellationToken.ThrowIfCancellationRequested();
            if (_disposed || page != CurrentPage || Math.Abs(zoomAtStart - Zoom) > 0.001)
                return;

            TextLines.Clear();
            foreach (var line in textLines)
                TextLines.Add(line);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            TextLines.Clear();
            System.Diagnostics.Trace.TraceError("PDF text layer extraction failed ({0}): {1}", ex.GetType().Name, ex.Message);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _renderCancellation?.Cancel();
        _renderCancellation = null;
        foreach (var thumbnail in Thumbnails)
            thumbnail.Dispose();
    }
}
