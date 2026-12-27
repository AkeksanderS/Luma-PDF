using LumaPdf.Services;
using System.Runtime.CompilerServices;
using Xunit;

namespace LumaPdf.Tests;

public sealed class PdfRenderQueueTests
{
    private sealed class TrackedResource : IDisposable
    {
        public int Disposals;
        public void Dispose() => Interlocked.Increment(ref Disposals);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CanceledReturnedResource_IsDisposedOnlyWhenOwnershipWasExplicitlyTransferred(bool owned)
    {
        var queue = new PdfRenderQueue();
        using var cancellation = new CancellationTokenSource();
        var resource = new TrackedResource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<TrackedResource> Render(CancellationToken _)
        {
            started.SetResult();
            await release.Task;
            return resource;
        }
        var request = owned
            ? queue.EnqueueOwnedAsync(PdfRenderPriority.CurrentPage, Render, cancellation.Token)
            : queue.EnqueueAsync(PdfRenderPriority.CurrentPage, Render, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        cancellation.Cancel();
        release.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(owned ? 1 : 0, resource.Disposals);
    }

    [Fact]
    public async Task OwnedResult_IsTransferredToCallerOnSuccess()
    {
        var resource = new TrackedResource();
        var result = await new PdfRenderQueue().EnqueueOwnedAsync(PdfRenderPriority.CurrentPage,
            _ => Task.FromResult(resource), CancellationToken.None);
        Assert.Same(resource, result);
        Assert.Equal(0, resource.Disposals);
        result.Dispose();
        Assert.Equal(1, resource.Disposals);
    }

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

    [Fact]
    public async Task PendingCancellation_ReleasesCapturedContextBeforeQueueIsUnblocked()
    {
        var queue = new PdfRenderQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var running = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
        {
            started.SetResult();
            await release.Task;
            return 0;
        }, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        try
        {
            var (request, captured) = EnqueueCapturedContext(queue, cancellation.Token);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.True(captured.IsAlive);

            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            Assert.False(captured.IsAlive);
            Assert.False(running.IsCompleted);
        }
        finally
        {
            release.TrySetResult();
            await running.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (Task<int> Request, WeakReference Captured) EnqueueCapturedContext(PdfRenderQueue queue, CancellationToken token)
    {
        var captured = new object();
        var weak = new WeakReference(captured);
        var request = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, _ => Task.FromResult(captured.GetHashCode()), token);
        return (request, weak);
    }

    [Fact]
    public async Task WaitingForPageCount_CanBeCanceledBeforeBusyQueueIsReleased()
    {
        var queue = new PdfRenderQueue();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        var running = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
        {
            started.SetResult();
            await release.Task;
            return 0;
        }, CancellationToken.None);
        await started.Task;
        var executed = false;
        var count = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, _ =>
        {
            executed = true;
            return Task.FromResult(1);
        }, cancellation.Token);
        var waiting = count.WaitAsync(cancellation.Token);
        try
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.False(running.IsCompleted);
        }
        finally { release.SetResult(); }
        await running;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => count);
        Assert.False(executed);
    }

    [Fact]
    public async Task PendingCancellation_ReleasesCallerGate_WithoutStartingCanceledWorkOrChangingPriority()
    {
        var queue = new PdfRenderQueue();
        using var gate = new SemaphoreSlim(1, 1);
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var running = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, async _ =>
        {
            started.SetResult();
            await release.Task;
            order.Add("running");
            return 0;
        }, CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await gate.WaitAsync(TestContext.Current.CancellationToken);
        async Task OcrAsync()
        {
            try
            {
                await queue.EnqueueAsync(PdfRenderPriority.CurrentPage, _ =>
                {
                    order.Add("canceled");
                    return Task.FromResult(0);
                }, cancellation.Token);
            }
            finally { gate.Release(); }
        }
        var ocr = OcrAsync();
        var thumbnail = queue.EnqueueAsync(PdfRenderPriority.Thumbnail, _ => { order.Add("thumbnail"); return Task.FromResult(0); }, CancellationToken.None);
        var current = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, _ => { order.Add("current"); return Task.FromResult(0); }, CancellationToken.None);
        try
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ocr.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.True(await gate.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            gate.Release();
            Assert.False(running.IsCompleted);
            Assert.False(current.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await Task.WhenAll(running, thumbnail, current).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(new[] { "running", "current", "thumbnail" }, order);
    }

    [Fact]
    public async Task StartedCancellation_WaitsForDelegateBeforeReleasingQueue()
    {
        var queue = new PdfRenderQueue();
        using var cancellation = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var running = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
        {
            started.SetResult();
            await release.Task;
            return 1;
        }, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        var next = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, _ => Task.FromResult(2), CancellationToken.None);
        try
        {
            cancellation.Cancel();
            Assert.False(running.IsCompleted);
            Assert.False(next.IsCompleted);
        }
        finally { release.TrySetResult(); }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.Equal(2, await next.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CancellationRacingStart_NeverCompletesWhileDelegateIsRunning()
    {
        for (var i = 0; i < 200; i++)
        {
            var queue = new PdfRenderQueue();
            using var cancellation = new CancellationTokenSource();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = queue.EnqueueAsync(PdfRenderPriority.CurrentPage, async _ =>
            {
                started.TrySetResult();
                await release.Task;
                return 0;
            }, cancellation.Token);
            await Task.Run(cancellation.Cancel, TestContext.Current.CancellationToken);
            try
            {
                await Task.WhenAny(started.Task, request).WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                if (started.Task.IsCompleted)
                    Assert.False(request.IsCompleted);
                else
                    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            }
            finally { release.TrySetResult(); }
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        }
    }
}
