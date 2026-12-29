namespace Antrax.Protocol;

/// <summary>
/// Request/reply view of a channel. Unsolicited snapshot pushes are discarded
/// so a poll still reads the reply to the last request.
/// </summary>
public sealed class ReplyMessageChannel : IMessageChannel
{
    private readonly IMessageChannel _inner;
    private readonly bool _ownsInner;
    private bool _disposed;

    public ReplyMessageChannel(IMessageChannel inner, bool ownsInner = true)
    {
        _inner = inner;
        _ownsInner = ownsInner;
    }

    public string RemoteEndPoint => _inner.RemoteEndPoint;

    public Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
    {
        return SendAsync(message, GameDelivery.ForOutbound(message.Type), cancellationToken);
    }

    public Task SendAsync(ProtocolMessage message, MessageDelivery delivery, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _inner.SendAsync(message, delivery, cancellationToken);
    }

    public async Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        while (true)
        {
            var message = await _inner.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            if (MessageTypes.IsPushedSnapshot(message))
            {
                continue;
            }

            return message;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsInner)
        {
            _inner.Dispose();
        }
    }
}
