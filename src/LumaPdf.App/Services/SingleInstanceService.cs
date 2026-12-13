using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;

namespace LumaPdf.Services;

public static class SingleInstanceService
{
    private static readonly string PipeName = $"LumaPdf.OpenDocument.v3.{AppFolders.Instance}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}";

    public static async Task<bool> SendOpenRequestAsync(string? filePath, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await client.ConnectAsync(250, cancellationToken);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                byte[] bytes = Encoding.UTF8.GetBytes(filePath ?? string.Empty);
                await client.WriteAsync(bytes, deadline.Token);
                return true;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return false; }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                if (attempt == 9) return false;
                await Task.Delay(100, cancellationToken);
            }
        }

        return false;
    }

    public static async Task ListenAsync(Func<string, Task> openFileAsync, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(cancellationToken);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var filePath = await OpenRequest.ReadAsync(server, timeout.Token);
                await Application.Current.Dispatcher.InvokeAsync(() => openFileAsync(filePath)).Task.Unwrap();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Single-instance pipe failed ({0})", ex.GetType().Name);
                await Task.Delay(100);
            }
        }
    }
}
