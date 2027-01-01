using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.Client;

/// <summary>
/// Opens the live UDP RPC client. A saved fingerprint is checked before Join.
/// Loopback may pin the fingerprint from the local server start.
/// </summary>
internal static class LiveGameClient
{
    public static async Task<IGameClient> OpenAsync(string host, int port, CancellationToken cancellationToken)
    {
        var fingerprint = RpcFingerprintPin.ResolveExpected(host, port, typed: null);
        var client = new UdpGameClient(fingerprint) { QueueReplies = true };
        try
        {
            await client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            RpcFingerprintPin.RememberHandshake(host, port, client.ServerFingerprint, client.ServerBuildId);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public static async Task<ProtocolMessage> ExchangeAsync(
        IGameClient channel,
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        if (message.Type is MessageTypes.Move or MessageTypes.Aim)
        {
            await channel.SendIntentAsync(message, cancellationToken).ConfigureAwait(false);
            if (HasLocalOrImmediateRefusal(message))
            {
                return await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
            }

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(TimeSpan.FromMilliseconds(250));
            try
            {
                var reply = await channel.ReceiveAsync(wait.Token).ConfigureAwait(false);
                if (reply.Type == MessageTypes.Error)
                {
                    return reply;
                }

                if (reply.Type == MessageTypes.Arena)
                {
                    return reply;
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }

            return await channel.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena }, cancellationToken)
                .ConfigureAwait(false);
        }

        await channel.SendAsync(message, cancellationToken).ConfigureAwait(false);
        return await channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool HasLocalOrImmediateRefusal(ProtocolMessage message)
    {
        return message.X is not null
            || message.Y is not null
            || message.PlayerId is not null
            || message.JoinCode is not null
            || message.Health is not null
            || message.Projectiles is not null
            || message.BombState is not null
            || message.Slot is not null;
    }
}
