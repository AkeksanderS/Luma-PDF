using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LumaPdf.Models;
using LumaPdf.Services;

namespace LumaPdf.ViewModels;

public partial class PageThumbnailViewModel : ObservableObject, IDisposable
{
    private readonly PdfDocumentInfo _document;
    private readonly IPdfRenderingService _pdfService;
    private CancellationTokenSource? _cancellation;
    private Task? _loadingTask;

    public PageThumbnailViewModel(int pageNumber, PdfDocumentInfo document, IPdfRenderingService pdfService)
    {
        PageNumber = pageNumber;
        _document = document;
        _pdfService = pdfService;
    }

    public int PageNumber { get; }

    [ObservableProperty] private BitmapSource? preview;
    [ObservableProperty] private bool isPreviewLoading;
    [ObservableProperty] private bool previewLoadFailed;

    public Task EnsurePreviewAsync()
    {
        if (Preview is not null)
            return Task.CompletedTask;

        return _loadingTask ??= LoadPreviewAsync();
    }

    [RelayCommand]
    private Task RetryPreviewAsync()
    {
        if (Preview is not null || IsPreviewLoading)
            return Task.CompletedTask;

        PreviewLoadFailed = false;
        _loadingTask = null;
        return EnsurePreviewAsync();
    }

    private async Task LoadPreviewAsync()
    {
        await Task.Yield();
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        IsPreviewLoading = true;
        PreviewLoadFailed = false;
        try
        {
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    Preview = await _pdfService.RenderThumbnailAsync(_document, PageNumber - 1, cancellation.Token);
                    if (Preview is null)
                        throw new InvalidOperationException("PDFium returned an empty thumbnail.");

                    return;
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex) when (attempt < 2)
                {
                    System.Diagnostics.Trace.TraceWarning("PDF thumbnail render attempt {0} failed ({1}); retrying.", attempt, ex.GetType().Name);
                    await Task.Delay(150, cancellation.Token);
                }
                catch (Exception ex)
                {
                    PreviewLoadFailed = true;
                    System.Diagnostics.Trace.TraceError("PDF thumbnail render failed after retry ({0}): {1}", ex.GetType().Name, ex.Message);
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            IsPreviewLoading = false;
            if (ReferenceEquals(_cancellation, cancellation))
                _cancellation = null;
            if (Preview is null)
                _loadingTask = null;
            cancellation.Dispose();
        }
    }

    public void Dispose()
    {
        _cancellation?.Cancel();
    }
}
