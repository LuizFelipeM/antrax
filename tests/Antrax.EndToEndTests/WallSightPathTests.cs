using Antrax.Protocol;

namespace Antrax.EndToEndTests;

public sealed class WallSightPathTests
{
    [Fact]
    public async Task LiveSnapshotsStillReportBodiesAndBombsBehindWalls()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive);

        var arena = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.Equal(MessageTypes.Arena, arena.Type);
        var self = arena.Players!.Single(player => player.PlayerId == ada.PlayerId);
        var other = arena.Players!.Single(player => player.PlayerId == beau.PlayerId);
        Assert.True(self.OnMap);
        Assert.True(other.OnMap);
        Assert.NotNull(self.X);
        Assert.NotNull(self.Y);
        Assert.NotNull(other.X);
        Assert.NotNull(other.Y);

        var origin = WallSight.Origin(arena, ada.PlayerId, watching: false, watchedPlayerId: null);
        Assert.False(origin.Full);
        Assert.Equal(self.X, origin.X);
        Assert.Equal(self.Y, origin.Y);

        var bomb = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Bomb });
        Assert.Equal(BombStates.Floor, bomb.BombState);
        Assert.NotNull(bomb.X);
        Assert.NotNull(bomb.Y);

        var refused = await ada.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Move,
            X = other.X,
            Y = other.Y,
            W = true,
        });
        Assert.Equal("client cannot set position", refused.Error);
        Assert.True(ArenaMap.IsBodyBlocked(-2.5, -1));
        Assert.False(WallSight.HasLineOfSight(-3.8, -1, -1.2, -1));
    }

    private static async Task WaitForPhaseAsync(ProtocolClient client, string phase)
    {
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        ProtocolMessage last = new();
        while (DateTime.UtcNow < limit)
        {
            last = await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Phase });
            if (last.Phase == phase)
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"phase stayed {last.Phase} instead of {phase}");
    }
}
