using Antrax.Protocol;

namespace Antrax.EndToEndTests;

public sealed class WallFaceShadePathTests
{
    [Fact]
    public async Task LiveMatchKeepsWallSightAndCollisionWhileTheClientShadesFaces()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await ProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive);

        var arena = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.Equal(MessageTypes.Arena, arena.Type);
        Assert.Contains(arena.Players!, player => player.OnMap == true);
        Assert.True(ArenaMap.IsBodyBlocked(-2.5, -1));
        Assert.False(WallSight.HasLineOfSight(-3.8, -1, -1.2, -1));
        Assert.True(WallSight.HasLineOfSight(0, 0, 2, 0));

        var refused = await ada.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Move,
            X = 0,
            Y = 0,
            W = true,
        });
        Assert.Equal("client cannot set position", refused.Error);

        var shader = File.ReadAllText(Path.Combine(FindRepoRoot(), "client", "shaders", "wall_fade.gdshader"));
        Assert.Contains("ALBEDO = face_shade(world_normal);", shader, StringComparison.Ordinal);
        Assert.Contains("side_east_west_color", shader, StringComparison.Ordinal);
        Assert.Contains("side_north_south_color", shader, StringComparison.Ordinal);
        Assert.Contains("ALPHA = fade ? fade_alpha : 1.0;", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("sampler2D", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("albedo_color", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("cutaway", shader, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(FindRepoRoot(), "client", "shaders", "wall_cutaway.gdshader")));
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

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Antrax.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not find the repository root.");
    }
}
