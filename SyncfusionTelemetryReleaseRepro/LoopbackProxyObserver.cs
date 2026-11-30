using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SyncfusionTelemetryReleaseRepro;

/// <summary>
/// Loopback HTTP proxy set as <see cref="WebRequest.DefaultWebProxy"/> to observe outbound HTTP/HTTPS
/// connection attempts made by <c>Syncfusion.Telemetry</c> without forwarding any data over the network.
/// </summary>
public sealed class LoopbackProxyObserver : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentQueue<string> _observedRequests = new();

    public LoopbackProxyObserver()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;

        WebRequest.DefaultWebProxy = new WebProxy($"http://127.0.0.1:{Port}", BypassOnLocal: false);
        _ = Task.Run(() => AcceptLoopAsync(_cts.Token));
    }

    public int Port { get; }

    public IReadOnlyCollection<string> ObservedRequests => _observedRequests.ToArray();

    public event Action<string>? RequestObserved;

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            _ = Task.Run(() => HandleClientAsync(client), CancellationToken.None);
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
                var requestLine = await reader.ReadLineAsync().ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(requestLine))
                {
                    _observedRequests.Enqueue(requestLine);
                    RequestObserved?.Invoke(requestLine);
                }

                // Refuse the tunnel so no telemetry data leaves the machine.
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(response, 0, response.Length).ConfigureAwait(false);
            }
            catch
            {
                // Ignore client disconnects during shutdown.
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
    }
}
