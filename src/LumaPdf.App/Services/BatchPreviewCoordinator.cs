namespace LumaPdf.Services;

// Calls are made on the owning UI context; completed renders resume on that context.
internal sealed class BatchPreviewCoordinator<T> : IDisposable
{
    private readonly Func<BatchCommand[], CancellationToken, Task<T>> _render;
    private readonly Action<T> _success;
    private readonly Action<Exception> _error;
    private CancellationTokenSource? _cancellation;
    private long _generation;
    private bool _closed;

    internal BatchPreviewCoordinator(Func<BatchCommand[], CancellationToken, Task<T>> render, Action<T> success, Action<Exception> error)
        => (_render, _success, _error) = (render, success, error);

    internal void Invalidate()
    {
        if (_closed) return;
        _generation++;
        _cancellation?.Cancel();
        _cancellation = null;
    }

    internal async Task RenderAsync(IEnumerable<BatchCommand> commands)
    {
        if (_closed) return;
        Invalidate();
        var generation = _generation;
        var cancellation = new CancellationTokenSource();
        _cancellation = cancellation;
        var copy = commands.ToArray();
        try
        {
            var result = await _render(copy, cancellation.Token);
            if (!_closed && generation == _generation) _success(result);
        }
        catch (Exception ex)
        {
            if (!_closed && generation == _generation && !cancellation.IsCancellationRequested) _error(ex);
        }
        finally
        {
            if (ReferenceEquals(_cancellation, cancellation)) _cancellation = null;
            cancellation.Dispose();
        }
    }

    public void Dispose()
    {
        if (_closed) return;
        Invalidate();
        _closed = true;
    }
}
