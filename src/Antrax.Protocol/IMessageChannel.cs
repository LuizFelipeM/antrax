namespace Antrax.Protocol;

/// <summary>
/// Byte-transport boundary for one protocol connection.
/// Game code sends and receives <see cref="ProtocolMessage"/> values through this
/// interface and does not depend on sockets or packet framing.
/// </summary>
public interface IMessageChannel : IDisposable
{
    /// <summary>
    /// Remote endpoint text for logs. Empty when the transport has no endpoint.
    /// </summary>
    string RemoteEndPoint { get; }

    Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken);

    Task SendAsync(ProtocolMessage message, MessageDelivery delivery, CancellationToken cancellationToken)
    {
        _ = delivery;
        return SendAsync(message, cancellationToken);
    }

    Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Wait until queued outbound bytes have been handed to the transport.
    /// The UDP adapter waits until reliable packets leave the send queue.
    /// </summary>
    Task FlushAsync(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        return Task.CompletedTask;
    }
}
