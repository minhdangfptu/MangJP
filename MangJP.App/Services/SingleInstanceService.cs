using System.IO;
using System.IO.Pipes;

namespace MangJP.App.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\MangJP_SingleInstance_Mutex";
    private const string PipeName = "MangJP_SingleInstance_Pipe";

    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _cts = new();

    public bool IsPrimaryInstance { get; }

    public SingleInstanceService()
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        IsPrimaryInstance = createdNew;
    }

    public void StartListening(Action onSecondInstanceActivated)
    {
        if (!IsPrimaryInstance) return;

        Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(_cts.Token);
                    using var reader = new StreamReader(server);
                    string? msg = await reader.ReadLineAsync(_cts.Token);
                    if (msg == "SHOW")
                        onSecondInstanceActivated();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(250, _cts.Token);
                }
            }
        }, _cts.Token);
    }

    public static void SignalPrimaryInstance()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(1000);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("SHOW");
        }
        catch
        {
            // Ignore
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (IsPrimaryInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { }
        }
        _mutex.Dispose();
    }
}
