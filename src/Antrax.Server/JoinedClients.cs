using System.Collections.Concurrent;
using Antrax.Protocol;

namespace Antrax.Server;

/// <summary>
/// Joined connections that receive tick snapshots.
/// </summary>
internal sealed class JoinedClients
{
    private readonly ConcurrentDictionary<int, IMessageChannel> _channels = new();

    public void Add(int playerId, IMessageChannel channel)
    {
        _channels[playerId] = channel;
    }

    public void Remove(int playerId)
    {
        _channels.TryRemove(playerId, out _);
    }

    public async Task PushMatchSnapshotsAsync(GameSession session, CancellationToken cancellationToken)
    {
        if (!session.MatchInProgress)
        {
            return;
        }

        var arena = SnapshotMessages.Arena(session, push: true);
        var bomb = SnapshotMessages.Bomb(session, push: true);
        foreach (var pair in _channels)
        {
            try
            {
                var delivery = GameDelivery.ForSnapshotPush();
                await pair.Value.SendAsync(arena, delivery, cancellationToken).ConfigureAwait(false);
                await pair.Value.SendAsync(bomb, delivery, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
            {
                // The receive loop notices the drop and removes the player.
            }
        }
    }
}
