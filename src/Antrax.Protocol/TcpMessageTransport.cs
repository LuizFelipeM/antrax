using System.Net;
using System.Net.Sockets;

namespace Antrax.Protocol;

/// <summary>
/// Current TCP newline-JSON transport. Game code talks to
/// <see cref="IMessageChannel"/> and <see cref="IMessageListener"/>, not to this type.
/// </summary>
public static class TcpMessageTransport
{
    public static async Task<IMessageChannel> ConnectAsync(
        string host,
        int port,
        CancellationToken cancellationToken,
        bool includePushedSnapshots = false)
    {
        var inner = await LineChannel.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
        return includePushedSnapshots ? inner : new ReplyMessageChannel(inner);
    }

    public static IMessageListener Listen(IPAddress bindAddress, int port)
    {
        return new TcpMessageListener(bindAddress, port);
    }

    private sealed class TcpMessageListener : IMessageListener
    {
        private readonly TcpListener _listener;
        private bool _disposed;

        public TcpMessageListener(IPAddress bindAddress, int port)
        {
            _listener = new TcpListener(bindAddress, port);
            _listener.Start();
        }

        public async Task<IMessageChannel> AcceptAsync(CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            client.NoDelay = true;
            return new LineChannel(client);
        }

        public void StopListening()
        {
            _listener.Stop();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _listener.Stop();
        }
    }
}
