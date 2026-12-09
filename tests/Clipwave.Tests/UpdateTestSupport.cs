using System.Net;
using System.Net.Sockets;

namespace Clipwave.Tests;

/// <summary>Loopback HttpListener server for update/download tests.</summary>
public sealed class TestHttpServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Func<HttpListenerContext, Task> _handler;

    public TestHttpServer(Func<HttpListenerContext, Task> handler)
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            BaseUrl = $"http://127.0.0.1:{port}";
        }

        _handler = handler;
        _listener.Prefixes.Add(BaseUrl + "/");
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    public string BaseUrl { get; }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await _handler(context);
                }
                catch
                {
                    try
                    {
                        context.Response.Abort();
                    }
                    catch
                    {
                        // client already gone
                    }
                }
            });
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            if (_listener.IsListening)
            {
                _listener.Stop();
            }

            _listener.Close();
        }
        catch
        {
            // already closed
        }

        _cts.Dispose();
    }
}

/// <summary>Synchronous <see cref="IProgress{T}"/> so assertions see every report immediately.</summary>
public sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
