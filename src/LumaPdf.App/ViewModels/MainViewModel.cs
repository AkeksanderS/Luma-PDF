using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LumaPdf.Models;
using LumaPdf.Services;

namespace LumaPdf.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IPdfRenderingService _pdfService;
    private readonly IPdfTextSearchService _textSearchService;
    private readonly IPdfTextLayerService _textLayerService;
    private readonly CancellationTokenSource _openCancellation = new();
    private readonly Dictionary<string, int> _pendingOpens = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;
    private CancellationTokenSource? _searchCancellation;

    public MainViewModel(
        IPdfRenderingService pdfService,
        IPdfTextSearchService? textSearchService = null,
        IPdfTextLayerService? textLayerService = null)
    {
        _pdfService = pdfService;
        _textSearchService = textSearchService ?? new PdfTextSearchService();
        _textLayerService = textLayerService ?? new PdfTextLayerService();
    }

    public ObservableCollection<PdfTabViewModel> Documents { get; } = [];
    public ObservableCollection<PdfSearchResult> SearchResults { get; } = [];

    [ObservableProperty] private PdfTabViewModel? selectedTab;
    [ObservableProperty] private string searchQuery = string.Empty;
    [ObservableProperty] private string searchStatus = string.Empty;
    [ObservableProperty] private bool isSearching;

    partial void OnSelectedTabChanged(PdfTabViewModel? value)
    {
        _searchCancellation?.Cancel();
        SearchResults.Clear();
        SearchStatus = string.Empty;
        OnPropertyChanged(nameof(HasDocument));
        OnPropertyChanged(nameof(StatusText));
    }

    partial void OnSelectedTabChanging(PdfTabViewModel? value)
    {
        if (SelectedTab is not null)
            SelectedTab.PropertyChanged -= OnSelectedTabPropertyChanged;
        if (value is not null)
            value.PropertyChanged += OnSelectedTabPropertyChanged;
    }

    public bool HasDocument => SelectedTab is not null;
    public string StatusText => SelectedTab?.StatusText ?? "Откройте PDF-файл или перетащите его в окно";

    public void RecordCopySource(string sourcePath, string copyPath)
    {
        var fullPath = Path.GetFullPath(copyPath);
        var copy = Documents.FirstOrDefault(tab => string.Equals(tab.Document.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));
        var fullSourcePath = Path.GetFullPath(sourcePath);
        if (copy is not null && !string.Equals(fullSourcePath, fullPath, StringComparison.OrdinalIgnoreCase))
            copy.PreviousCopySourcePath = fullSourcePath;
    }

    public void SelectRelativeTab(int offset)
    {
        if (Documents.Count < 2 || SelectedTab is null) return;
        var index = Documents.IndexOf(SelectedTab);
        var nextIndex = (index + offset + Documents.Count) % Documents.Count;
        SelectedTab = Documents[nextIndex];
    }

    public bool TryMoveTabTo(PdfTabViewModel tab, MainViewModel target)
    {
        if (_disposed || target._disposed || ReferenceEquals(this, target) || !Documents.Contains(tab))
            return false;

        var path = Path.GetFullPath(tab.Document.FilePath);
        if (target._pendingOpens.ContainsKey(path) || target.Documents.Any(item =>
            string.Equals(Path.GetFullPath(item.Document.FilePath), path, StringComparison.OrdinalIgnoreCase)))
            return false;

        Documents.Remove(tab);
        if (ReferenceEquals(SelectedTab, tab))
            SelectedTab = Documents.LastOrDefault();
        target.Documents.Add(tab);
        target.SelectedTab = tab;
        return true;
    }

    private void OnSelectedTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PdfTabViewModel.StatusText) or nameof(PdfTabViewModel.IsBusy))
            OnPropertyChanged(nameof(StatusText));
    }

    public async Task OpenAsync(string filePath, bool selectTab = true, string? copySourcePath = null)
    {
        if (_disposed) throw new OperationCanceledException();
        var fullPath = Path.GetFullPath(filePath);
        if (!WindowManager.Instance.TryBeginOpen(fullPath))
            throw new FileOperationBusyException();
        _pendingOpens.TryGetValue(fullPath, out var pendingCount);
        _pendingOpens[fullPath] = pendingCount + 1;
        try
        {
            await OpenCoreAsync(fullPath, selectTab, copySourcePath);
        }
        finally
        {
            if (_pendingOpens[fullPath] == 1) _pendingOpens.Remove(fullPath);
            else _pendingOpens[fullPath]--;
            WindowManager.Instance.EndOpen(fullPath);
        }
    }

    private async Task OpenCoreAsync(string fullPath, bool selectTab, string? copySourcePath)
    {
        var selectedAtStart = SelectedTab;
        var existingTab = Documents.FirstOrDefault(tab =>
            string.Equals(tab.Document.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));

        if (existingTab is not null)
        {
            SetCopySource(existingTab, copySourcePath, fullPath);
            if (selectTab) SelectedTab = existingTab;
            return;
        }

        PdfTabViewModel? tab = null;
        var openTimer = Stopwatch.StartNew();
        try
        {
            var metadataTimer = Stopwatch.StartNew();
            var cancellationToken = _openCancellation.Token;
            var document = await _pdfService.OpenAsync(fullPath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            System.Diagnostics.Trace.TraceInformation("PDF metadata opened in {0:F0} ms ({1} pages)", metadataTimer.Elapsed.TotalMilliseconds, document.PageCount);
            existingTab = Documents.FirstOrDefault(item => string.Equals(item.Document.FilePath, fullPath, StringComparison.OrdinalIgnoreCase));
            if (existingTab is not null)
            {
                SetCopySource(existingTab, copySourcePath, fullPath);
                if (selectTab && ReferenceEquals(SelectedTab, selectedAtStart)) SelectedTab = existingTab;
                return;
            }
            tab = new PdfTabViewModel(document, _pdfService, _textLayerService);
            SetCopySource(tab, copySourcePath, fullPath);
            if (_pdfService is PdfiumRenderingService pdfium)
            {
                var geometries = await pdfium.MeasurePagesAsync(document, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                tab.SetPageGeometries(geometries, tab.Zoom);
            }
            var initializeTask = tab.InitializeAsync();
            Documents.Add(tab);
            if (selectTab && ReferenceEquals(SelectedTab, selectedAtStart)) SelectedTab = tab;
            await initializeTask;
        }
        catch (Exception ex)
        {
            if (tab is not null && Documents.Contains(tab))
            {
                tab.Dispose();
                Documents.Remove(tab);
                if (ReferenceEquals(SelectedTab, tab))
                    SelectedTab = Documents.LastOrDefault();
            }
            System.Diagnostics.Trace.TraceError("PDF open failed ({0})", ex.GetType().Name);
            throw;
        }
        finally
        {
            System.Diagnostics.Trace.TraceInformation("PDF open request completed in {0:F0} ms", openTimer.Elapsed.TotalMilliseconds);
        }
    }

    private static void SetCopySource(PdfTabViewModel tab, string? sourcePath, string copyPath)
    {
        if (sourcePath is null) return;
        var fullSourcePath = Path.GetFullPath(sourcePath);
        if (!string.Equals(fullSourcePath, copyPath, StringComparison.OrdinalIgnoreCase))
            tab.PreviousCopySourcePath = fullSourcePath;
    }

    public Stack<string> RecentlyClosed { get; } = new();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _openCancellation.Cancel();
        _searchCancellation?.Cancel();
        SelectedTab = null;
        foreach (var tab in Documents)
            tab.Dispose();
        Documents.Clear();
        _openCancellation.Dispose();
    }

    [RelayCommand]
    private void CloseTab(PdfTabViewModel? tab)
    {
        if (tab is null || !Documents.Contains(tab)) return;

        RecentlyClosed.Push(tab.Document.FilePath);
        var closingIndex = Documents.IndexOf(tab);
        tab.Dispose();
        Documents.Remove(tab);
        if (ReferenceEquals(SelectedTab, tab))
            SelectedTab = Documents.Count == 0 ? null : Documents[Math.Min(closingIndex, Documents.Count - 1)];
    }

    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        if (SelectedTab is not null) await SelectedTab.NavigateAsync(SelectedTab.CurrentPage - 1);
    }

    [RelayCommand]
    private async Task NextPageAsync()
    {
        if (SelectedTab is not null) await SelectedTab.NavigateAsync(SelectedTab.CurrentPage + 1);
    }

    [RelayCommand]
    private async Task GoToPageAsync()
    {
        if (SelectedTab is not null) await SelectedTab.GoToPageAsync();
    }

    [RelayCommand]
    private async Task ZoomInAsync()
    {
        if (SelectedTab is not null) await SelectedTab.ChangeZoomAsync(Math.Min(SelectedTab.Zoom + 0.1, 3.0));
    }

    [RelayCommand]
    private async Task ZoomOutAsync()
    {
        if (SelectedTab is not null) await SelectedTab.ChangeZoomAsync(Math.Max(SelectedTab.Zoom - 0.1, 0.25));
    }

    public async Task FitToWidthAsync(double availableWidth)
    {
        if (SelectedTab is not null) await SelectedTab.FitToWidthAsync(availableWidth);
    }

    public async Task FitPageAsync(double availableWidth, double availableHeight)
    {
        if (SelectedTab is not null) await SelectedTab.FitPageAsync(availableWidth, availableHeight);
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        var tab = SelectedTab;
        var query = SearchQuery.Trim();
        if (tab is null || query.Length == 0)
        {
            SearchResults.Clear();
            SearchStatus = string.Empty;
            return;
        }

        _searchCancellation?.Cancel();
        var cancellation = new CancellationTokenSource();
        _searchCancellation = cancellation;
        SearchResults.Clear();
        SearchStatus = "Поиск…";
        IsSearching = true;

        try
        {
            var results = await _textSearchService.SearchAsync(tab.Document.FilePath, query, cancellation.Token);
            if (!cancellation.IsCancellationRequested && ReferenceEquals(SelectedTab, tab))
            {
                foreach (var result in results)
                    SearchResults.Add(result);

                SearchStatus = results.Count == 0
                    ? "Ничего не найдено. В сканах без текстового слоя поиск не работает."
                    : $"Найдено: {results.Count}";
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.TraceError("PDF text search failed ({0})", ex.GetType().Name);
            if (ReferenceEquals(SelectedTab, tab))
                SearchStatus = "Не удалось выполнить поиск в этом PDF.";
        }
        finally
        {
            if (ReferenceEquals(_searchCancellation, cancellation))
            {
                _searchCancellation = null;
                IsSearching = false;
            }

            cancellation.Dispose();
        }
    }

}
