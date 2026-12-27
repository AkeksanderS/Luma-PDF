using LumaPdf.Services;
using Xunit;

namespace LumaPdf.Tests;

public sealed class BatchPreviewCoordinatorTests
{
    [Fact]
    public async Task NewerResultWinsAndCommandsAreCopied()
    {
        var pending = new List<TaskCompletionSource<int>>();
        var received = new List<BatchCommand[]>();
        var results = new List<int>();
        using var coordinator = new BatchPreviewCoordinator<int>((commands, _) =>
        {
            received.Add(commands);
            var completion = new TaskCompletionSource<int>(); pending.Add(completion); return completion.Task;
        }, results.Add, _ => Assert.Fail("Unexpected error"));
        var command = new ShapeCommand(ShapeKind.Rectangle, 0.1, 0.1, 20, 20, PdfTextColor.Red);
        var commands = new List<BatchCommand> { command };
        var old = coordinator.RenderAsync(commands);
        commands.Clear();
        var current = coordinator.RenderAsync(commands);
        pending[1].SetResult(2); await current;
        pending[0].SetResult(1); await old;
        Assert.Equal(new[] { 2 }, results);
        Assert.Equal(command, Assert.Single(received[0]));
        Assert.Empty(received[1]);
    }

    [Fact]
    public async Task InvalidationAndCloseSuppressErrorsAndResults()
    {
        var pending = new List<TaskCompletionSource<int>>();
        var errors = new List<Exception>(); var results = new List<int>();
        var coordinator = new BatchPreviewCoordinator<int>((_, _) =>
        {
            var completion = new TaskCompletionSource<int>(); pending.Add(completion); return completion.Task;
        }, results.Add, errors.Add);
        var old = coordinator.RenderAsync([]);
        coordinator.Invalidate();
        pending[0].SetException(new InvalidOperationException("old")); await old;
        var failing = coordinator.RenderAsync([]);
        pending[1].SetException(new InvalidOperationException("current")); await failing;
        var closing = coordinator.RenderAsync([]);
        coordinator.Dispose();
        pending[2].SetResult(3); await closing;
        Assert.Empty(results);
        Assert.Equal("current", Assert.Single(errors).Message);
    }
}
