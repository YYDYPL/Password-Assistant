using System.IO.Pipes;

namespace PasswordAssistant.App.Services;

public sealed class SingleInstanceManager : IDisposable
{
    private const string PipeName = "PasswordAssistant.SingleInstance.Pipe.v1";
    private readonly Mutex _mutex;
    private CancellationTokenSource? _serverCancellation;

    public SingleInstanceManager()
    {
        _mutex = new Mutex(true, "Local\\PasswordAssistant.SingleInstance.v1", out var createdNew);
        IsFirstInstance = createdNew;
    }

    public bool IsFirstInstance { get; }
    public event EventHandler? ActivationRequested;

    public async Task SignalFirstInstanceAsync()
    {
        using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
        await client.ConnectAsync(1200);
        await using var writer = new StreamWriter(client) { AutoFlush = true };
        await writer.WriteLineAsync("activate");
    }

    public void StartListening()
    {
        if (!IsFirstInstance)
        {
            return;
        }

        _serverCancellation = new CancellationTokenSource();
        _ = ListenAsync(_serverCancellation.Token);
    }

    public void Dispose()
    {
        _serverCancellation?.Cancel();
        _serverCancellation?.Dispose();
        if (IsFirstInstance)
        {
            _mutex.ReleaseMutex();
        }
        _mutex.Dispose();
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(cancellationToken);
                using var reader = new StreamReader(server);
                if (await reader.ReadLineAsync(cancellationToken) == "activate")
                {
                    ActivationRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (IOException)
            {
            }
        }
    }
}
