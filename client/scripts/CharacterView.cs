using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Draws one Quaternius body, turns it toward aim, and plays idle, walk, attack, or death.
/// Root motion stays off. The server pose stays the node position.
/// Brakk keeps the left arm in a shield guard. This cut adds no shield mesh.
/// </summary>
internal sealed partial class CharacterView : Node3D
{
    private const string TeamShaderPath = "res://shaders/character_team.gdshader";
    internal const float TeamTintMix = 0.68f;
    internal const float LiftGamma = 0.48f;
    internal const float WeaponLiftGamma = 0.40f;
    internal const float BodyGain = 1.08f;
    internal const float WeaponGain = 1.15f;
    internal const float BodyTeamMix = 0.68f;
    internal const float WeaponTeamMix = 0.18f;

    private static Shader? _teamShader;

    private Node3D? _model;
    private AnimationPlayer? _player;
    private Skeleton3D? _skeleton;
    private string? _bodyPath;
    private string? _characterId;
    private string? _playing;
    private Color? _tint;
    private bool _seenCombat;
    private int _lastAttackCount;
    private double _lastRmb;
    private int _lastCharges;
    private ClipAction _action;
    private readonly CharacterLocomotion _locomotion = new();
    private bool _overlayWalk;
    private double _walkTime;

    public override void _Ready()
    {
        // Pose the shield arm after the imported AnimationPlayer writes the clip.
        ProcessPriority = 100;
    }

    public override void _Process(double delta)
    {
        _locomotion.Advance(delta);
        if (_overlayWalk || _locomotion.Moving)
        {
            AdvanceWalkTime(delta);
        }

        if (_overlayWalk)
        {
            ApplyWalkLegs();
        }

        if (_characterId == "brakk"
            && _action is not ClipAction.Death and not ClipAction.DeathHold)
        {
            ApplyShieldGuard();
        }
    }

    public void ShowCharacter(string? characterId)
    {
        if (_model is not null && _characterId == characterId)
        {
            return;
        }

        ClearModel();
        _characterId = characterId;
        if (!TryAttach(CharacterClipFallback.BodyPath(characterId, fallback: false)))
        {
            if (!TryAttach(CharacterClipFallback.BodyPath(characterId, fallback: true)))
            {
                return;
            }
        }

        BindPackTextures();
        ScaleToBodyHeight();
        PlantOnFloor();
        AttachClips();
        _skeleton = FindSkeleton(_model);
    }

    public void Place(
        double x,
        double y,
        double aimX,
        double aimY,
        Color tint,
        bool dead,
        int attackCount,
        double rmbCooldown,
        int charges)
    {
        Position = ArenaCamera.WorldFromMap(x, y);
        FaceAim(x, y, aimX, aimY);
        var shown = dead ? new Color(0.45f, 0.45f, 0.45f) : tint;
        if (_tint != shown)
        {
            ApplyTint(shown);
            _tint = shown;
        }

        var attacked = _seenCombat && (attackCount > _lastAttackCount || rmbCooldown > _lastRmb + 0.001);
        if (_seenCombat && _characterId == "oryn" && charges < _lastCharges)
        {
            attacked = true;
        }

        _seenCombat = true;
        _lastAttackCount = attackCount;
        _lastRmb = rmbCooldown;
        _lastCharges = charges;
        _locomotion.ObservePosition(x, y);

        if (dead)
        {
            _overlayWalk = false;
            PlayDeath();
        }
        else
        {
            if (_action is ClipAction.Death or ClipAction.DeathHold)
            {
                _action = ClipAction.None;
                _playing = null;
                if (_player is not null)
                {
                    _player.SpeedScale = 1;
                }
            }

            if (attacked)
            {
                StartAttack();
            }

            var mode = CharacterPlayback.Choose(
                dead: false,
                attacking: _action == ClipAction.Attack,
                moving: _locomotion.Moving);
            _overlayWalk = mode == CharacterPlaybackMode.WalkAttack;
            if (_action != ClipAction.Attack)
            {
                PlayLocomotion(mode == CharacterPlaybackMode.Walk);
            }
        }
    }

    public void ApplySight(SightOrigin origin, bool clip)
    {
        if (_model is null)
        {
            Visible = origin.Full || !clip;
            return;
        }

        Visible = true;
        WallSightDraw.ApplyNodeSight(_model, origin, clip);
    }

    private bool TryAttach(string path)
    {
        if (!ResourceLoader.Exists(path))
        {
            return false;
        }

        var packed = GD.Load<PackedScene>(path);
        if (packed is null)
        {
            return false;
        }

        var instance = packed.Instantiate<Node3D>();
        AddChild(instance);
        _model = instance;
        _bodyPath = path;
        return true;
    }

    private void BindPackTextures()
    {
        if (_model is null || _bodyPath is null)
        {
            return;
        }

        var bodyFolder = _bodyPath.GetBaseDir();
        var packFolder = bodyFolder.GetBaseDir().PathJoin("Textures");
        BindTextures(_model, packFolder, bodyFolder);
    }

    private static void BindTextures(Node node, string packFolder, string bodyFolder)
    {
        if (node is MeshInstance3D mesh)
        {
            var count = mesh.GetSurfaceOverrideMaterialCount();
            if (count == 0 && mesh.Mesh is not null)
            {
                count = mesh.Mesh.GetSurfaceCount();
            }

            for (var surface = 0; surface < count; surface++)
            {
                if (mesh.GetActiveMaterial(surface) is not StandardMaterial3D standard)
                {
                    continue;
                }

                var copy = (StandardMaterial3D)standard.Duplicate();
                if (copy.AlbedoTexture is null)
                {
                    var file = CharacterClipFallback.TextureFile(standard.ResourceName);
                    var texturePath = packFolder.PathJoin(file);
                    if (!ResourceLoader.Exists(texturePath))
                    {
                        texturePath = bodyFolder.PathJoin(file);
                    }

                    if (ResourceLoader.Exists(texturePath))
                    {
                        copy.AlbedoTexture = GD.Load<Texture2D>(texturePath);
                    }
                }

                PreparePackMaterial(copy);
                var weapon = IsHeldWeapon(standard.ResourceName) || IsHeldWeapon(mesh.Name);
                mesh.SetSurfaceOverrideMaterial(surface, TeamMaterial(copy, weapon) ?? (Material)copy);
            }
        }

        foreach (var child in node.GetChildren())
        {
            BindTextures(child, packFolder, bodyFolder);
        }
    }

    private void AttachClips()
    {
        if (_model is null)
        {
            return;
        }

        _player = FindPlayer(_model);
        if (_player is null)
        {
            return;
        }

        _player.AnimationFinished += OnClipFinished;
        foreach (var animationName in _player.GetAnimationList())
        {
            var shortName = CharacterClipFallback.ShortClipName(animationName);
            if (!CharacterClipFallback.ShouldLoop(shortName))
            {
                continue;
            }

            var clip = _player.GetAnimation(animationName);
            clip.LoopMode = Animation.LoopModeEnum.Linear;
        }
    }

    private void ScaleToBodyHeight()
    {
        if (_model is null)
        {
            return;
        }

        var height = MeasureHeight(_model);
        if (height > 0.01f)
        {
            var scale = ArenaCamera.BodyHeight / height;
            _model.Scale = new Vector3(scale, scale, scale);
        }
    }

    private void PlantOnFloor()
    {
        if (_model is null)
        {
            return;
        }

        var bounds = MeasureBounds(_model);
        if (bounds is { } box)
        {
            _model.Position = new Vector3(_model.Position.X, _model.Position.Y - box.MinY, _model.Position.Z);
        }
    }

    private void FaceAim(double x, double y, double aimX, double aimY)
    {
        var yaw = AimYawRadians(x, y, aimX, aimY);
        if (yaw is null)
        {
            return;
        }

        // Turn the whole body. Legs and torso share this yaw, so a standing
        // pose cannot twist apart at the waist while the aim point moves.
        Rotation = new Vector3(0, yaw.Value, 0);
    }

    /// <summary>
    /// Map-space yaw that faces the aim point. A standing body uses this yaw
    /// on the whole node. The waist stays at rest relative to the legs.
    /// </summary>
    internal static float? AimYawRadians(double x, double y, double aimX, double aimY)
    {
        var dx = (float)(aimX - x);
        var dz = (float)(aimY - y);
        if ((dx * dx) + (dz * dz) < 0.0001f)
        {
            return null;
        }

        return Mathf.Atan2(dx, dz);
    }

    /// <summary>
    /// Extra yaw applied at the waist while standing. Aim turns the body node,
    /// so this stays zero and the mesh does not shear between hips and legs.
    /// </summary>
    internal const float StandingWaistYawRadians = 0f;

    private void StartAttack()
    {
        if (_player is null)
        {
            return;
        }

        var requested = CharacterClipFallback.AttackClip(_characterId);
        var clip = CharacterClipFallback.ResolveClip(requested, LoadedClipNames(), _characterId);
        if (clip is null)
        {
            return;
        }

        var window = (Characters.Find(_characterId) ?? Characters.Vexa).CooldownSeconds;
        var length = AnimationLength(clip);
        _player.SpeedScale = (float)CharacterClipFallback.AttackSpeed(length, window);
        PlayShort(clip);
        _action = ClipAction.Attack;
        _overlayWalk = _locomotion.Moving;
    }

    private void PlayDeath()
    {
        if (_player is null || _action is ClipAction.Death or ClipAction.DeathHold)
        {
            return;
        }

        var clip = CharacterClipFallback.ResolveClip(CharacterClipFallback.DeathClip, LoadedClipNames());
        _player.SpeedScale = 1;
        if (clip is null)
        {
            _player.Stop(true);
            _playing = null;
            _action = ClipAction.DeathHold;
            return;
        }

        PlayShort(clip);
        _action = ClipAction.Death;
    }

    private void OnClipFinished(StringName animationName)
    {
        if (_player is null)
        {
            return;
        }

        var finished = CharacterClipFallback.ShortClipName(animationName.ToString());
        if (_action == ClipAction.Death)
        {
            var hold = CharacterClipFallback.ResolveClip(
                CharacterClipFallback.DeathHoldFor(finished),
                LoadedClipNames());
            if (hold is null)
            {
                _player.Pause();
                _playing = finished;
            }
            else
            {
                PlayShort(hold);
            }

            _action = ClipAction.DeathHold;
            return;
        }

        if (_action == ClipAction.Attack && finished == _playing)
        {
            _action = ClipAction.None;
            _playing = null;
            _overlayWalk = false;
            _player.SpeedScale = 1;
        }
    }

    private void PlayLocomotion(bool moving)
    {
        if (_player is null)
        {
            return;
        }

        _overlayWalk = false;
        var available = LoadedClipNames();
        var requested = moving ? CharacterClipFallback.WalkClip : CharacterClipFallback.IdleClip;
        var clip = CharacterClipFallback.ResolveClip(requested, available);
        if (clip is null)
        {
            _player.Stop();
            _playing = null;
            return;
        }

        _player.SpeedScale = 1;
        if (_playing != clip)
        {
            PlayShort(clip);
        }
    }

    private void PlayShort(string shortName)
    {
        if (_player is null)
        {
            return;
        }

        var full = FullClipName(shortName);
        if (full is null)
        {
            return;
        }

        _player.Play(full);
        _playing = shortName;
    }

    private double AnimationLength(string shortName)
    {
        var full = FullClipName(shortName);
        return full is null || _player is null ? 0 : _player.GetAnimation(full).Length;
    }

    private string? FullClipName(string shortName)
    {
        if (_player is null)
        {
            return null;
        }

        foreach (var animation in _player.GetAnimationList())
        {
            if (CharacterClipFallback.ShortClipName(animation) == shortName)
            {
                return animation;
            }
        }

        return null;
    }

    private HashSet<string> LoadedClipNames()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (_player is null)
        {
            return names;
        }

        foreach (var animation in _player.GetAnimationList())
        {
            names.Add(CharacterClipFallback.ShortClipName(animation));
        }

        return names;
    }

    private void ApplyShieldGuard()
    {
        if (_skeleton is null)
        {
            return;
        }

        // Raise the empty left hand across the chest, as if a shield were strapped there.
        OffsetBone("Shoulder.L", new Vector3(0f, 20f, 40f));
        OffsetBone("UpperArm.L", new Vector3(40f, 40f, -30f));
        OffsetBone("LowerArm.L", new Vector3(-80f, 0f, 15f));
        OffsetBone("Fist.L", new Vector3(0f, 30f, 0f));
    }

    private void OffsetBone(string boneName, Vector3 degrees)
    {
        if (_skeleton is null)
        {
            return;
        }

        var index = _skeleton.FindBone(boneName);
        if (index < 0)
        {
            return;
        }

        var extra = Quaternion.FromEuler(new Vector3(
            Mathf.DegToRad(degrees.X),
            Mathf.DegToRad(degrees.Y),
            Mathf.DegToRad(degrees.Z)));
        var rest = _skeleton.GetBoneRest(index).Basis.GetRotationQuaternion();
        var clipWritesRotation = ClipWritesBoneRotation(boneName);
        _skeleton.SetBonePoseRotation(
            index,
            ShieldGuardRotation(
                _skeleton.GetBonePoseRotation(index),
                rest,
                extra,
                clipWritesRotation));
    }

    /// <summary>
    /// Builds one shield-guard bone rotation. Idle, walk, and Brakk's attack
    /// leave Shoulder.L without a rotation track, so the offset starts from
    /// rest on those clips. Starting from the previous pose would spin the
    /// shoulder every frame and tear the chest away from the legs.
    /// </summary>
    internal static Quaternion ShieldGuardRotation(
        Quaternion currentPose,
        Quaternion restPose,
        Quaternion extra,
        bool clipWritesRotation)
    {
        var basis = clipWritesRotation ? currentPose : restPose;
        return (basis * extra).Normalized();
    }

    private bool ClipWritesBoneRotation(string boneName)
    {
        if (_player is null)
        {
            return false;
        }

        var clip = _player.CurrentAnimation;
        if (string.IsNullOrEmpty(clip))
        {
            return false;
        }

        var animation = _player.GetAnimation(clip);
        var suffix = ":" + boneName;
        for (var track = 0; track < animation.GetTrackCount(); track++)
        {
            if (animation.TrackGetType(track) != Animation.TrackType.Rotation3D)
            {
                continue;
            }

            if (animation.TrackGetPath(track).ToString().EndsWith(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Mixes the team color with white so an untextured pack material stays visible.
    /// Living and dead bodies stay fully opaque.
    /// </summary>
    internal static Color ReadableTint(Color tint)
    {
        var mixed = Colors.White.Lerp(tint, TeamTintMix);
        return new Color(mixed.R, mixed.G, mixed.B, 1f);
    }

    /// <summary>
    /// Held sword, staff, and bow materials keep more of the pack texture.
    /// </summary>
    internal static bool IsHeldWeapon(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        return name.Contains("Sword", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Staff", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Bow", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Lifts dark Quaternius texels, then multiplies by a team color mixed toward white.
    /// The live body uses the same weights in character_team.gdshader.
    /// Costume contrast stays, and the body still reads green, blue, or red.
    /// Held weapons keep more pack color and take a stronger lift so the staff and bow stay visible.
    /// </summary>
    internal static Color ReadableAlbedo(Color texture, Color team, bool weapon = false)
    {
        var gamma = weapon ? WeaponLiftGamma : LiftGamma;
        var gain = weapon ? WeaponGain : BodyGain;
        var teamMix = weapon ? WeaponTeamMix : BodyTeamMix;
        var lifted = new Color(
            Math.Clamp(MathF.Pow(Math.Clamp(texture.R, 0f, 1f), gamma) * gain, 0f, 1f),
            Math.Clamp(MathF.Pow(Math.Clamp(texture.G, 0f, 1f), gamma) * gain, 0f, 1f),
            Math.Clamp(MathF.Pow(Math.Clamp(texture.B, 0f, 1f), gamma) * gain, 0f, 1f),
            1f);
        var tint = Colors.White.Lerp(team, teamMix);
        return new Color(
            Math.Clamp(lifted.R * tint.R, 0f, 1f),
            Math.Clamp(lifted.G * tint.G, 0f, 1f),
            Math.Clamp(lifted.B * tint.B, 0f, 1f),
            1f);
    }

    private static void PreparePackMaterial(StandardMaterial3D material)
    {
        material.VertexColorUseAsAlbedo = false;
        material.EmissionEnabled = false;
        material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        material.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        material.Transparency = BaseMaterial3D.TransparencyEnum.Disabled;
        material.AlbedoColor = Colors.White;
    }

    private static ShaderMaterial? TeamMaterial(StandardMaterial3D prepared, bool weapon)
    {
        if (prepared.AlbedoTexture is null)
        {
            return null;
        }

        var shader = LoadTeamShader();
        if (shader is null)
        {
            return null;
        }

        var material = new ShaderMaterial { Shader = shader };
        material.SetShaderParameter("albedo_tex", prepared.AlbedoTexture);
        material.SetShaderParameter("team_color", Colors.White);
        material.SetShaderParameter("team_mix", weapon ? WeaponTeamMix : BodyTeamMix);
        material.SetShaderParameter("lift_gamma", weapon ? WeaponLiftGamma : LiftGamma);
        material.SetShaderParameter("body_gain", weapon ? WeaponGain : BodyGain);
        material.SetShaderParameter("clip_sight", false);
        return material;
    }

    private static Shader? LoadTeamShader()
    {
        if (_teamShader is not null)
        {
            return _teamShader;
        }

        if (!ResourceLoader.Exists(TeamShaderPath))
        {
            return null;
        }

        _teamShader = GD.Load<Shader>(TeamShaderPath);
        return _teamShader;
    }

    private void ApplyTint(Color tint)
    {
        if (_model is null)
        {
            return;
        }

        TintNode(_model, tint);
    }

    private static void TintNode(Node node, Color tint)
    {
        if (node is MeshInstance3D mesh)
        {
            var count = mesh.GetSurfaceOverrideMaterialCount();
            if (count == 0 && mesh.Mesh is not null)
            {
                count = mesh.Mesh.GetSurfaceCount();
            }

            for (var surface = 0; surface < count; surface++)
            {
                var material = mesh.GetActiveMaterial(surface);
                if (material is ShaderMaterial shader)
                {
                    shader.SetShaderParameter("team_color", tint);
                    continue;
                }

                if (material is StandardMaterial3D standard)
                {
                    var copy = (StandardMaterial3D)standard.Duplicate();
                    PreparePackMaterial(copy);
                    copy.AlbedoColor = ReadableTint(tint);
                    mesh.SetSurfaceOverrideMaterial(surface, copy);
                }
            }
        }

        foreach (var child in node.GetChildren())
        {
            TintNode(child, tint);
        }
    }

    private void ClearModel()
    {
        _model?.QueueFree();
        _model = null;
        _player = null;
        _skeleton = null;
        _bodyPath = null;
        _playing = null;
        _tint = null;
        _seenCombat = false;
        _lastAttackCount = 0;
        _lastRmb = 0;
        _lastCharges = 0;
        _action = ClipAction.None;
        _overlayWalk = false;
        _walkTime = 0;
        _locomotion.Reset();
    }

    private static Skeleton3D? FindSkeleton(Node? node)
    {
        if (node is null)
        {
            return null;
        }

        if (node is Skeleton3D skeleton)
        {
            return skeleton;
        }

        foreach (var child in node.GetChildren())
        {
            var found = FindSkeleton(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static AnimationPlayer? FindPlayer(Node node)
    {
        if (node is AnimationPlayer player)
        {
            return player;
        }

        foreach (var child in node.GetChildren())
        {
            var found = FindPlayer(child);
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    private static float MeasureHeight(Node3D model)
    {
        return MeasureBounds(model)?.Height ?? 0;
    }

    private static ModelBounds? MeasureBounds(Node3D model)
    {
        var boxes = new List<Aabb>();
        CollectAabb(model, Transform3D.Identity, boxes);
        if (boxes.Count == 0)
        {
            return null;
        }

        var merged = boxes[0];
        for (var i = 1; i < boxes.Count; i++)
        {
            merged = merged.Merge(boxes[i]);
        }

        return new ModelBounds(merged.Position.Y, merged.Size.Y);
    }

    private static void CollectAabb(Node node, Transform3D parent, List<Aabb> boxes)
    {
        var transform = parent;
        if (node is Node3D spatial)
        {
            transform = parent * spatial.Transform;
        }

        if (node is MeshInstance3D mesh && mesh.Mesh is not null && mesh.Mesh.GetSurfaceCount() > 0)
        {
            boxes.Add(transform * mesh.Mesh.GetAabb());
        }

        foreach (var child in node.GetChildren())
        {
            CollectAabb(child, transform, boxes);
        }
    }

    private void AdvanceWalkTime(double delta)
    {
        if (_player is not null
            && _playing == CharacterClipFallback.WalkClip
            && _player.IsPlaying())
        {
            _walkTime = _player.CurrentAnimationPosition;
            return;
        }

        _walkTime += delta;
        var length = WalkClipLength();
        if (length > 0.0001)
        {
            _walkTime %= length;
        }
    }

    private void ApplyWalkLegs()
    {
        if (_player is null || _skeleton is null)
        {
            return;
        }

        var walk = CharacterClipFallback.ResolveClip(CharacterClipFallback.WalkClip, LoadedClipNames());
        if (walk is null || walk != CharacterClipFallback.WalkClip)
        {
            return;
        }

        var full = FullClipName(walk);
        if (full is null)
        {
            return;
        }

        var clip = _player.GetAnimation(full);
        var length = clip.Length;
        var time = length > 0.0001 ? _walkTime % length : 0;
        for (var track = 0; track < clip.GetTrackCount(); track++)
        {
            var bone = BoneName(clip.TrackGetPath(track));
            if (!CharacterPlayback.IsLocomotionBone(bone))
            {
                continue;
            }

            var index = _skeleton.FindBone(bone);
            if (index < 0)
            {
                continue;
            }

            switch (clip.TrackGetType(track))
            {
                case Animation.TrackType.Rotation3D:
                    _skeleton.SetBonePoseRotation(index, clip.RotationTrackInterpolate(track, time));
                    break;
                case Animation.TrackType.Position3D:
                    _skeleton.SetBonePosePosition(index, clip.PositionTrackInterpolate(track, time));
                    break;
                case Animation.TrackType.Scale3D:
                    _skeleton.SetBonePoseScale(index, clip.ScaleTrackInterpolate(track, time));
                    break;
            }
        }
    }

    private double WalkClipLength()
    {
        var walk = CharacterClipFallback.ResolveClip(CharacterClipFallback.WalkClip, LoadedClipNames());
        return walk is null ? 0 : AnimationLength(walk);
    }

    private static string BoneName(NodePath path)
    {
        if (path.GetSubNameCount() > 0)
        {
            return path.GetSubName(path.GetSubNameCount() - 1);
        }

        return CharacterPlayback.BoneNameFromTrackPath(path.ToString());
    }

    private readonly record struct ModelBounds(float MinY, float Height);

    private enum ClipAction
    {
        None,
        Attack,
        Death,
        DeathHold,
    }
}
