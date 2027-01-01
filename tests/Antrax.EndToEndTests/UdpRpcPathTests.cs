using System.Net;
using System.Net.Sockets;
using System.Text;
using Antrax.Protocol;
using Antrax.Rpc;
using LiteNetLib;

namespace Antrax.EndToEndTests;

public sealed class UdpRpcPathTests
{
    [Fact]
    public async Task UdpJoinPingMoveAndSnapshotPushWork()
    {
        await using var server = await TestServer.StartAsync();
        Assert.False(string.IsNullOrWhiteSpace(server.Fingerprint));
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        Assert.True(ada.PlayerId > 0);
        Assert.NotEqual(ada.PlayerId, beau.PlayerId);

        var pong = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "udp-ping" });
        Assert.Equal(MessageTypes.Pong, pong.Type);
        Assert.Equal("udp-ping", pong.Id);

        var refused = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Move, X = 1, Y = 2, W = true });
        Assert.Equal("client cannot set position", refused.Error);

        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(8));
        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Aim, AimX = 1, AimY = 0 });

        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(8);
        while (DateTime.UtcNow < limit)
        {
            if (ada.Snapshots.LatestArena is { Push: true, Phase: MatchPhases.RoundLive }
                && ada.Snapshots.LatestBomb is { Push: true, BombState: BombStates.Floor })
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.Equal(true, ada.Snapshots.LatestArena?.Push);
        Assert.NotNull(ada.Snapshots.LatestArena?.Tick);
        Assert.Equal(BombStates.Floor, ada.Snapshots.LatestBomb?.BombState);
        var arena = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.Equal(MessageTypes.Arena, arena.Type);
    }

    [Fact]
    public async Task StandingBrakkKeepsPositionWhileAimChanges()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.MatchStart, TimeSpan.FromSeconds(8));
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "brakk" });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(8));

        var before = await PlayerOfAsync(ada, ada.PlayerId);
        Assert.Equal("brakk", before.Character);
        Assert.NotNull(before.X);
        Assert.NotNull(before.Y);

        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Aim, AimX = before.X + 3, AimY = before.Y });
        var aimedRight = await WaitForAimAsync(ada, ada.PlayerId, before.X.Value + 3, before.Y.Value);
        Assert.Equal(before.X, aimedRight.X);
        Assert.Equal(before.Y, aimedRight.Y);

        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Aim, AimX = before.X - 3, AimY = before.Y + 2 });
        var aimedLeft = await WaitForAimAsync(ada, ada.PlayerId, before.X.Value - 3, before.Y.Value + 2);
        Assert.Equal(before.X, aimedLeft.X);
        Assert.Equal(before.Y, aimedLeft.Y);
        Assert.Equal("brakk", aimedLeft.Character);
    }

    [Fact]
    public async Task UdpJoinCodeAuthFingerprintAndVersionStayDistinct()
    {
        await using var locked = await TestServer.StartAsync(joinCode: "abcdefgh");
        var missing = await UdpProtocolClient.TryJoinAsync(locked.Port, locked.Fingerprint, "ada");
        Assert.Equal("invalid join code", missing.Error);
        var wrong = await UdpProtocolClient.TryJoinAsync(locked.Port, locked.Fingerprint, "ada", "wrongcode");
        Assert.Equal("invalid join code", wrong.Error);
        var mismatch = await UdpProtocolClient.TryJoinAsync(locked.Port, new string('a', 64), "ada", "abcdefgh");
        Assert.Equal(RpcAuthReasons.FingerprintMismatch, mismatch.Error);
        Assert.DoesNotContain("abcdefgh", locked.Log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN_ACK", locked.Log.ToString(), StringComparison.Ordinal);
        await using var accepted = await UdpProtocolClient.JoinAsync(locked.Port, locked.Fingerprint, "ada", "abcdefgh");
        Assert.True(accepted.PlayerId > 0);

        var pingCode = await accepted.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ping, Id = "code", JoinCode = "abcdefgh" });
        Assert.Equal("joinCode is only allowed on join", pingCode.Error);

        await using var versioned = await TestServer.StartAsync();
        var version = await UdpProtocolClient.TryConnectAsync(versioned.Port, versioned.Fingerprint, version: 99);
        Assert.Equal(RpcAuthReasons.UnsupportedProtocolVersion, version);
        await using var current = await UdpProtocolClient.JoinAsync(versioned.Port, versioned.Fingerprint, "beau");
        Assert.True(current.PlayerId > 0);
    }

    [Fact]
    public async Task DroppedUnreliableSnapshotDoesNotStallAReliableAttack()
    {
        await using var server = await TestServer.StartAsync(dropNextUdpSnapshot: true);
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.MatchStart, TimeSpan.FromSeconds(8));
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "vexa" });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(8));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var attack = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Attack, AimX = 1, AimY = 0 }, timeout.Token);
        Assert.True(attack.Type is MessageTypes.Combat or MessageTypes.Error);

        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        while (DateTime.UtcNow < limit && ada.Snapshots.LatestArena is not { Push: true })
        {
            await Task.Delay(20);
        }

        Assert.Equal(true, ada.Snapshots.LatestArena?.Push);
        Assert.NotNull(ada.Snapshots.LatestArena?.Tick);
    }

    [Fact]
    public async Task LiveMoveAndAttackRaiseAttackCountWhileLocalPoseHoldsBetweenTicks()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.MatchStart, TimeSpan.FromSeconds(8));
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "brakk" });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "oryn" });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(8));

        var start = await PlayerOfAsync(ada, ada.PlayerId);
        var startX = start.X ?? 0;
        var startY = start.Y ?? 0;
        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
        await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Attack, AimX = 1, AimY = 0 });

        SessionPlayer? moved = null;
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(4);
        while (DateTime.UtcNow < limit)
        {
            await ada.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move, W = true });
            var current = await PlayerOfAsync(ada, ada.PlayerId);
            var dx = (current.X ?? 0) - startX;
            var dy = (current.Y ?? 0) - startY;
            if ((current.AttackCount ?? 0) > 0 && ((dx * dx) + (dy * dy)) > 0.04)
            {
                moved = current;
                break;
            }

            await Task.Delay(20);
        }

        Assert.NotNull(moved);
        Assert.True((moved.AttackCount ?? 0) > 0);

        var now = DateTime.UtcNow;
        var first = ada.Snapshots.Sample(now, TimeSpan.FromMilliseconds(20), ada.PlayerId);
        var second = ada.Snapshots.Sample(now.AddMilliseconds(8), TimeSpan.FromMilliseconds(20), ada.PlayerId);
        Assert.True(first.Players.ContainsKey(ada.PlayerId));
        Assert.Equal(first.Players[ada.PlayerId].X, second.Players[ada.PlayerId].X);
        Assert.Equal(first.Players[ada.PlayerId].Y, second.Players[ada.PlayerId].Y);
        Assert.Equal(ada.Snapshots.LatestArena?.Players?.Single(player => player.PlayerId == ada.PlayerId).X, first.Players[ada.PlayerId].X);
    }

    [Fact]
    public async Task FirstHandshakeFingerprintIsAcceptedAndALaterChangeIsRefused()
    {
        await using var first = await TestServer.StartAsync(joinCode: "abcdefgh");
        var tofuClient = Assert.IsType<UdpGameClient>(
            await UdpGameClient.OpenAsync("127.0.0.1", first.Port, fingerprint: null, CancellationToken.None));
        using (tofuClient)
        {
            Assert.Equal(first.Fingerprint, tofuClient.ServerFingerprint);
            var joined = await tofuClient.JoinAsync("ada", "abcdefgh", CancellationToken.None);
            Assert.True(joined.Ok);
        }

        await using var pinned = await UdpProtocolClient.JoinAsync(first.Port, first.Fingerprint, "beau", "abcdefgh");
        Assert.True(pinned.PlayerId > 0);

        await using var restarted = await TestServer.StartAsync(joinCode: "abcdefgh");
        var changed = await UdpProtocolClient.TryJoinAsync(restarted.Port, first.Fingerprint, "cam", "abcdefgh");
        Assert.Equal(RpcAuthReasons.FingerprintMismatch, changed.Error);
        Assert.DoesNotContain("abcdefgh", restarted.Log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN_ACK", restarted.Log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RestartWithTheSavedIdentityKeepsTheFingerprintAndJoin()
    {
        var identityPath = Path.Combine(Path.GetTempPath(), "antrax-e2e-restart-identity-" + Guid.NewGuid().ToString("N"));
        string fingerprint;
        int port;
        await using (var first = await TestServer.StartAsync(joinCode: "abcdefgh", identityPath: identityPath))
        {
            fingerprint = first.Fingerprint;
            port = first.Port;
            await using var joined = await UdpProtocolClient.JoinAsync(first.Port, first.Fingerprint, "ada", "abcdefgh");
            Assert.True(joined.PlayerId > 0);
        }

        await using var restarted = await TestServer.StartAsync(joinCode: "abcdefgh", port: port, identityPath: identityPath);
        Assert.Equal(fingerprint, restarted.Fingerprint);
        await using var again = await UdpProtocolClient.JoinAsync(restarted.Port, fingerprint, "beau", "abcdefgh");
        Assert.True(again.PlayerId > 0);

        var otherIdentity = Path.Combine(Path.GetTempPath(), "antrax-e2e-changed-identity-" + Guid.NewGuid().ToString("N"));
        await restarted.DisposeAsync();
        await using var replaced = await TestServer.StartAsync(joinCode: "abcdefgh", port: port, identityPath: otherIdentity);
        Assert.NotEqual(fingerprint, replaced.Fingerprint);
        var refused = await UdpProtocolClient.TryJoinAsync(replaced.Port, fingerprint, "cam", "abcdefgh");
        Assert.Equal(RpcAuthReasons.FingerprintMismatch, refused.Error);
        Assert.DoesNotContain("abcdefgh", replaced.Log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN_ACK", replaced.Log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MatchingBuildIdStillRefusesAChangedFingerprint()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-e2e-same-build-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, Path.Combine(directory, "missing-server.log"));

            await using var first = await TestServer.StartAsync(joinCode: "abcdefgh");
            var expected = RpcFingerprintPin.ResolveExpected("127.0.0.1", first.Port, typed: null);
            Assert.Null(expected);
            await using (var joined = await UdpProtocolClient.ConnectSavedAsync(first.Port, expected, "ada", "abcdefgh"))
            {
                Assert.True(joined.PlayerId > 0);
            }

            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", first.Port, out var saved));
            Assert.Equal(first.Fingerprint, saved);

            await first.DisposeAsync();
            await using var replaced = await TestServer.StartAsync(joinCode: "abcdefgh", port: first.Port);
            Assert.NotEqual(first.Fingerprint, replaced.Fingerprint);
            var pin = RpcFingerprintPin.ResolveExpected("127.0.0.1", replaced.Port, typed: null);
            Assert.Equal(first.Fingerprint, pin);
            var refused = await UdpProtocolClient.TryConnectSavedAsync(replaced.Port, pin, "beau", "abcdefgh");
            Assert.Equal(RpcAuthReasons.FingerprintMismatch, refused);
            Assert.DoesNotContain("abcdefgh", replaced.Log.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("JOIN_ACK", replaced.Log.ToString(), StringComparison.Ordinal);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", replaced.Port, out var kept));
            Assert.Equal(first.Fingerprint, kept);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task LegacySavedFingerprintWithoutABuildIdIsClearedAndPinnedAgain()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-e2e-legacy-fingerprint-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, Path.Combine(directory, "missing-server.log"));

            await using var server = await TestServer.StartAsync(joinCode: "abcdefgh");
            using var stale = RpcServerIdentity.Create();
            Assert.NotEqual(stale.FingerprintHex, server.Fingerprint);
            File.WriteAllText(
                Path.Combine(directory, "server-fingerprints.json"),
                $"{{\"127.0.0.1:{server.Port}\":\"{stale.FingerprintHex}\"}}");
            var pin = RpcFingerprintPin.ResolveExpected("127.0.0.1", server.Port, typed: null);
            Assert.Equal(stale.FingerprintHex, pin);
            await using (var joined = await UdpProtocolClient.ConnectSavedAsync(server.Port, pin, "ada", "abcdefgh"))
            {
                Assert.True(joined.PlayerId > 0);
            }

            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", server.Port, out var saved, out var version));
            Assert.Equal(server.Fingerprint, saved);
            Assert.Equal(RpcBuildId.Current, version);
            Assert.Contains("JOIN_ACK", server.Log.ToString(), StringComparison.Ordinal);

            await server.DisposeAsync();
            await using var replaced = await TestServer.StartAsync(joinCode: "abcdefgh", port: server.Port);
            Assert.NotEqual(server.Fingerprint, replaced.Fingerprint);
            var nextPin = RpcFingerprintPin.ResolveExpected("127.0.0.1", replaced.Port, typed: null);
            Assert.Equal(server.Fingerprint, nextPin);
            var refused = await UdpProtocolClient.TryConnectSavedAsync(replaced.Port, nextPin, "beau", "abcdefgh");
            Assert.Equal(RpcAuthReasons.FingerprintMismatch, refused);
            Assert.DoesNotContain("abcdefgh", replaced.Log.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain("JOIN_ACK", replaced.Log.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task BuildIdMismatchClearsTheSavedFingerprintAndPinsAgain()
    {
        var previousDir = Environment.GetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable);
        var previousPin = Environment.GetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable);
        var previousLog = Environment.GetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable);
        var directory = Path.Combine(Path.GetTempPath(), "antrax-e2e-build-mismatch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, directory);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, null);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, Path.Combine(directory, "missing-server.log"));

            await using var first = await TestServer.StartAsync(joinCode: "abcdefgh");
            await using (var joined = await UdpProtocolClient.ConnectSavedAsync(first.Port, RpcFingerprintPin.ResolveExpected("127.0.0.1", first.Port, typed: null), "ada", "abcdefgh"))
            {
                Assert.True(joined.PlayerId > 0);
            }

            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", first.Port, out var saved));
            Assert.Equal(first.Fingerprint, saved);

            await first.DisposeAsync();
            await using var newer = await TestServer.StartAsync(joinCode: "abcdefgh", port: first.Port, buildId: "next-build");
            Assert.NotEqual(first.Fingerprint, newer.Fingerprint);
            var pin = RpcFingerprintPin.ResolveExpected("127.0.0.1", newer.Port, typed: null);
            Assert.Equal(first.Fingerprint, pin);
            await using var rejoined = await UdpProtocolClient.ConnectSavedAsync(newer.Port, pin, "beau", "abcdefgh");
            Assert.True(rejoined.PlayerId > 0);
            Assert.True(RpcFingerprintStore.TryRead("127.0.0.1", newer.Port, out var updated));
            Assert.Equal(newer.Fingerprint, updated);
            Assert.Contains("JOIN_ACK", newer.Log.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(RpcFingerprintStore.DirectoryVariable, previousDir);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.EnvironmentVariable, previousPin);
            Environment.SetEnvironmentVariable(RpcFingerprintPin.ServerLogVariable, previousLog);
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task FiledEdgeAddsBasicAttackDamageToRmbSteadyShot()
    {
        await using var server = await TestServer.StartAsync(clockScale: 8);
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.MatchStart, TimeSpan.FromSeconds(8));

        var sides = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Sides });
        var adaSide = sides.Players!.Single(player => player.PlayerId == ada.PlayerId).Side;
        var oryn = adaSide == LobbySides.Conquer ? ada : beau;
        var other = oryn == ada ? beau : ada;
        await oryn.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "oryn" });
        await other.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "vexa" });
        var bought = await oryn.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Purchases,
            Purchase = PurchaseActions.Buy,
            Item = "filed-edge",
        });
        Assert.Equal(MessageTypes.Purchases, bought.Type);

        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(12));
        await WalkTogetherAsync(oryn, other);
        var before = await HealthOfAsync(oryn, other.PlayerId);
        var target = await PlayerOfAsync(oryn, other.PlayerId);
        var shot = await oryn.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Skill,
            Slot = "rmb",
            AimX = target.X,
            AimY = target.Y,
        });
        Assert.True(shot.Type is MessageTypes.Combat or MessageTypes.Arena, shot.Error);

        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        var after = before;
        while (DateTime.UtcNow < limit)
        {
            after = await HealthOfAsync(oryn, other.PlayerId);
            if (after < before)
            {
                break;
            }

            await Task.Delay(40);
        }

        Assert.Equal(30, before - after);
    }

    [Fact]
    public async Task BrakkLmbStaysImmediateAndBloodSwordKeepsItsCast()
    {
        await using var server = await TestServer.StartAsync();
        await using var ada = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        await using var beau = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "beau");
        await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await beau.RequestAsync(new ProtocolMessage { Type = MessageTypes.Ready });
        await WaitForPhaseAsync(ada, MatchPhases.MatchStart, TimeSpan.FromSeconds(8));

        var sides = await ada.RequestAsync(new ProtocolMessage { Type = MessageTypes.Sides });
        var adaSide = sides.Players!.Single(player => player.PlayerId == ada.PlayerId).Side;
        var brakk = adaSide == LobbySides.Conquer ? ada : beau;
        var other = brakk == ada ? beau : ada;
        await brakk.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "brakk" });
        await other.RequestAsync(new ProtocolMessage { Type = MessageTypes.Character, Character = "vexa" });
        await WaitForPhaseAsync(ada, MatchPhases.RoundLive, TimeSpan.FromSeconds(12));

        var before = await PlayerOfAsync(brakk, brakk.PlayerId);
        var target = await PlayerOfAsync(brakk, other.PlayerId);
        var swing = await brakk.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Attack,
            AimX = target.X,
            AimY = target.Y,
        });
        Assert.True(swing.Type is MessageTypes.Combat or MessageTypes.Arena, swing.Error);

        SessionPlayer? afterSwing = null;
        var swingLimit = DateTime.UtcNow + TimeSpan.FromSeconds(1);
        while (DateTime.UtcNow < swingLimit)
        {
            afterSwing = await PlayerOfAsync(brakk, brakk.PlayerId);
            if ((afterSwing.AttackCount ?? 0) > (before.AttackCount ?? 0))
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.True((afterSwing?.AttackCount ?? 0) > (before.AttackCount ?? 0));
        var afterLmb = await brakk.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        Assert.DoesNotContain(afterLmb.Projectiles ?? [], bolt => bolt.OwnerId == brakk.PlayerId);

        var thrownAt = DateTime.UtcNow;
        var thrown = await brakk.RequestAsync(new ProtocolMessage
        {
            Type = MessageTypes.Skill,
            Slot = "rmb",
            AimX = target.X,
            AimY = target.Y,
        });
        Assert.True(thrown.Type is MessageTypes.Combat or MessageTypes.Arena, thrown.Error);

        ProtocolMessage? flying = null;
        var castLimit = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (DateTime.UtcNow < castLimit)
        {
            flying = await brakk.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
            if ((flying.Projectiles ?? []).Any(bolt => bolt.OwnerId == brakk.PlayerId))
            {
                break;
            }

            await Task.Delay(20);
        }

        Assert.Contains(flying?.Projectiles ?? [], bolt => bolt.OwnerId == brakk.PlayerId);
        Assert.True(DateTime.UtcNow - thrownAt >= TimeSpan.FromSeconds(0.35), "Blood Sword appeared before its listed cast");
        Assert.Equal(0.5, Skills.For("brakk", "rmb").CastSeconds);
        Assert.Equal(0.1, Skills.For("brakk", "q").CastSeconds);
    }

    [Fact]
    public async Task TruncatedHelloDoesNotStopALaterUdpJoin()
    {
        await using var server = await TestServer.StartAsync();
        await SendTruncatedHelloAsync(server.Port);
        await using var client = await UdpProtocolClient.JoinAsync(server.Port, server.Fingerprint, "ada");
        Assert.True(client.PlayerId > 0);
    }

    [Fact]
    public async Task CapturedJoinDatagramsDoNotContainTheJoinCodeOrName()
    {
        await using var server = await TestServer.StartAsync(joinCode: "throwaway");
        var capture = new List<byte[]>();
        using var proxy = UdpCaptureProxy.Start(server.Port, capture);
        await using var client = await UdpProtocolClient.JoinAsync(proxy.Port, server.Fingerprint, "ciphername01", "throwaway");
        Assert.True(client.PlayerId > 0);
        await Task.Delay(100);
        var blob = capture.SelectMany(packet => packet).ToArray();
        Assert.DoesNotContain("throwaway", Encoding.UTF8.GetString(blob), StringComparison.Ordinal);
        Assert.DoesNotContain("throwaway", Encoding.Unicode.GetString(blob), StringComparison.Ordinal);
        Assert.DoesNotContain("joinCode", Encoding.UTF8.GetString(blob), StringComparison.Ordinal);
        Assert.DoesNotContain("ciphername01", Encoding.UTF8.GetString(blob), StringComparison.Ordinal);
        Assert.DoesNotContain("throwaway", server.Log.ToString(), StringComparison.Ordinal);
    }

    private static async Task SendTruncatedHelloAsync(int port)
    {
        var events = new EventBasedNetListener();
        var manager = new NetManager(events)
        {
            IPv6Enabled = false,
            ChannelsCount = 3,
        };
        Assert.True(manager.Start());
        var connected = new TaskCompletionSource<NetPeer>(TaskCreationOptions.RunContinuationsAsynchronously);
        events.PeerConnectedEvent += peer => connected.TrySetResult(peer);
        using var pollCts = new CancellationTokenSource();
        var poll = Task.Run(() =>
        {
            while (!pollCts.IsCancellationRequested && manager.IsRunning)
            {
                manager.PollEvents();
                Thread.Sleep(10);
            }
        });
        try
        {
            manager.Connect(new IPEndPoint(IPAddress.Loopback, port), "");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var peer = await connected.Task.WaitAsync(timeout.Token);
            var truncated = new byte[RpcProtocol.PrefixSize];
            "ANRX"u8.CopyTo(truncated);
            truncated[4] = 1;
            truncated[6] = (byte)RpcPacketKind.ClientHello;
            peer.Send(truncated, 0, DeliveryMethod.ReliableOrdered);
            await Task.Delay(100);
        }
        finally
        {
            pollCts.Cancel();
            manager.Stop();
            try
            {
                await poll.WaitAsync(TimeSpan.FromSeconds(1));
            }
            catch (Exception)
            {
            }
        }
    }

    private static async Task WalkTogetherAsync(UdpProtocolClient oryn, UdpProtocolClient other)
    {
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(12);
        while (DateTime.UtcNow < limit)
        {
            var arena = await oryn.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
            if (arena.Phase != MatchPhases.RoundLive)
            {
                Assert.Fail("players did not close to Steady Shot range");
            }

            var shooter = arena.Players!.Single(player => player.PlayerId == oryn.PlayerId);
            var target = arena.Players!.Single(player => player.PlayerId == other.PlayerId);
            var dx = (target.X ?? 0) - (shooter.X ?? 0);
            var dy = (target.Y ?? 0) - (shooter.Y ?? 0);
            if (Math.Sqrt((dx * dx) + (dy * dy)) <= 4.0
                && !CombatGeometry.CoverBetween(shooter.X ?? 0, shooter.Y ?? 0, target.X ?? 0, target.Y ?? 0))
            {
                await oryn.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move });
                await other.SendIntentAsync(new ProtocolMessage { Type = MessageTypes.Move });
                return;
            }

            await StepAlongRouteAsync(oryn, shooter.X ?? 0, shooter.Y ?? 0, 0, 0);
            await StepAlongRouteAsync(other, target.X ?? 0, target.Y ?? 0, 2.4, 0);
            await Task.Delay(40);
        }

        Assert.Fail("players did not close to Steady Shot range");
    }

    private static async Task StepAlongRouteAsync(
        UdpProtocolClient client,
        double fromX,
        double fromY,
        double toX,
        double toY)
    {
        var route = ArenaRoute.Waypoints(fromX, fromY, toX, toY);
        var (wayX, wayY) = route[0];
        if (route.Count > 1 && BombRules.Distance(fromX, fromY, wayX, wayY) <= 0.45)
        {
            (wayX, wayY) = route[1];
        }

        await StepTowardAsync(client, wayX - fromX, wayY - fromY);
    }

    private static async Task StepTowardAsync(UdpProtocolClient client, double dx, double dy)
    {
        var bestDot = double.NegativeInfinity;
        var best = (W: false, A: false, S: false, D: false);
        foreach (var w in new[] { false, true })
        {
            foreach (var a in new[] { false, true })
            {
                foreach (var s in new[] { false, true })
                {
                    foreach (var d in new[] { false, true })
                    {
                        if (w == s && a == d)
                        {
                            continue;
                        }

                        var (mx, my) = ArenaMap.ScreenRelativeMove(w, a, s, d);
                        var dot = (mx * dx) + (my * dy);
                        if (dot > bestDot)
                        {
                            bestDot = dot;
                            best = (w, a, s, d);
                        }
                    }
                }
            }
        }

        await client.SendIntentAsync(new ProtocolMessage
        {
            Type = MessageTypes.Move,
            W = best.W,
            A = best.A,
            S = best.S,
            D = best.D,
        });
    }

    private static async Task<int> HealthOfAsync(UdpProtocolClient client, int playerId)
    {
        return (await PlayerOfAsync(client, playerId)).Health ?? 0;
    }

    private static async Task<SessionPlayer> PlayerOfAsync(UdpProtocolClient client, int playerId)
    {
        var arena = await client.RequestAsync(new ProtocolMessage { Type = MessageTypes.Arena });
        return arena.Players!.Single(player => player.PlayerId == playerId);
    }

    private static async Task<SessionPlayer> WaitForAimAsync(
        UdpProtocolClient client,
        int playerId,
        double aimX,
        double aimY)
    {
        var limit = DateTime.UtcNow + TimeSpan.FromSeconds(3);
        SessionPlayer? last = null;
        while (DateTime.UtcNow < limit)
        {
            last = await PlayerOfAsync(client, playerId);
            if (last.AimX is { } x && last.AimY is { } y
                && Math.Abs(x - aimX) < 0.001
                && Math.Abs(y - aimY) < 0.001)
            {
                return last;
            }

            await Task.Delay(20);
        }

        Assert.Fail($"aim stayed {last?.AimX},{last?.AimY} instead of {aimX},{aimY}");
        return last!;
    }

    private static async Task WaitForPhaseAsync(UdpProtocolClient client, string phase, TimeSpan timeout)
    {
        var limit = DateTime.UtcNow + timeout;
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

internal sealed class UdpProtocolClient : IAsyncDisposable
{
    private readonly IGameClient _client;

    private UdpProtocolClient(IGameClient client, int playerId)
    {
        _client = client;
        PlayerId = playerId;
    }

    public int PlayerId { get; }

    public SnapshotBuffer Snapshots => _client.Snapshots;

    public static async Task<UdpProtocolClient> JoinAsync(int port, string fingerprint, string name, string? joinCode = null)
    {
        var attempt = await ConnectAndJoinAsync(port, fingerprint, name, joinCode);
        if (attempt.Client is null)
        {
            throw new InvalidOperationException($"join failed: {attempt.Error}");
        }

        return attempt.Client;
    }

    public static async Task<(string? Error, int PlayerId)> TryJoinAsync(int port, string fingerprint, string name, string? joinCode = null)
    {
        var attempt = await ConnectAndJoinAsync(port, fingerprint, name, joinCode);
        if (attempt.Client is not null)
        {
            await attempt.Client.DisposeAsync();
            return (null, attempt.Client.PlayerId);
        }

        return (attempt.Error, 0);
    }

    public static async Task<string?> TryConnectAsync(int port, string fingerprint, ushort version)
    {
        try
        {
            var client = new UdpGameClient(fingerprint, version);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await client.ConnectAsync("127.0.0.1", port, timeout.Token);
            client.Dispose();
            return null;
        }
        catch (Exception ex)
        {
            return ex.InnerException?.Message ?? ex.Message;
        }
    }

    public Task<ProtocolMessage> RequestAsync(ProtocolMessage message, CancellationToken cancellationToken = default)
    {
        var timeout = cancellationToken.CanBeCanceled
            ? cancellationToken
            : new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token;
        return _client.RequestAsync(message, timeout);
    }

    public Task SendIntentAsync(ProtocolMessage message)
    {
        return _client.SendIntentAsync(message, new CancellationTokenSource(TimeSpan.FromSeconds(5)).Token);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await Task.CompletedTask;
    }

    public static async Task<UdpProtocolClient> ConnectSavedAsync(int port, string? fingerprint, string name, string joinCode)
    {
        var client = new UdpGameClient(fingerprint) { QueueReplies = true };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await client.ConnectAsync("127.0.0.1", port, timeout.Token);
        RpcFingerprintPin.RememberHandshake("127.0.0.1", port, client.ServerFingerprint, client.ServerBuildId);
        var result = await client.JoinAsync(name, joinCode, timeout.Token);
        if (!result.Ok)
        {
            client.Dispose();
            throw new InvalidOperationException($"join failed: {result.Error}");
        }

        return new UdpProtocolClient(client, result.PlayerId);
    }

    public static async Task<string?> TryConnectSavedAsync(int port, string? fingerprint, string name, string joinCode)
    {
        try
        {
            await using var client = await ConnectSavedAsync(port, fingerprint, name, joinCode);
            return null;
        }
        catch (Exception ex)
        {
            return ex.InnerException?.Message ?? ex.Message;
        }
    }

    private static async Task<(UdpProtocolClient? Client, string? Error)> ConnectAndJoinAsync(
        int port,
        string fingerprint,
        string name,
        string? joinCode)
    {
        try
        {
            var client = await UdpGameClient.OpenAsync("127.0.0.1", port, fingerprint, CancellationToken.None);
            var result = await client.JoinAsync(name, joinCode, CancellationToken.None);
            if (result.ConnectionLost)
            {
                client.Dispose();
                return (null, "connection lost");
            }

            if (!result.Ok)
            {
                client.Dispose();
                return (null, result.Error);
            }

            return (new UdpProtocolClient(client, result.PlayerId), null);
        }
        catch (Exception ex)
        {
            return (null, ex.InnerException?.Message ?? ex.Message);
        }
    }
}

internal sealed class UdpCaptureProxy : IDisposable
{
    private readonly UdpClient _front;
    private readonly UdpClient _back;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _loop;
    private IPEndPoint? _client;

    private UdpCaptureProxy(UdpClient front, UdpClient back, int port, List<byte[]> capture)
    {
        _front = front;
        _back = back;
        Port = port;
        _loop = Task.Run(() => PumpAsync(capture, _cts.Token));
    }

    public int Port { get; }

    public static UdpCaptureProxy Start(int serverPort, List<byte[]> capture)
    {
        var front = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)front.Client.LocalEndPoint!).Port;
        var back = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        _ = serverPort;
        var proxy = new UdpCaptureProxy(front, back, port, capture);
        proxy._serverPort = serverPort;
        return proxy;
    }

    private int _serverPort;

    public void Dispose()
    {
        _cts.Cancel();
        _front.Dispose();
        _back.Dispose();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }

        _cts.Dispose();
    }

    private async Task PumpAsync(List<byte[]> capture, CancellationToken cancellationToken)
    {
        var server = new IPEndPoint(IPAddress.Loopback, _serverPort);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                if (_front.Available > 0)
                {
                    var received = await _front.ReceiveAsync(cancellationToken);
                    _client = received.RemoteEndPoint;
                    capture.Add(received.Buffer);
                    await _back.SendAsync(received.Buffer, server, cancellationToken);
                }

                if (_back.Available > 0)
                {
                    var received = await _back.ReceiveAsync(cancellationToken);
                    capture.Add(received.Buffer);
                    if (_client is not null)
                    {
                        await _front.SendAsync(received.Buffer, _client, cancellationToken);
                    }
                }

                await Task.Delay(1, cancellationToken);
            }
        }
        catch (Exception)
        {
        }
    }
}
