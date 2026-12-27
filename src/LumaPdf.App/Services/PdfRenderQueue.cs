namespace LumaPdf.Services;

public enum PdfRenderPriority
{
    CurrentPage = 0,
    Prefetch = 1,
    Thumbnail = 2
}

public sealed class PdfRenderQueue
{
    internal static PdfRenderQueue Shared { get; } = new();
    private readonly object _gate = new();
    private readonly PriorityQueue<IRenderRequest, (PdfRenderPriority Priority, long Sequence)> _pending = new();
    private long _sequence;
    private bool _isProcessing;

    public Task<T> EnqueueAsync<T>(
        PdfRenderPriority priority,
        Func<CancellationToken, Task<T>> renderAsync,
        CancellationToken cancellationToken)
        => EnqueueCore(priority, renderAsync, cancellationToken, null);

    internal Task<T> EnqueueOwnedAsync<T>(
        PdfRenderPriority priority,
        Func<CancellationToken, Task<T>> renderAsync,
        CancellationToken cancellationToken) where T : IDisposable
        => EnqueueCore(priority, renderAsync, cancellationToken, static result => result.Dispose());

    private Task<T> EnqueueCore<T>(PdfRenderPriority priority, Func<CancellationToken, Task<T>> renderAsync,
        CancellationToken cancellationToken, Action<T>? discard)
    {
        ArgumentNullException.ThrowIfNull(renderAsync);
        var request = new RenderRequest<T>(renderAsync, cancellationToken, discard);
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
            _ = Task.Run(ProcessQueueAsync);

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

    private sealed class RenderRequest<T> : IRenderRequest
    {
        private readonly TaskCompletionSource<T> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Func<CancellationToken, Task<T>>? _renderAsync;
        private readonly CancellationToken _cancellationToken;
        private readonly Action<T>? _discard;
        private readonly CancellationTokenRegistration _registration;
        // 0 = pending, 1 = started, 2 = canceled while pending.
        private int _state;

        public RenderRequest(Func<CancellationToken, Task<T>> renderAsync, CancellationToken cancellationToken, Action<T>? discard)
        {
            _renderAsync = renderAsync;
            _cancellationToken = cancellationToken;
            _discard = discard;
            _registration = cancellationToken.Register(static state => ((RenderRequest<T>)state!).CancelPending(), this);
            _ = _completion.Task.ContinueWith(static (_, state) => ((CancellationTokenRegistration)state!).Dispose(),
                _registration, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private void CancelPending()
        {
            if (Interlocked.CompareExchange(ref _state, 2, 0) == 0)
            {
                _renderAsync = null;
                _completion.TrySetCanceled(_cancellationToken);
            }
        }

        public Task<T> Task => _completion.Task;

        public async Task ExecuteAsync()
        {
            if (Interlocked.CompareExchange(ref _state, 1, 0) != 0)
                return;

            var renderAsync = _renderAsync!;
            _renderAsync = null;
            _registration.Dispose();

            try
            {
                var result = await renderAsync(_cancellationToken);
                if (_cancellationToken.IsCancellationRequested)
                {
                    _discard?.Invoke(result);
                    _cancellationToken.ThrowIfCancellationRequested();
                }
                _completion.TrySetResult(result);
            }
            catch (OperationCanceledException) when (_cancellationToken.IsCancellationRequested)
            {
                _completion.TrySetCanceled(_cancellationToken);
            }
            catch (Exception ex)
            {
                _completion.TrySetException(ex);
            }
        }
    }
}
