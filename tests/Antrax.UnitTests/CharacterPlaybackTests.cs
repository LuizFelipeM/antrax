using Antrax.Client;

namespace Antrax.UnitTests;

public sealed class CharacterPlaybackTests
{
    [Fact]
    public void MovingAttackKeepsWalkAndAMovingBodyWithoutAnAttackWalks()
    {
        Assert.Equal(
            CharacterPlaybackMode.WalkAttack,
            CharacterPlayback.Choose(dead: false, attacking: true, moving: true));
        Assert.Equal(
            CharacterPlaybackMode.Walk,
            CharacterPlayback.Choose(dead: false, attacking: false, moving: true));
        Assert.Equal(
            CharacterPlaybackMode.Attack,
            CharacterPlayback.Choose(dead: false, attacking: true, moving: false));
        Assert.Equal(
            CharacterPlaybackMode.Idle,
            CharacterPlayback.Choose(dead: false, attacking: false, moving: false));
        Assert.Equal(
            CharacterPlaybackMode.Death,
            CharacterPlayback.Choose(dead: true, attacking: true, moving: true));
    }

    [Fact]
    public void LocalSnapshotHoldKeepsWalkUntilTheBodyStandsStill()
    {
        var locomotion = new CharacterLocomotion();
        locomotion.ObservePosition(0, 0);
        Assert.False(locomotion.Moving);

        locomotion.ObservePosition(0.2, 0);
        Assert.True(locomotion.Moving);
        Assert.Equal(
            CharacterPlaybackMode.Walk,
            CharacterPlayback.Choose(dead: false, attacking: false, moving: locomotion.Moving));

        locomotion.Advance(0.016);
        locomotion.ObservePosition(0.2, 0);
        Assert.True(locomotion.Moving);
        Assert.Equal(
            CharacterPlaybackMode.WalkAttack,
            CharacterPlayback.Choose(dead: false, attacking: true, moving: locomotion.Moving));

        locomotion.Advance(CharacterPlayback.WalkHoldSeconds);
        Assert.False(locomotion.Moving);
        Assert.Equal(
            CharacterPlaybackMode.Idle,
            CharacterPlayback.Choose(dead: false, attacking: false, moving: locomotion.Moving));
        Assert.Equal(
            CharacterPlaybackMode.Attack,
            CharacterPlayback.Choose(dead: false, attacking: true, moving: locomotion.Moving));
    }

    [Fact]
    public void WalkBlendUsesLegBonesAndLeavesTheUpperBodyOnTheAttack()
    {
        Assert.True(CharacterPlayback.IsLocomotionBone("Hips"));
        Assert.True(CharacterPlayback.IsLocomotionBone("UpperLeg.L"));
        Assert.True(CharacterPlayback.IsLocomotionBone("LowerLeg.R"));
        Assert.True(CharacterPlayback.IsLocomotionBone("Foot.L"));
        Assert.True(CharacterPlayback.IsLocomotionBone("PoleTarget.L"));
        Assert.False(CharacterPlayback.IsLocomotionBone("Torso"));
        Assert.False(CharacterPlayback.IsLocomotionBone("Body"));
        Assert.False(CharacterPlayback.IsLocomotionBone("UpperArm.R"));
        Assert.False(CharacterPlayback.IsLocomotionBone("Shoulder.L"));
        Assert.Equal("Hips", CharacterPlayback.BoneNameFromTrackPath("Armature/Skeleton3D:Hips"));
        Assert.Equal("UpperLeg.L", CharacterPlayback.BoneNameFromTrackPath("Skeleton3D:UpperLeg.L"));
    }
}
