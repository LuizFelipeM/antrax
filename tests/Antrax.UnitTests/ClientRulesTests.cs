using System.IO;
using Antrax.Client;
using Antrax.Protocol;
using Antrax.Rpc;

namespace Antrax.UnitTests;

public sealed class ClientRulesTests
{
    [Fact]
    public void JoinScreenRejectsAnEmptyNameAndAnInvalidPort()
    {
        var session = new ClientLobbySession { Name = "", Host = "127.0.0.1", PortText = "17777" };
        Assert.False(session.TryValidate(out var reason));
        Assert.Equal("Display name must be 1 to 16 characters", reason);

        session.Name = "ada";
        session.PortText = "0";
        Assert.False(session.TryValidate(out reason));
        Assert.Equal("Port must be a whole number from 1 to 65535", reason);

        session.PortText = "17777";
        Assert.True(session.TryValidate(out reason));

        session.Host = "203.0.113.10";
        Assert.True(session.TryValidate(out reason));

        session.Fingerprint = "not-a-fingerprint";
        Assert.False(session.TryValidate(out reason));
        Assert.Equal("Server fingerprint must be 64 hexadecimal characters", reason);
    }

    [Fact]
    public void JoinScreenDefaultsStayOnLoopbackUnlessEnvOverridesThem()
    {
        var previousHost = Environment.GetEnvironmentVariable("ANTRAX_HOST");
        var previousPort = Environment.GetEnvironmentVariable("ANTRAX_PORT");
        var previousCode = Environment.GetEnvironmentVariable("ANTRAX_JOIN_CODE");
        var previousFingerprint = Environment.GetEnvironmentVariable("ANTRAX_FINGERPRINT");
        try
        {
            Environment.SetEnvironmentVariable("ANTRAX_HOST", null);
            Environment.SetEnvironmentVariable("ANTRAX_PORT", null);
            Environment.SetEnvironmentVariable("ANTRAX_JOIN_CODE", null);
            Environment.SetEnvironmentVariable("ANTRAX_FINGERPRINT", null);
            var defaults = ClientLobbySession.FromLaunchSettings();
            Assert.Equal("127.0.0.1", defaults.Host);
            Assert.Equal("17777", defaults.PortText);
            Assert.Equal("", defaults.JoinCode);

            Environment.SetEnvironmentVariable("ANTRAX_HOST", "203.0.113.10");
            Environment.SetEnvironmentVariable("ANTRAX_PORT", "18000");
            Environment.SetEnvironmentVariable("ANTRAX_JOIN_CODE", "playtest-code");
            var overridden = ClientLobbySession.FromLaunchSettings();
            Assert.Equal("203.0.113.10", overridden.Host);
            Assert.Equal("18000", overridden.PortText);
            Assert.Equal("playtest-code", overridden.JoinCode);

            Environment.SetEnvironmentVariable("ANTRAX_FINGERPRINT", new string('b', 64));
            var pinned = ClientLobbySession.FromLaunchSettings();
            Assert.Equal(new string('b', 64), pinned.Fingerprint);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTRAX_HOST", previousHost);
            Environment.SetEnvironmentVariable("ANTRAX_PORT", previousPort);
            Environment.SetEnvironmentVariable("ANTRAX_JOIN_CODE", previousCode);
            Environment.SetEnvironmentVariable("ANTRAX_FINGERPRINT", previousFingerprint);
        }
    }

    [Fact]
    public void JoinScreenShowsTheBuildCommit()
    {
        Assert.False(string.IsNullOrWhiteSpace(BuildInfo.Commit));
        Assert.Equal(RpcBuildId.Current, BuildInfo.Commit);
        Assert.Equal($"Build {BuildInfo.Commit}", BuildInfo.JoinScreenLabel);
        Assert.DoesNotContain("join", BuildInfo.JoinScreenLabel, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LatestArenaDropsAProjectileTheDrawStillHolds()
    {
        var latest = new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Projectiles = [],
        };
        Assert.Equal([7], CombatView.OmittedProjectileIds([7], latest));

        latest.Projectiles = [new ProjectileState { ProjectileId = 7, OwnerId = 1, X = 8, Y = 0 }];
        Assert.Empty(CombatView.OmittedProjectileIds([7], latest));
    }

    [Fact]
    public void LobbyStatusLinesMatchTheRoster()
    {
        Assert.Equal("Waiting for another player", ClientLobbySession.StatusFor([Player(1, ready: false)]));
        Assert.Equal("Need one more player for even teams", ClientLobbySession.StatusFor([Player(1, true), Player(2, true), Player(3, true)]));
        Assert.Equal("Waiting for 1 player to ready up", ClientLobbySession.StatusFor([Player(1, true), Player(2, false)]));
        Assert.Equal("", ClientLobbySession.StatusFor([Player(1, true), Player(2, true)]));
    }

    [Fact]
    public void HudMapsScoreToTheLocalTeamAndKeepsTheLastScoreAcrossASwapRead()
    {
        var model = new MatchHudModel();
        var arena = Arena(1, LobbySides.Protect);
        var sides = Sides(1, LobbySides.Protect, swapped: true);
        var score = new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 2, ProtectScore = 1 };
        model.Apply(arena, bomb: null, phase: Phase(MatchPhases.RoundLive, 3), timer: Timer(90), sides, score, 1, DateTime.UtcNow);
        Assert.Equal("Your team (Protect) 1 – 2 Enemy (Conquer)", model.ScoreText);

        var first = Sides(1, LobbySides.Protect, swapped: false);
        var second = Sides(1, LobbySides.Conquer, swapped: true);
        Assert.False(model.ReadSidesScore(first, score, second, 1));
    }

    [Fact]
    public void HudShowsRoundResultsTeamColorsAndRefusedActionFeedback()
    {
        Assert.Equal("Round won\nBomb secured", MatchHudModel.RoundResult(LobbySides.Conquer, RoundEndOrder.Objective, LobbySides.Conquer));
        Assert.Equal("Round lost\nTime ran out", MatchHudModel.RoundResult(LobbySides.Protect, RoundEndOrder.Timer, LobbySides.Conquer));
        Assert.Equal("A teammate already picked that character", MatchHudModel.ReasonFor(MessageTypes.Character, "character already taken", bombRelease: false));
        Assert.Null(MatchHudModel.ReasonFor(MessageTypes.Move, "cannot move while dead", bombRelease: false));

        var arena = Arena(1, LobbySides.Conquer, teammateId: 2, enemyId: 3);
        var self = arena.Players!.Single(player => player.PlayerId == 1);
        var mate = arena.Players!.Single(player => player.PlayerId == 2);
        var enemy = arena.Players!.Single(player => player.PlayerId == 3);
        Assert.Equal(MatchHudModel.TeamBlue, MatchHudModel.TeamColor(arena, mate, 1));
        Assert.Equal(MatchHudModel.TeamRed, MatchHudModel.TeamColor(arena, enemy, 1));
        Assert.Equal(MatchHudModel.TeamBlue, MatchHudModel.TeamColor(arena, self, 1));
    }

    [Fact]
    public void SkillAndPassiveIconsAreCenteredOnTheHud()
    {
        Assert.Equal(640f, SkillBarView.NameRowCenterX);
        Assert.Equal(SkillBarView.HudWidth / 2f, SkillBarView.NameRowCenterX);
        Assert.True(SkillBarView.PassiveX > 250f);
        Assert.Equal(SkillBarView.PassiveX, SkillBarView.NameRowLeft);
        Assert.Equal(
            SkillBarView.NameRowLeft + SkillBarView.NameRowWidth,
            SkillBarView.SkillX(SkillBarView.SkillCount - 1) + SkillBarView.SkillWidth);
        Assert.Equal(36f, SkillBarView.PassiveWidth);
        Assert.Equal(64f, SkillBarView.SkillWidth);
        Assert.Equal(70f, SkillBarView.SkillStep);
    }

    [Fact]
    public void OverheadHealthMatchesHudHealthAfterAPartialHit()
    {
        Assert.Equal(1d, MatchHudModel.HealthFractionOf(210, 210));
        Assert.Equal(195d / 210d, MatchHudModel.HealthFractionOf(195, 210), 5);
        Assert.Equal(0.9d, MatchHudModel.HealthFractionOf(144, 160), 5);
        Assert.Equal(0.9d, MatchHudModel.HealthFractionOf(108, 120), 5);
        Assert.Equal(0.9d, MatchHudModel.HealthFractionOf(90, 100), 5);
        Assert.Equal(0, MatchHudModel.HealthFractionOf(15, 0));
        Assert.Equal(0, MatchHudModel.HealthFractionOf(null, 210));

        Assert.Equal(210, CombatView.OverheadMaxHealth(210, 120));
        Assert.Equal(160, CombatView.OverheadMaxHealth(null, 160));
        Assert.Equal(120, CombatView.OverheadMaxHealth(null, 120));
        Assert.Equal(100, CombatView.OverheadMaxHealth(null, 100));
        Assert.Equal(218, CombatView.OverheadMaxHealth(218, 210));

        Assert.Equal(0.9f, CombatView.OverheadHealthFraction(144, 160, 260), 5);
        Assert.Equal(0.9f, CombatView.OverheadHealthFraction(108, 120, 210), 5);
        Assert.Equal(0.9f, CombatView.OverheadHealthFraction(90, 100, 210), 5);
        Assert.Equal(189f / 210f, CombatView.OverheadHealthFraction(189, 210, 120), 5);
        Assert.True(CombatView.OverheadHealthFraction(189, 210, 120) > 0.8f);

        var full = CombatView.OverheadFillPose(1f);
        var partial = CombatView.OverheadFillPose(0.9f);
        Assert.Equal(1.8f, full.Width, 3);
        Assert.Equal(0f, full.CenterX, 3);
        Assert.Equal(1.62f, partial.Width, 3);
        Assert.Equal(-0.09f, partial.CenterX, 3);
        Assert.True(partial.Width > 1.5f);
        Assert.True(CombatView.OverheadFillRenderPriority > 0);
    }

    [Fact]
    public void AimMarkerIsACircularGroundRing()
    {
        Assert.True(CombatView.AimRingInnerRadius > ArenaCamera.BodyRadius);
        Assert.True(CombatView.AimRingOuterRadius > CombatView.AimRingInnerRadius);
        Assert.Equal(0.045f, CombatView.AimRingHeight);
        Assert.Equal(Godot.Colors.White, CombatView.AimRingColor(local: true, MatchHudModel.TeamBlue));
        Assert.Equal(MatchHudModel.TeamBlue, CombatView.AimRingColor(local: false, MatchHudModel.TeamBlue));
        Assert.Equal(MatchHudModel.TeamRed, CombatView.AimRingColor(local: false, MatchHudModel.TeamRed));
        Assert.False(CombatView.AimRingNoDepthTest);
        Assert.True(CombatView.OverlayNoDepthTest);
    }

    [Fact]
    public void MeleeSwingFollowsTheCaster()
    {
        var start = CombatView.AttachedEffectPosition(0, 0);
        var moved = CombatView.AttachedEffectPosition(2.5, -1.25);
        Assert.Equal(CombatView.SwingHeight, start.Y);
        Assert.Equal(0f, start.X);
        Assert.Equal(0f, start.Z);
        Assert.Equal(2.5f, moved.X);
        Assert.Equal(-1.25f, moved.Z);
        Assert.Equal(CombatView.SwingHeight, moved.Y);
        Assert.NotEqual(start, moved);

        var followed = CombatView.AttachedEffectFollow(ownerOnMap: true, 2.5, -1.25);
        Assert.Equal(moved, followed);
        Assert.Null(CombatView.AttachedEffectFollow(ownerOnMap: false, 2.5, -1.25));
        Assert.Null(CombatView.AttachedEffectFollow(ownerOnMap: true, x: null, y: -1.25));
    }

    [Fact]
    public void BloodSwordDrawsWithAVisibleRadius()
    {
        Assert.Equal(0, Characters.Brakk.ProjectileRadiusMeters);
        Assert.Equal(0.525f, CombatView.DrawnProjectileRadius("brakk"));
        Assert.Equal((float)Characters.Vexa.ProjectileRadiusMeters, CombatView.DrawnProjectileRadius("vexa"));
        Assert.Equal((float)Characters.Oryn.ProjectileRadiusMeters, CombatView.DrawnProjectileRadius("oryn"));
        Assert.True(CombatView.DrawnProjectileRadius("brakk") > 0);
    }

    [Fact]
    public void WorldScaleKeepsTheCameraViewAndGrowsTheBodies()
    {
        Assert.Equal(64, ArenaMap.WidthMeters);
        Assert.Equal(42, ArenaMap.DepthMeters);
        Assert.Equal(45, ArenaMap.CameraYawDegrees);
        Assert.Equal(36, ArenaMap.CameraPitchDownDegrees);
        Assert.Equal(21.5, ArenaMap.CameraHeightMeters);
        Assert.Equal(13.25, ArenaMap.CameraViewHeightMeters);
        Assert.Equal(1.8f, ArenaCamera.BodyHeight);
        Assert.Equal(0.525f, ArenaCamera.BodyRadius);
        Assert.Equal(0.6, Characters.HitboxRadiusMeters);
        Assert.Equal(10.2, Characters.Brakk.SpeedMetersPerSecond);
        Assert.Equal(3.0, Characters.Brakk.RangeMeters);
        Assert.Equal(12, Characters.Vexa.RangeMeters);
        Assert.Equal(13.5, Characters.Oryn.RangeMeters);
        Assert.Equal("Blood Sword", Skills.For("brakk", "rmb").Name);
        Assert.DoesNotContain("axe", Skills.For("brakk", "rmb").Hover, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("axe", Skills.PassiveHover("brakk"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SkillBarIconsMatchDisplayedNamesIncludingBloodSword()
    {
        Assert.Equal("res://assets/skill-icons/brakk/War_Axe.webp", SkillBarIcons.PathFor(Characters.Brakk.AttackName));
        Assert.Equal("res://assets/skill-icons/brakk/War_Axe.webp", SkillBarIcons.PathFor(Skills.PassiveName("brakk")));
        Assert.Equal("res://assets/skill-icons/brakk/Blood_Axe.webp", SkillBarIcons.PathFor(Skills.For("brakk", "rmb").Name));
        Assert.Equal("Blood Sword", Skills.For("brakk", "rmb").Name);
        Assert.NotEqual(SkillBarIcons.PathFor("Blood Sword"), SkillBarIcons.PathFor("Drill-hammer swing"));

        var root = FindRepoRoot();
        foreach (var character in Characters.All)
        {
            AssertIconFile(root, character.AttackName);
            AssertIconFile(root, Skills.PassiveName(character.Id));
            foreach (var slot in new[] { "rmb", "q", "e", "space", "f" })
            {
                AssertIconFile(root, Skills.For(character.Id, slot).Name);
            }
        }

        Assert.Equal("res://assets/skill-icons/vexa/Fireball.webp", SkillBarIcons.PathFor("Fireball"));
        Assert.Equal("res://assets/skill-icons/vexa/Ignite.webp", SkillBarIcons.PathFor("Ignite"));
        Assert.Equal("res://assets/skill-icons/oryn/Hunting_Arrow.webp", SkillBarIcons.PathFor("Hunting Arrow"));
        Assert.Equal("res://assets/skill-icons/oryn/Seekers_Mark.webp", SkillBarIcons.PathFor("Seeker's Mark"));
        Assert.Null(SkillBarIcons.PathFor("War Axe"));
        Assert.Null(SkillBarIcons.PathFor("Blood Axe"));
    }

    private static void AssertIconFile(string root, string displayedName)
    {
        var relative = SkillBarIcons.DiskRelativePath(displayedName);
        Assert.False(string.IsNullOrWhiteSpace(relative), displayedName);
        var path = Path.Combine(root, relative);
        Assert.True(File.Exists(path), path);
        Assert.True(new FileInfo(path).Length > 0, path);
    }

    [Fact]
    public void MatchCameraSitsHalfwayBetweenTheEarlierAndCloserViews()
    {
        const double earlierHeightMeters = 27;
        const double closerHeightMeters = 16;
        const double earlierViewHeightMeters = 18;
        const double closerViewHeightMeters = 8.5;

        Assert.Equal(45, ArenaMap.CameraYawDegrees);
        Assert.Equal(36, ArenaMap.CameraPitchDownDegrees);
        Assert.Equal((earlierHeightMeters + closerHeightMeters) / 2, ArenaMap.CameraHeightMeters);
        Assert.Equal((earlierViewHeightMeters + closerViewHeightMeters) / 2, ArenaMap.CameraViewHeightMeters);
        Assert.True(ArenaMap.CameraHeightMeters > closerHeightMeters);
        Assert.True(ArenaMap.CameraHeightMeters < earlierHeightMeters);
        Assert.True(ArenaMap.CameraViewHeightMeters > closerViewHeightMeters);
        Assert.True(ArenaMap.CameraViewHeightMeters < earlierViewHeightMeters);
        Assert.Equal(64, ArenaMap.WidthMeters);
        Assert.Equal(42, ArenaMap.DepthMeters);
        Assert.Equal(1.8f, ArenaCamera.BodyHeight);
        Assert.Equal(0.525f, ArenaCamera.BodyRadius);
        Assert.Equal(0.6, Characters.HitboxRadiusMeters);
        Assert.Equal(10.2, Characters.Brakk.SpeedMetersPerSecond);
        Assert.Equal(3.0, Characters.Brakk.RangeMeters);
        Assert.Equal(12, Characters.Vexa.RangeMeters);
        Assert.Equal(13.5, Characters.Oryn.RangeMeters);
        Assert.Equal(0.6, ArenaMap.WallThicknessMeters);
        Assert.Equal(1.8, ArenaMap.WallHeightMeters);
        Assert.Equal(3.6, ArenaMap.CoverHeightMeters);
    }

    [Fact]
    public void MissingClipsFallBackWithoutACapsule()
    {
        Assert.Equal("res://assets/characters/bodies/Warrior.fbx", CharacterClipFallback.BodyPath("brakk", fallback: false));
        Assert.Equal("res://assets/characters/bodies/Wizard.fbx", CharacterClipFallback.BodyPath("vexa", fallback: false));
        Assert.Equal("res://assets/characters/bodies/Ranger.fbx", CharacterClipFallback.BodyPath("oryn", fallback: false));
        Assert.Equal("res://assets/character-fallback/Rogue.fbx", CharacterClipFallback.BodyPath("brakk", fallback: true));
        Assert.Empty(CharacterClipFallback.WeaponPaths("brakk"));
        Assert.DoesNotContain("shield", string.Join(",", CharacterClipFallback.WeaponPaths("brakk")), StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Idle_Weapon", CharacterClipFallback.ResolveClip(CharacterClipFallback.IdleClip, ["Idle_Weapon", "Walk"]));
        Assert.Equal("Idle_Weapon", CharacterClipFallback.ResolveClip(CharacterClipFallback.IdleClip, ["Idle", "Idle_Weapon"]));
        Assert.Equal("Walk", CharacterClipFallback.ResolveClip(CharacterClipFallback.WalkClip, ["Idle_Weapon", "Walk"]));
        Assert.Equal("Idle", CharacterClipFallback.ResolveClip(CharacterClipFallback.IdleClip, ["Idle"]));
        Assert.Equal("Idle_Weapon", CharacterClipFallback.ResolveClip(CharacterClipFallback.WalkClip, ["Idle_Weapon"]));
        Assert.Null(CharacterClipFallback.ResolveClip(CharacterClipFallback.IdleClip, []));
        Assert.Equal("Idle", CharacterClipFallback.ShortClipName("CharacterArmature|Idle"));
        Assert.Equal("Idle_Weapon", CharacterClipFallback.ShortClipName("CharacterArmature|Idle_Weapon"));
        Assert.Equal("Sword_Attack", CharacterClipFallback.ShortClipName("CharacterArmature|Sword_Attack"));
        Assert.Equal("Ranger_Bow_Texture.png", CharacterClipFallback.TextureFile("Bow_Texture"));
        Assert.Equal("Warrior_Texture.png", CharacterClipFallback.TextureFile("Warrior_Texture"));
        Assert.Equal("Wizard_Staff_Texture.png", CharacterClipFallback.TextureFile("Wizard_Staff_Texture"));
        Assert.DoesNotContain("capsule", CharacterClipFallback.BodyPath("vexa", fallback: true), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AttackAndDeathClipsFallBackWithoutACapsule()
    {
        Assert.Equal("Sword_Attack", CharacterClipFallback.AttackClip("brakk"));
        Assert.Equal("Spell1", CharacterClipFallback.AttackClip("vexa"));
        Assert.Equal("Bow_Attack_Shoot", CharacterClipFallback.AttackClip("oryn"));
        Assert.Equal(
            "Sword_Attack",
            CharacterClipFallback.ResolveClip("Sword_Attack", ["Sword_Attack"], "brakk"));
        Assert.Equal(
            "Sword_AttackFast",
            CharacterClipFallback.ResolveClip("Sword_Attack", ["Sword_AttackFast"], "brakk"));
        Assert.Equal(
            "Spell2",
            CharacterClipFallback.ResolveClip("Spell1", ["Spell2"], "vexa"));
        Assert.Equal(
            "Bow_Attack_Draw",
            CharacterClipFallback.ResolveClip("Bow_Attack_Shoot", ["Bow_Attack_Draw"], "oryn"));
        Assert.Null(CharacterClipFallback.ResolveClip("Bow_Attack_Shoot", ["Idle"], "oryn"));
        Assert.Equal("Death", CharacterClipFallback.ResolveClip(CharacterClipFallback.DeathClip, ["Death"]));
        Assert.Equal("Death_Pose", CharacterClipFallback.DeathHoldFor("Death"));
        Assert.Null(CharacterClipFallback.ResolveClip(CharacterClipFallback.DeathHoldClip, ["Death"]));
        Assert.Null(CharacterClipFallback.ResolveClip(CharacterClipFallback.DeathClip, ["Idle"]));
        Assert.Equal(1, CharacterClipFallback.AttackSpeed(0.5, 0.6));
        Assert.Equal(1.333 / 0.25, CharacterClipFallback.AttackSpeed(1.333, 0.25), 3);
        Assert.False(CharacterClipFallback.ShouldLoop(CharacterClipFallback.DeathClip));
        Assert.True(CharacterClipFallback.ShouldLoop(CharacterClipFallback.IdleClip));
        Assert.DoesNotContain("capsule", CharacterClipFallback.AttackClip("brakk"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StandingAimTurnsTheWholeBodyAndKeepsTheWaistIntact()
    {
        var yaw = CharacterView.AimYawRadians(0, 0, 1, 0);
        Assert.NotNull(yaw);
        Assert.Equal(MathF.Atan2(1f, 0f), yaw.Value, 5);
        var left = CharacterView.AimYawRadians(2, 3, 2, 1);
        Assert.NotNull(left);
        Assert.Equal(MathF.Atan2(0f, -2f), left.Value, 5);
        Assert.Null(CharacterView.AimYawRadians(4, 4, 4, 4));
        Assert.Equal(0f, CharacterView.StandingWaistYawRadians);

        var source = File.ReadAllText(Path.Combine(FindRepoRoot(), "client", "scripts", "CharacterView.cs"));
        Assert.Contains("Rotation = new Vector3(0, yaw.Value, 0);", source, StringComparison.Ordinal);
        Assert.Contains("StandingWaistYawRadians = 0f", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SetBonePoseRotation(hips", source, StringComparison.Ordinal);
        Assert.DoesNotContain("FindBone(\"Hips\")", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ShieldGuardOffsetDoesNotAccumulateWhenTheClipLeavesTheShoulderUnkeyed()
    {
        var rest = Godot.Quaternion.Identity;
        var extra = Godot.Quaternion.FromEuler(new Godot.Vector3(
            0f,
            MathF.PI / 9f,
            2f * MathF.PI / 9f));
        var first = CharacterView.ShieldGuardRotation(rest, rest, extra, clipWritesRotation: false);
        var spun = CharacterView.ShieldGuardRotation(first, rest, extra, clipWritesRotation: false);
        Assert.Equal(first.X, spun.X, 5);
        Assert.Equal(first.Y, spun.Y, 5);
        Assert.Equal(first.Z, spun.Z, 5);
        Assert.Equal(first.W, spun.W, 5);

        var clipPose = Godot.Quaternion.FromEuler(new Godot.Vector3(0.2f, 0.1f, 0f));
        var keyed = CharacterView.ShieldGuardRotation(clipPose, rest, extra, clipWritesRotation: true);
        var expected = (clipPose * extra).Normalized();
        Assert.Equal(expected.X, keyed.X, 5);
        Assert.Equal(expected.Y, keyed.Y, 5);
        Assert.Equal(expected.Z, keyed.Z, 5);
        Assert.Equal(expected.W, keyed.W, 5);

        var source = File.ReadAllText(Path.Combine(FindRepoRoot(), "client", "scripts", "CharacterView.cs"));
        Assert.Contains("clipWritesRotation ? currentPose : restPose", source, StringComparison.Ordinal);
        Assert.Contains("ClipWritesBoneRotation(boneName)", source, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "SetBonePoseRotation(index, _skeleton.GetBonePoseRotation(index) * extra)",
            source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TeamTintKeepsCostumeReadableAndTeamHue()
    {
        var robe = new Godot.Color(0.14f, 0.20f, 0.43f);
        var hat = new Godot.Color(0.82f, 0.84f, 0.86f);
        var gold = new Godot.Color(0.72f, 0.55f, 0.18f);
        var staffGold = new Godot.Color(0.70f, 0.50f, 0.16f);
        var staffDark = new Godot.Color(0.16f, 0.19f, 0.23f);
        var bowDark = new Godot.Color(0.25f, 0.24f, 0.11f);
        var warriorDark = new Godot.Color(0.22f, 0.20f, 0.16f);
        var localTeam = new Godot.Color(0.25f, 0.72f, 0.35f);
        var localRobe = CharacterView.ReadableAlbedo(robe, localTeam);
        var teammateRobe = CharacterView.ReadableAlbedo(robe, MatchHudModel.TeamBlue);
        var enemyRobe = CharacterView.ReadableAlbedo(robe, MatchHudModel.TeamRed);
        var localHat = CharacterView.ReadableAlbedo(hat, localTeam);
        var localGold = CharacterView.ReadableAlbedo(gold, localTeam);
        var localStaff = CharacterView.ReadableAlbedo(staffGold, localTeam, weapon: true);
        var localStaffDark = CharacterView.ReadableAlbedo(staffDark, localTeam, weapon: true);
        var localBowDark = CharacterView.ReadableAlbedo(bowDark, localTeam, weapon: true);
        var localWarrior = CharacterView.ReadableAlbedo(warriorDark, localTeam);
        Assert.True(localRobe.G > localRobe.R && localRobe.G > localRobe.B);
        Assert.True(teammateRobe.B > teammateRobe.R && teammateRobe.B > teammateRobe.G);
        Assert.True(enemyRobe.R > enemyRobe.G && enemyRobe.R > enemyRobe.B);
        Assert.True(localRobe.G > 0.30f && localHat.G > localRobe.G);
        Assert.True(teammateRobe.B > 0.40f && enemyRobe.R > 0.35f);
        Assert.True(localGold.R > localRobe.R && localGold.G > localRobe.G);
        Assert.True(Luma(localRobe) > 0.28f && Luma(localWarrior) > 0.28f);
        Assert.True(localHat.G > localRobe.G + 0.08f);
        Assert.True(localStaff.R > localStaff.B && localStaff.R > 0.45f);
        Assert.True(Luma(localStaffDark) > 0.28f && localStaffDark.R > 0.20f);
        Assert.True(Luma(localBowDark) > 0.28f && localBowDark.R > localBowDark.B);
        Assert.True(CharacterView.IsHeldWeapon("Wizard_Staff_Texture"));
        Assert.True(CharacterView.IsHeldWeapon("Warrior_Sword_Texture"));
        Assert.True(CharacterView.IsHeldWeapon("Bow_Texture"));
        Assert.False(CharacterView.IsHeldWeapon("Wizard_Texture"));
        Assert.Equal(0.68f, CharacterView.BodyTeamMix);
        Assert.Equal(0.18f, CharacterView.WeaponTeamMix);
        Assert.Equal(0.40f, CharacterView.WeaponLiftGamma);
        Assert.Equal(1.15f, CharacterView.WeaponGain);
    }

    [Fact]
    public void TeamShaderKeepsTheSameRecolorWeights()
    {
        var shader = File.ReadAllText(Path.Combine(FindRepoRoot(), "client", "shaders", "character_team.gdshader"));
        Assert.Contains("uniform float team_mix = 0.68;", shader, StringComparison.Ordinal);
        Assert.Contains("uniform float lift_gamma = 0.48;", shader, StringComparison.Ordinal);
        Assert.Contains("uniform float body_gain = 1.08;", shader, StringComparison.Ordinal);
        Assert.Contains("pow(max(tex.rgb, vec3(0.0)), vec3(lift_gamma))", shader, StringComparison.Ordinal);
        Assert.Contains("mix(vec3(1.0), team_color.rgb, team_mix)", shader, StringComparison.Ordinal);
        Assert.Contains("uniform vec4 team_color", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("CONTRAST", shader, StringComparison.Ordinal);
        Assert.Equal(0.48f, CharacterView.LiftGamma);
        Assert.Equal(0.40f, CharacterView.WeaponLiftGamma);
        Assert.Equal(1.08f, CharacterView.BodyGain);
        Assert.Equal(1.15f, CharacterView.WeaponGain);
        Assert.Equal(0.68f, CharacterView.BodyTeamMix);
        Assert.Equal(0.18f, CharacterView.WeaponTeamMix);
        Assert.DoesNotContain("ALPHA", shader, StringComparison.Ordinal);
    }

    [Fact]
    public void CharacterBodiesStayOpaque()
    {
        var root = FindRepoRoot();
        var shader = File.ReadAllText(Path.Combine(root, "client", "shaders", "character_team.gdshader"));
        Assert.Contains("render_mode unshaded, shadows_disabled, specular_disabled;", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("ALPHA", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("blend_", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("depth_draw_never", shader, StringComparison.Ordinal);
        Assert.Contains("Leave the alpha channel unwritten.", shader, StringComparison.Ordinal);

        var wash = new Godot.Color(0.22f, 0.20f, 0.16f, 0.35f);
        var localTeam = new Godot.Color(0.25f, 0.72f, 0.35f, 0.40f);
        Assert.Equal(1f, CharacterView.ReadableAlbedo(wash, localTeam).A);
        Assert.Equal(1f, CharacterView.ReadableAlbedo(wash, localTeam, weapon: true).A);
        Assert.Equal(1f, CharacterView.ReadableTint(localTeam).A);

        foreach (var relative in OpaquePackTextures)
        {
            Assert.Equal(2, PngColorType(Path.Combine(root, relative)));
        }
    }

    private static readonly string[] OpaquePackTextures =
    [
        Path.Combine("client", "assets", "characters", "Textures", "Ranger_Texture.png"),
        Path.Combine("client", "assets", "characters", "Textures", "Ranger_Bow_Texture.png"),
        Path.Combine("client", "assets", "characters", "Textures", "Warrior_Texture.png"),
        Path.Combine("client", "assets", "characters", "Textures", "Warrior_Sword_Texture.png"),
        Path.Combine("client", "assets", "characters", "Textures", "Wizard_Texture.png"),
        Path.Combine("client", "assets", "characters", "Textures", "Wizard_Staff_Texture.png"),
        Path.Combine("client", "assets", "character-fallback", "Rogue_Texture.png"),
        Path.Combine("client", "assets", "character-fallback", "Rogue_Dagger_Texture.png"),
    ];

    private static int PngColorType(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 25, path);
        Assert.Equal(137, bytes[0]);
        return bytes[25];
    }

    private static float Luma(Godot.Color color)
    {
        return (0.2126f * color.R) + (0.7152f * color.G) + (0.0722f * color.B);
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

    [Fact]
    public void DeadPlayerSpectatesALivingTeammate()
    {
        var model = new MatchHudModel();
        var arena = Arena(1, LobbySides.Conquer, teammateId: 2, enemyId: 3, localAlive: false);
        var sides = Sides(1, LobbySides.Conquer, swapped: false, teammateId: 2, enemyId: 3);
        var score = new ProtocolMessage { Type = MessageTypes.Score, ConquerScore = 0, ProtectScore = 0 };
        var diedAt = DateTime.UtcNow;
        model.Apply(arena, bomb: null, Phase(MatchPhases.RoundLive, 1), Timer(40), sides, score, 1, diedAt);
        model.Apply(arena, bomb: null, Phase(MatchPhases.RoundLive, 1), Timer(40), sides, score, 1, diedAt.AddMilliseconds(MatchHudModel.DeathHoldMilliseconds));
        Assert.True(model.Watching);
        Assert.Equal(2, model.WatchedPlayerId);
        Assert.Contains("beau", model.SpectateLabel ?? "");
    }

    private static SessionPlayer Player(int id, bool ready)
    {
        return new SessionPlayer { PlayerId = id, Name = $"p{id}", Ready = ready };
    }

    private static ProtocolMessage Phase(string phase, int round)
    {
        return new ProtocolMessage { Type = MessageTypes.Phase, Phase = phase, Round = round, CanFight = phase == MatchPhases.RoundLive };
    }

    private static ProtocolMessage Timer(int seconds)
    {
        return new ProtocolMessage { Type = MessageTypes.Timer, Timer = seconds };
    }

    private static ProtocolMessage Sides(int localId, string localSide, bool swapped, int? teammateId = null, int? enemyId = null)
    {
        var players = new List<SessionPlayer>
        {
            new() { PlayerId = localId, Name = "ada", Side = localSide, CanPlay = true },
        };
        if (teammateId is { } mate)
        {
            players.Add(new SessionPlayer { PlayerId = mate, Name = "beau", Side = localSide, CanPlay = true });
        }

        if (enemyId is { } enemy)
        {
            var enemySide = localSide == LobbySides.Conquer ? LobbySides.Protect : LobbySides.Conquer;
            players.Add(new SessionPlayer { PlayerId = enemy, Name = "cam", Side = enemySide, CanPlay = true });
        }

        return new ProtocolMessage { Type = MessageTypes.Sides, Players = players, Swapped = swapped };
    }

    private static ProtocolMessage Arena(int localId, string localSide, int? teammateId = null, int? enemyId = null, bool localAlive = true)
    {
        var players = new List<SessionPlayer>
        {
            Body(localId, "ada", localSide, localAlive),
        };
        if (teammateId is { } mate)
        {
            players.Add(Body(mate, "beau", localSide, alive: true));
        }

        if (enemyId is { } enemy)
        {
            var enemySide = localSide == LobbySides.Conquer ? LobbySides.Protect : LobbySides.Conquer;
            players.Add(Body(enemy, "cam", enemySide, alive: true));
        }

        return new ProtocolMessage
        {
            Type = MessageTypes.Arena,
            Phase = MatchPhases.RoundLive,
            CanFight = true,
            Players = players,
        };
    }

    private static SessionPlayer Body(int id, string name, string side, bool alive)
    {
        return new SessionPlayer
        {
            PlayerId = id,
            Name = name,
            Side = side,
            OnMap = true,
            X = 0,
            Y = 0,
            Character = "vexa",
            Health = alive ? 210 : 0,
            MaxHealth = 210,
            Alive = alive,
            CanPlay = true,
        };
    }
}
