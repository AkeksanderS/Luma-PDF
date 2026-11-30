using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Windows;

namespace LumaPdf.Services;

public static class SingleInstanceService
{
    private const string PipeName = "LumaPdf.OpenDocument.v1";

    public static async Task<bool> SendOpenRequestAsync(string? filePath, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
                await client.ConnectAsync(250, cancellationToken);
                await using var writer = new StreamWriter(client, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), leaveOpen: false);
                await writer.WriteAsync(filePath ?? string.Empty);
                return true;
            }
            catch (TimeoutException) when (attempt < 9)
            {
                await Task.Delay(100, cancellationToken);
            }
            catch (IOException) when (attempt < 9)
            {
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
                    PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(cancellationToken);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var filePath = await reader.ReadToEndAsync(cancellationToken);
                await Application.Current.Dispatcher.InvokeAsync(() => openFileAsync(filePath)).Task.Unwrap();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Single-instance pipe failed ({0}): {1}", ex.GetType().Name, ex.Message);
            }
        }
    }
}
