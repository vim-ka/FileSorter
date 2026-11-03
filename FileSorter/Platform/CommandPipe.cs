using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace FileSorter.Platform;

/// <summary>
/// Hands a later launch's command line (e.g. <c>--drop</c> from "Send to") to the running copy over a
/// named pipe only the same user can open. One message per connection: the arguments as JSON.
/// </summary>
public static class CommandPipe
{
    private static readonly string PipeName =
        $"FileSorter.Commands.{WindowsIdentity.GetCurrent().User?.Value}.{Process.GetCurrentProcess().SessionId}";

    private static CancellationTokenSource? _cts;

    /// <summary>Starts listening (first instance); <paramref name="onCommand"/> runs on a background thread.</summary>
    public static void Listen(Action<string[]> onCommand)
    {
        var cts = _cts = new CancellationTokenSource();
        var ct = cts.Token;
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(ct);
                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var text = await reader.ReadToEndAsync(ct);
                    if (JsonSerializer.Deserialize<string[]>(text) is { } args)
                        onCommand(args);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception)
                {
                    // A broken message or connection: keep listening
                    try { await Task.Delay(100, ct); } catch (OperationCanceledException) { return; }
                }
            }
        }, ct);
    }

    /// <summary>Sends the arguments to the running copy; false if it could not be reached in time.</summary>
    public static bool TrySend(string[] args, TimeSpan timeout)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect((int)timeout.TotalMilliseconds);
            client.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(args)));
            client.Flush();
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static void Stop()
    {
        _cts?.Cancel();
        _cts = null;
    }
}
