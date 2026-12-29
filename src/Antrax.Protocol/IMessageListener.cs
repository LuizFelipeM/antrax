namespace Antrax.Protocol;

/// <summary>
/// Accepts inbound protocol connections. The dedicated server listens through
/// this boundary so the UDP transport can change without changing
/// movement, combat, or the bomb.
/// </summary>
public interface IMessageListener : IDisposable
{
    Task<IMessageChannel> AcceptAsync(CancellationToken cancellationToken);

    void StopListening();
}
