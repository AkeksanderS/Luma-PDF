using System.Windows.Media.Imaging;
using LumaPdf.Models;
using LumaPdf.Services;
using LumaPdf.ViewModels;
using Xunit;

namespace LumaPdf.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public async Task Dispose_DuringMetadataOpen_CancelsAndDoesNotCreateTabOrReleaseReservationEarly()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid()}.pdf");
        var renderer = new BlockingOpenService();
        var viewModel = new MainViewModel(renderer);
        var open = viewModel.OpenAsync(path);

        viewModel.Dispose();
        Assert.True(renderer.Pending[0].Token.IsCancellationRequested);
        Assert.False(WindowManager.Instance.TryBeginSave(path));
        renderer.Complete(0);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open);
        Assert.Empty(viewModel.Documents);
        Assert.Null(viewModel.SelectedTab);
        Assert.True(WindowManager.Instance.TryBeginSave(path));
        WindowManager.Instance.EndSave(path);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => viewModel.OpenAsync(path));
    }

    [Fact]
    public async Task Dispose_DuringInitialization_ReleasesOwnedTabButNotTransferredTab()
    {
        var textLayer = new BlockingPdfTextLayerService();
        var origin = new MainViewModel(new FakePdfRenderingService(1), textLayerService: textLayer);
        var destination = new MainViewModel(new FakePdfRenderingService(1));
        var open = origin.OpenAsync("transferred.pdf");
        var transferred = Assert.Single(origin.Documents);
        origin.Documents.Remove(transferred);
        origin.SelectedTab = null;
        destination.Documents.Add(transferred);
        destination.SelectedTab = transferred;
        var ownedOpen = origin.OpenAsync("owned.pdf", selectTab: false);
        var owned = Assert.Single(origin.Documents);
        origin.Dispose();
        origin.Dispose();
        Assert.Empty(origin.Documents);
        Assert.True(textLayer.Tokens[1].IsCancellationRequested);
        Assert.False(textLayer.Tokens[0].IsCancellationRequested);
        Assert.Same(transferred, Assert.Single(destination.Documents));
        textLayer.Complete();
        await Task.WhenAll(open, ownedOpen);
        Assert.Same(transferred, destination.SelectedTab);
        Assert.False(textLayer.Tokens[0].IsCancellationRequested);
        await owned.EnsurePageLoadedAsync(1);
        destination.Dispose();
    }

    [Fact]
    public async Task CopySource_IsAssociatedWithCopyRatherThanSelectedTab()
    {
        var viewModel = new MainViewModel(new FakePdfRenderingService(1));
        await viewModel.OpenAsync("source.pdf");
        var source = viewModel.SelectedTab!;
        await viewModel.OpenAsync("copy.pdf");
        var copy = viewModel.SelectedTab!;
        viewModel.SelectedTab = source;

        viewModel.RecordCopySource(source.Document.FilePath, "copy.pdf");

        Assert.False(source.HasPreviousCopySource);
        Assert.True(copy.HasPreviousCopySource);
        Assert.Equal(source.Document.FilePath, copy.PreviousCopySourcePath);
        viewModel.CloseTabCommand.Execute(source);
        Assert.True(copy.HasPreviousCopySource);
    }

    [Fact]
    public async Task CopySource_IsRecordedForClosedSourceButNotSamePath()
    {
        var viewModel = new MainViewModel(new FakePdfRenderingService(1));
        await viewModel.OpenAsync("source.pdf");
        var source = viewModel.SelectedTab!;
        var sourcePath = source.Document.FilePath;
        viewModel.RecordCopySource(sourcePath, "source.pdf");
        Assert.False(source.HasPreviousCopySource);
        await viewModel.OpenAsync("copy.pdf");
        var copy = viewModel.SelectedTab!;
        viewModel.CloseTabCommand.Execute(source);
        viewModel.RecordCopySource(sourcePath, "copy.pdf");
        Assert.Equal(sourcePath, copy.PreviousCopySourcePath);
    }

    [Fact]
    public async Task CopySource_IsPresentBeforeInitializingTabCanBeMoved()
    {
        var textLayer = new BlockingPdfTextLayerService();
        var origin = new MainViewModel(new FakePdfRenderingService(1), textLayerService: textLayer);
        var destination = new MainViewModel(new FakePdfRenderingService(1));
        var open = origin.OpenAsync("moving-copy.pdf", copySourcePath: "source.pdf");

        var copy = Assert.Single(origin.Documents);
        Assert.False(open.IsCompleted);
        Assert.Equal(System.IO.Path.GetFullPath("source.pdf"), copy.PreviousCopySourcePath);
        origin.Documents.Remove(copy);
        destination.Documents.Add(copy);
        textLayer.Complete();
        await open;
        Assert.Equal(System.IO.Path.GetFullPath("source.pdf"), Assert.Single(destination.Documents).PreviousCopySourcePath);
    }

    [Fact]
    public async Task ParallelOpen_SetsSourceOnExistingTabWhenMetadataCompletesOutOfOrder()
    {
        var renderer = new BlockingOpenService();
        var viewModel = new MainViewModel(renderer);
        var copyOpen = viewModel.OpenAsync("parallel-copy.pdf", copySourcePath: "source.pdf");
        var otherOpen = viewModel.OpenAsync("parallel-copy.pdf");
        renderer.Complete(1);
        await otherOpen;
        var tab = Assert.Single(viewModel.Documents);
        renderer.Complete(0);
        await copyOpen;

        Assert.Same(tab, Assert.Single(viewModel.Documents));
        Assert.Equal(System.IO.Path.GetFullPath("source.pdf"), tab.PreviousCopySourcePath);
    }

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
    public async Task OpenAsync_CoordinatesWithSaveEvenWhenCalledDirectly()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"{Guid.NewGuid()}.pdf");
        var manager = WindowManager.Instance;
        var textLayer = new BlockingPdfTextLayerService();
        var viewModel = new MainViewModel(new FakePdfRenderingService(1), textLayerService: textLayer);

        Assert.True(manager.TryBeginSave(path));
        try
        {
            await Assert.ThrowsAsync<FileOperationBusyException>(() => viewModel.OpenAsync(path));
            Assert.Empty(viewModel.Documents);
        }
        finally { manager.EndSave(path); }

        var open = viewModel.OpenAsync(path);
        try
        {
            Assert.True(textLayer.Started);
            Assert.False(manager.TryBeginSave(path));
        }
        finally { textLayer.Complete(); }
        await open;
        Assert.True(manager.TryBeginSave(path));
        manager.EndSave(path);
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
    public async Task MoveTab_ToAnotherWindow_PreservesTabAndUpdatesSelection()
    {
        using var source = new MainViewModel(new FakePdfRenderingService(2));
        using var target = new MainViewModel(new FakePdfRenderingService(2));
        await source.OpenAsync("remaining.pdf");
        var remaining = source.SelectedTab!;
        await source.OpenAsync("moving.pdf");
        var moving = source.SelectedTab!;
        await moving.NavigateAsync(2);

        Assert.True(source.TryMoveTabTo(moving, target));
        Assert.Same(remaining, Assert.Single(source.Documents));
        Assert.Same(remaining, source.SelectedTab);
        Assert.Same(moving, Assert.Single(target.Documents));
        Assert.Same(moving, target.SelectedTab);
        Assert.Equal(2, moving.CurrentPage);
    }

    [Fact]
    public async Task MoveTab_RejectsExistingDocumentWithoutChangingEitherWindow()
    {
        using var source = new MainViewModel(new FakePdfRenderingService(2));
        using var target = new MainViewModel(new FakePdfRenderingService(2));
        await source.OpenAsync("move.pdf");
        await target.OpenAsync("MOVE.pdf");
        var moving = source.SelectedTab!;
        var existing = target.SelectedTab!;
        await moving.NavigateAsync(2);

        Assert.False(source.TryMoveTabTo(moving, target));
        Assert.Same(moving, Assert.Single(source.Documents));
        Assert.Same(moving, source.SelectedTab);
        Assert.Equal(2, moving.CurrentPage);
        Assert.Same(existing, Assert.Single(target.Documents));
        Assert.Same(existing, target.SelectedTab);
    }

    [Fact]
    public async Task MoveTab_RejectsPendingMetadataUntilAllOpensFinish()
    {
        using var source = new MainViewModel(new FakePdfRenderingService(1));
        var renderer = new BlockingOpenService();
        using var target = new MainViewModel(renderer);
        await source.OpenAsync("pending-move.pdf");
        var moving = source.SelectedTab!;
        var first = target.OpenAsync("pending-move.pdf");
        var second = target.OpenAsync("pending-move.pdf");

        Assert.False(source.TryMoveTabTo(moving, target));
        renderer.Complete(0);
        await first;
        target.CloseTabCommand.Execute(target.SelectedTab);
        Assert.False(source.TryMoveTabTo(moving, target));
        Assert.Same(moving, source.SelectedTab);
        renderer.Complete(1);
        await second;
        Assert.False(source.TryMoveTabTo(moving, target));
        target.CloseTabCommand.Execute(target.SelectedTab);
        Assert.True(source.TryMoveTabTo(moving, target));
        Assert.Empty(source.Documents);
        Assert.Same(moving, target.SelectedTab);
    }

    [Fact]
    public async Task MoveTab_RejectsTargetDuringInitialization()
    {
        using var source = new MainViewModel(new FakePdfRenderingService(1));
        var textLayer = new BlockingPdfTextLayerService();
        using var target = new MainViewModel(new FakePdfRenderingService(1), textLayerService: textLayer);
        await source.OpenAsync("initializing-move.pdf");
        var moving = source.SelectedTab!;
        var open = target.OpenAsync("initializing-move.pdf");
        Assert.False(source.TryMoveTabTo(moving, target));
        Assert.Same(moving, source.SelectedTab);
        textLayer.Complete();
        await open;
        Assert.Single(target.Documents);
    }

    [Fact]
    public async Task OpeningSamePathWhileMetadataLoads_DoesNotCreateDuplicate()
    {
        var renderer = new BlockingOpenService();
        var viewModel = new MainViewModel(renderer);
        var first = viewModel.OpenAsync("parallel.pdf");
        var second = viewModel.OpenAsync("parallel.pdf");
        Assert.Equal(2, renderer.Pending.Count);

        renderer.Complete(0);
        await first;
        var tab = Assert.Single(viewModel.Documents);
        renderer.Complete(1);
        await second;

        Assert.Same(tab, Assert.Single(viewModel.Documents));
    }

    [Fact]
    public async Task OpenAsync_DoesNotOverrideSelectionChangedDuringMetadataLoad()
    {
        var renderer = new BlockingOpenService();
        var viewModel = new MainViewModel(renderer);
        var first = viewModel.OpenAsync("first.pdf");
        renderer.Complete(0);
        await first;
        var original = viewModel.SelectedTab;
        var second = viewModel.OpenAsync("second.pdf");
        viewModel.SelectedTab = null;
        renderer.Complete(1);
        await second;
        Assert.Null(viewModel.SelectedTab);
        Assert.Contains(original!, viewModel.Documents);
        Assert.Equal(2, viewModel.Documents.Count);
    }

    [Fact]
    public async Task OpenAsync_CanOpenWithoutChangingSelection()
    {
        var viewModel = new MainViewModel(new FakePdfRenderingService(1));
        await viewModel.OpenAsync("first.pdf");
        var selected = viewModel.SelectedTab;
        await viewModel.OpenAsync("copy.pdf", selectTab: false);
        Assert.Same(selected, viewModel.SelectedTab);
        Assert.Equal(2, viewModel.Documents.Count);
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

    private sealed class BlockingOpenService : IPdfRenderingService
    {
        private readonly FakePdfRenderingService _renderer = new(1);
        public List<(string Path, TaskCompletionSource<PdfDocumentInfo> Completion, CancellationToken Token)> Pending { get; } = [];

        public Task<PdfDocumentInfo> OpenAsync(string filePath, CancellationToken cancellationToken)
        {
            var completion = new TaskCompletionSource<PdfDocumentInfo>(TaskCreationOptions.RunContinuationsAsynchronously);
            Pending.Add((filePath, completion, cancellationToken));
            return completion.Task;
        }

        public void Complete(int index) => Pending[index].Completion.SetResult(new PdfDocumentInfo(Pending[index].Path, 1));
        public Task<BitmapSource> RenderPageAsync(PdfDocumentInfo document, int zeroBasedPage, double zoom, CancellationToken cancellationToken) =>
            _renderer.RenderPageAsync(document, zeroBasedPage, zoom, cancellationToken);
        public Task<BitmapSource> RenderThumbnailAsync(PdfDocumentInfo document, int zeroBasedPage, CancellationToken cancellationToken) =>
            _renderer.RenderThumbnailAsync(document, zeroBasedPage, cancellationToken);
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
        public List<CancellationToken> Tokens { get; } = [];

        public Task<IReadOnlyList<PdfTextLine>> GetPageLinesAsync(string filePath, int pageNumber, CancellationToken cancellationToken)
        {
            Started = true;
            Tokens.Add(cancellationToken);
            return _completion.Task;
        }

        public void Complete() => _completion.SetResult(Array.Empty<PdfTextLine>());
    }
}
