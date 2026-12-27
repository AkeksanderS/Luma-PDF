using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LumaPdf.Models;
using LumaPdf.Services;

namespace LumaPdf.ViewModels;

public partial class PdfTabViewModel : ObservableObject, IDisposable
{
    private readonly IPdfRenderingService _pdfService;
    private readonly IPdfTextLayerService _textLayerService;
    private bool _disposed;
    private CancellationTokenSource? _prefetchCancellation;
    private readonly CancellationTokenSource _formCancellation = new();
    internal Func<string, CancellationToken, Task<PdfFormResult>> InspectFormAsync { get; set; } = PdfFormInspector.InspectAsync;
    public ObservableCollection<PdfFormField> FormFields { get; } = [];
    [ObservableProperty] private string formStatus = "Нажмите «Загрузить поля». Только локальный просмотр, без изменения PDF.";
    [ObservableProperty] private bool isFormLoading;

    [RelayCommand]
    private async Task LoadFormAsync()
    {
        if (_disposed || IsFormLoading) return;
        IsFormLoading = true;
        FormFields.Clear();
        FormStatus = "Чтение полей…";
        var token = _formCancellation.Token;
        try
        {
            var result = await InspectFormAsync(Document.FilePath, token);
            if (_disposed || token.IsCancellationRequested) return;
            foreach (var field in result.Fields) FormFields.Add(field);
            FormStatus = result.Status;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!_disposed) FormStatus = "Не удалось прочитать форму: PDF повреждён, зашифрован, не поддерживается, содержит некорректный /Fields или безымянный виджет с /V либо превышает ограничения (32 МБ, 2000 узлов).";
        }
        finally { if (!_disposed) IsFormLoading = false; }
    }

    public PdfTabViewModel(PdfDocumentInfo document, IPdfRenderingService pdfService, IPdfTextLayerService textLayerService)
    {
        Document = document;
        _pdfService = pdfService;
        _textLayerService = textLayerService;
        Thumbnails = new ObservableCollection<PageThumbnailViewModel>(
            Enumerable.Range(1, document.PageCount)
                .Select(page => new PageThumbnailViewModel(page, document, pdfService)));
        Pages = new ObservableCollection<PdfPageViewModel>(
            Enumerable.Range(1, document.PageCount)
                .Select(page => new PdfPageViewModel(page, document, pdfService, textLayerService)));

        foreach (var page in Pages)
            page.PropertyChanged += Page_PropertyChanged;
    }

    public PdfDocumentInfo Document { get; }
    public ObservableCollection<PageThumbnailViewModel> Thumbnails { get; }
    public ObservableCollection<PdfPageViewModel> Pages { get; }
    public string Title => Document.FileName;
    public string ToolTip => Document.FilePath;
    [ObservableProperty] private string? previousCopySourcePath;
    public bool HasPreviousCopySource => PreviousCopySourcePath is not null;
    partial void OnPreviousCopySourcePathChanged(string? value) => OnPropertyChanged(nameof(HasPreviousCopySource));
    public string PageCounter => $"{CurrentPage} / {Document.PageCount}";
    public string ZoomLabel => $"{Zoom:P0}";
    public PdfPageViewModel? CurrentPageView =>
        CurrentPage >= 1 && CurrentPage <= Pages.Count ? Pages[CurrentPage - 1] : null;
    public BitmapSource? PageImage => CurrentPageView?.PageImage;
    public IReadOnlyList<PdfTextLine> TextLines => CurrentPageView?.TextLines ?? [];
    public bool IsBusy => CurrentPageView?.IsBusy ?? false;
    public string StatusText => CurrentPageView?.StatusText ?? string.Empty;

    [ObservableProperty] private int currentPage = 1;
    [ObservableProperty] private string pageInput = "1";
    [ObservableProperty] private double zoom = 1.0;

    partial void OnCurrentPageChanged(int value)
    {
        PageInput = value.ToString();
        OnPropertyChanged(nameof(PageCounter));
        OnPropertyChanged(nameof(CurrentPageView));
        OnPropertyChanged(nameof(PageImage));
        OnPropertyChanged(nameof(TextLines));
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(StatusText));
        SchedulePrefetch(value);
    }

    partial void OnZoomChanged(double value) => OnPropertyChanged(nameof(ZoomLabel));

    public async Task InitializeAsync()
    {
        await EnsurePageLoadedAsync(CurrentPage);
        SchedulePrefetch(CurrentPage);
    }

    internal void SetPageGeometries(IReadOnlyList<PdfiumRenderingService.PageGeometry?> geometries, double zoom)
    {
        for (var index = 0; index < Pages.Count && index < geometries.Count; index++)
            if (geometries[index] is { } geometry)
                Pages[index].SetGeometry(geometry, zoom);
    }

    public async Task GoToPageAsync()
    {
        if (int.TryParse(PageInput, out var page))
            await NavigateAsync(page);
        else
            PageInput = CurrentPage.ToString();
    }

    public async Task NavigateAsync(int page)
    {
        if (page < 1 || page > Document.PageCount)
            return;

        CurrentPage = page;
        await EnsurePageLoadedAsync(page);
    }

    public enum ScaleMode { Manual, Width, Page }
    public ScaleMode Scaling {get;set;}=ScaleMode.Width;
    public async Task ChangeZoomAsync(double newZoom, bool automatic=false)
    {
        if(!automatic)Scaling=ScaleMode.Manual;
        if (Math.Abs(Zoom - newZoom) < 0.001)
            return;

        Zoom = newZoom;
        foreach (var page in Pages)
        {
            page.UpdateReservedHeight(newZoom);
            if (page.IsLoaded)
                page.Invalidate(preserveImage: true);
        }

        await EnsurePageLoadedAsync(CurrentPage);
        SchedulePrefetch(CurrentPage);
    }

    private void SchedulePrefetch(int pageNumber)
    {
        if (_pdfService is not PdfiumRenderingService)
            return;
        _prefetchCancellation?.Cancel();
        _prefetchCancellation?.Dispose();
        if (_disposed)
            return;

        var cancellation = new CancellationTokenSource();
        _prefetchCancellation = cancellation;
        _ = PrefetchNeighborsAsync(pageNumber, cancellation);
    }

    private async Task PrefetchNeighborsAsync(int pageNumber, CancellationTokenSource cancellation)
    {
        try
        {
            foreach (var neighbor in new[] { pageNumber + 1, pageNumber - 1 })
            {
                if (neighbor < 1 || neighbor > Pages.Count)
                    continue;
                await Pages[neighbor - 1].EnsureLoadedAsync(Zoom, PdfRenderPriority.Prefetch, cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceInformation("PDF page prefetch stopped ({0})", ex.GetType().Name);
        }
        finally
        {
            if (ReferenceEquals(_prefetchCancellation, cancellation))
            {
                _prefetchCancellation = null;
                cancellation.Dispose();
            }
        }
    }

    public async Task FitToWidthAsync(double availableWidth)
    {
        if (PageImage is null || availableWidth <= 0)
            return;

        await ChangeZoomAsync(Math.Clamp(Zoom * (availableWidth / PageImage.Width), 0.25, 3.0));
    }

    public async Task FitPageAsync(double availableWidth, double availableHeight)
    {
        if (PageImage is null || availableWidth <= 0 || availableHeight <= 0)
            return;

        var scale = Math.Min(availableWidth / PageImage.Width, availableHeight / PageImage.Height);
        await ChangeZoomAsync(Math.Clamp(Zoom * scale, 0.25, 3.0));
    }

    public Task EnsurePageLoadedAsync(int pageNumber)
    {
        if (_disposed || pageNumber < 1 || pageNumber > Pages.Count)
            return Task.CompletedTask;

        return Pages[pageNumber - 1].EnsureLoadedAsync(Zoom);
    }

    private readonly ImageBudget _budget = new(384L * 1024 * 1024);
    public void TrimImages()
    {
        foreach(var index in _budget.Trim(CurrentPage)) Pages[index-1].Invalidate();
    }

    private void Page_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if(sender is PdfPageViewModel page && e.PropertyName==nameof(PdfPageViewModel.PageImage))
        {
            if(page.PageImage is {} image)
            {
                _budget.Store(page.PageNumber,4L*image.PixelWidth*image.PixelHeight);
                foreach(var index in _budget.Trim(CurrentPage,page.PageNumber)) Pages[index-1].Invalidate();
            }
            else _budget.Forget(page.PageNumber);
        }
        if (!ReferenceEquals(sender, CurrentPageView))
            return;

        if (e.PropertyName is nameof(PdfPageViewModel.PageImage))
            OnPropertyChanged(nameof(PageImage));
        if (e.PropertyName is nameof(PdfPageViewModel.IsBusy))
            OnPropertyChanged(nameof(IsBusy));
        if (e.PropertyName is nameof(PdfPageViewModel.StatusText))
            OnPropertyChanged(nameof(StatusText));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _prefetchCancellation?.Cancel();
        _prefetchCancellation?.Dispose();
        _prefetchCancellation = null;
        _formCancellation.Cancel();
        FormFields.Clear();
        foreach (var thumbnail in Thumbnails)
            thumbnail.Dispose();
        foreach (var page in Pages)
        {
            page.PropertyChanged -= Page_PropertyChanged;
            page.Dispose();
        }
    }
}
