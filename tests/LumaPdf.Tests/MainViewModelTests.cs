using System.Windows.Media.Imaging;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Xunit;

namespace LumaPdf.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task OpenAsync_CreatesTabAndLoadsFirstPage()
    {
        var renderer = new FakePdfRenderingService(pageCount: 3);
        var viewModel = new MainViewModel(renderer);

        await viewModel.OpenAsync("sample.pdf");

        Assert.Single(viewModel.Documents);
        Assert.Equal("sample.pdf", viewModel.SelectedTab?.Title);
        Assert.Equal(3, viewModel.SelectedTab?.Document.PageCount);
        Assert.Equal(new[] { 1, 2, 3 }, viewModel.SelectedTab?.Pages.Select(page => page.PageNumber));
        Assert.Equal(1, viewModel.SelectedTab?.CurrentPage);
        Assert.Equal(new[] { 1, 2, 3 }, viewModel.SelectedTab?.Thumbnails.Select(thumbnail => thumbnail.PageNumber));
        Assert.Equal(new[] { 0 }, renderer.RenderedPages);
    }

    [Fact]
    public async Task OpenAsync_ShowsTabWhileTextLayerIsStillLoading()
    {
        var textLayerService = new BlockingPdfTextLayerService();
        var viewModel = new MainViewModel(new FakePdfRenderingService(pageCount: 1), textLayerService: textLayerService);

        var openTask = viewModel.OpenAsync("sample.pdf");

        Assert.Single(viewModel.Documents);
        Assert.NotNull(viewModel.SelectedTab);
        Assert.NotNull(viewModel.SelectedTab.Pages[0].PageImage);
        Assert.True(textLayerService.Started);
        Assert.False(openTask.IsCompleted);

        textLayerService.Complete();
        await openTask;
    }

    [Fact]
    public async Task OpeningSamePathTwice_SelectsExistingTab()
    {
        var renderer = new FakePdfRenderingService(pageCount: 3);
        var viewModel = new MainViewModel(renderer);

        await viewModel.OpenAsync("sample.pdf");
        var originalTab = viewModel.SelectedTab;
        await viewModel.OpenAsync("sample.pdf");

        Assert.Single(viewModel.Documents);
        Assert.Same(originalTab, viewModel.SelectedTab);
        Assert.Single(renderer.RenderedPages);
    }

    [Fact]
    public async Task SwitchingTabs_PreservesEachPageAndZoom()
    {
        var renderer = new FakePdfRenderingService(pageCount: 2);
        var viewModel = new MainViewModel(renderer);
        await viewModel.OpenAsync("sample.pdf");
        var firstTab = viewModel.SelectedTab!;
        await firstTab.NavigateAsync(2);

        await viewModel.OpenAsync("other.pdf");
        var secondTab = viewModel.SelectedTab!;
        await secondTab.ChangeZoomAsync(1.5);

        viewModel.SelectedTab = firstTab;
        Assert.Equal(2, viewModel.SelectedTab.CurrentPage);
        Assert.Equal(1.0, viewModel.SelectedTab.Zoom);

        viewModel.SelectedTab = secondTab;
        Assert.Equal(1, viewModel.SelectedTab.CurrentPage);
        Assert.Equal(1.5, viewModel.SelectedTab.Zoom);
    }

    [Fact]
    public async Task ClosingSelectedTab_SelectsNeighborAndClearsWhenLastTabCloses()
    {
        var viewModel = new MainViewModel(new FakePdfRenderingService(pageCount: 2));
        await viewModel.OpenAsync("first.pdf");
        await viewModel.OpenAsync("second.pdf");
        var secondTab = viewModel.SelectedTab!;

        viewModel.CloseTabCommand.Execute(secondTab);

        Assert.Single(viewModel.Documents);
        Assert.Equal("first.pdf", viewModel.SelectedTab?.Title);

        viewModel.CloseTabCommand.Execute(viewModel.SelectedTab);
        Assert.Empty(viewModel.Documents);
        Assert.Null(viewModel.SelectedTab);
    }

    [Fact]
    public async Task SearchCommand_PopulatesResultsForSelectedDocument()
    {
        var result = new PdfSearchResult(2, "Before ", "needle", " after");
        var viewModel = new MainViewModel(
            new FakePdfRenderingService(pageCount: 3),
            new FakePdfTextSearchService([result]));
        await viewModel.OpenAsync("sample.pdf");
        viewModel.SearchQuery = "needle";

        await viewModel.SearchCommand.ExecuteAsync(null);

        Assert.Single(viewModel.SearchResults);
        Assert.Same(result, viewModel.SearchResults[0]);
        Assert.Equal("Найдено: 1", viewModel.SearchStatus);
        Assert.False(viewModel.IsSearching);
    }

    private sealed class FakePdfRenderingService(int pageCount) : IPdfRenderingService
    {
        public List<int> RenderedPages { get; } = [];

        public Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken) =>
            Task.FromResult(new PdfDocumentInfo(filePath, pageCount));

        public Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken)
        {
            RenderedPages.Add(zeroBasedPage);
            var bitmap = BitmapSource.Create(1, 1, 96, 96, System.Windows.Media.PixelFormats.Bgra32,
                null, new byte[4], 4);
            bitmap.Freeze();
            return Task.FromResult(bitmap);
        }

        public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken) =>
            Task.FromResult<BitmapSource>(null!);
    }

    private sealed class FakePdfTextSearchService(IReadOnlyList<PdfSearchResult> results) : IPdfTextSearchService
    {
        public Task<IReadOnlyList<PdfSearchResult>> SearchAsync(string filePath, string query, CancellationToken cancellationToken) =>
            Task.FromResult(results);
    }

    private sealed class BlockingPdfTextLayerService : IPdfTextLayerService
    {
        private readonly TaskCompletionSource<IReadOnlyList<PdfTextLine>> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool Started { get; private set; }

        public Task<IReadOnlyList<PdfTextLine>> GetPageLinesAsync(string filePath, int pageNumber, CancellationToken cancellationToken)
        {
            Started = true;
            return _completion.Task;
        }

        public void Complete() => _completion.SetResult(Array.Empty<PdfTextLine>());
    }
}
