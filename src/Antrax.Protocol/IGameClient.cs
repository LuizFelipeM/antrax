namespace Antrax.Protocol;

/// <summary>
/// Game-facing client boundary. Callers join, send intent, and read snapshots.
/// They do not open sockets or depend on newline JSON.
/// </summary>
public interface IGameClient : IDisposable
{
    string RemoteEndPoint { get; }

    int PlayerId { get; }

    bool IsConnected { get; }

    SnapshotBuffer Snapshots { get; }

    Task ConnectAsync(string host, int port, CancellationToken cancellationToken);


    Task<JoinResult> JoinAsync(string name, string? joinCode, CancellationToken cancellationToken, string? reconnectToken = null);

    /// <summary>
    /// Sends one intent or query and waits for its reply. Snapshot pushes are
    /// stored on <see cref="Snapshots"/> and are not treated as that reply.
    /// </summary>
    Task<ProtocolMessage> RequestAsync(ProtocolMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Sends intent without waiting for a snapshot. Move and aim are tagged
    /// unreliable ordered on the UDP adapter.
    /// </summary>
    Task SendIntentAsync(ProtocolMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Test-adapter send. Harness clients pair this with <see cref="ReceiveAsync"/>.
    /// </summary>
    Task SendAsync(ProtocolMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Test-adapter receive of the next non-push reply.
    /// </summary>
    Task<ProtocolMessage> ReceiveAsync(CancellationToken cancellationToken);

    bool TryDequeueError(out ProtocolMessage refusal);
}
