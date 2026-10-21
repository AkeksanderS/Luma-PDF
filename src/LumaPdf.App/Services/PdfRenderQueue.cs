namespace LumaPdf.Services;

public enum PdfRenderPriority
{
    CurrentPage = 0,
    Thumbnail = 1
}

public sealed class PdfRenderQueue
{
    private readonly object _gate = new();
    private readonly PriorityQueue<IRenderRequest, (PdfRenderPriority Priority, long Sequence)> _pending = new();
    private long _sequence;
    private bool _isProcessing;

    public Task<T> EnqueueAsync<T>(
        PdfRenderPriority priority,
        Func<CancellationToken, Task<T>> renderAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(renderAsync);
        var request = new RenderRequest<T>(renderAsync, cancellationToken);
        var startProcessor = false;

        lock (_gate)
        {
            _pending.Enqueue(request, (priority, _sequence++));
            if (!_isProcessing)
            {
                _isProcessing = true;
                startProcessor = true;
            }
        }

        if (startProcessor)
            _ = ProcessQueueAsync();

        return request.Task;
    }

    private async Task ProcessQueueAsync()
    {
        while (true)
        {
            IRenderRequest request;
            lock (_gate)
            {
                if (!_pending.TryDequeue(out request!, out _))
                {
                    _isProcessing = false;
                    return;
                }
            }

            await request.ExecuteAsync();
        }
    }

    private interface IRenderRequest
    {
        Task ExecuteAsync();
    }

    private sealed class RenderRequest<T>(Func<CancellationToken, Task<T>> renderAsync, CancellationToken cancellationToken) : IRenderRequest
    {
        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<T> Task => _completion.Task;

        public async Task ExecuteAsync()
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _completion.TrySetCanceled(cancellationToken);
                return;
            }

            try
            {
                var result = await renderAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                _completion.TrySetResult(result);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _completion.TrySetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                _completion.TrySetException(ex);
            }
        }
    }
}
