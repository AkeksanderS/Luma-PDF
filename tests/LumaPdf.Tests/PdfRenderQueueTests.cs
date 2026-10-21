using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfRenderQueueTests
{
    [Fact]
    public async Task EnqueueAsync_RunsCurrentPageBeforePendingThumbnails_AndKeepsThumbnailOrder()
    {
        var queue = new PdfRenderQueue();
        var runningStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executionOrder = new List<string>();

        var running = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, async _ =>
        {
            runningStarted.SetResult();
            await releaseRunning.Task;
            executionOrder.Add("running");
            return 0;
        }, CancellationToken.None);
        await runningStarted.Task;

        var firstThumbnail = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, _ =>
        {
            executionOrder.Add("thumbnail-1");
            return Task.FromResult(0);
        }, CancellationToken.None);
        var secondThumbnail = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, _ =>
        {
            executionOrder.Add("thumbnail-2");
            return Task.FromResult(0);
        }, CancellationToken.None);
        var currentPage = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, _ =>
        {
            executionOrder.Add("current-page");
            return Task.FromResult(0);
        }, CancellationToken.None);

        releaseRunning.SetResult();
        await Task.WhenAll(running, firstThumbnail, secondThumbnail, currentPage);

        Assert.Equal(new[] { "running", "current-page", "thumbnail-1", "thumbnail-2" }, executionOrder);
    }

    [Fact]
    public async Task EnqueueAsync_SkipsCanceledPendingRequest()
    {
        var queue = new PdfRenderQueue();
        var runningStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRunning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();

        var running = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
        {
            runningStarted.SetResult();
            await releaseRunning.Task;
            return 0;
        }, CancellationToken.None);
        await runningStarted.Task;

        var canceledRequest = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, _ => Task.FromResult(1), cancellation.Token);
        cancellation.Cancel();
        releaseRunning.SetResult();

        await running;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceledRequest);
    }
}
