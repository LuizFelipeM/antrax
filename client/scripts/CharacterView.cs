using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Draws one KayKit body, turns it toward aim, and plays idle, walk, attack, or death.
/// Root motion stays off. The server pose stays the node position.
/// </summary>
internal sealed partial class CharacterView : Node3D
{
    private const float WalkMoveMeters = 0.02f;

    private Node3D? _model;
    private AnimationPlayer? _player;
    private string? _characterId;
    private double? _lastX;
    private double? _lastY;
    private string? _playing;
    private Color? _tint;
    private bool _seenCombat;
    private int _lastAttackCount;
    private double _lastRmb;
    private int _lastCharges;
    private ClipAction _action;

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

        ScaleToBodyHeight();
        AttachWeapons(characterId);
        AttachClips();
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

        if (dead)
        {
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

            if (_action != ClipAction.Attack)
            {
                PlayLocomotion(x, y);
            }
        }

        _lastX = x;
        _lastY = y;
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
        return true;
    }

    private void AttachWeapons(string? characterId)
    {
        var skeleton = FindSkeleton(_model);
        if (skeleton is null)
        {
            return;
        }

        var paths = CharacterClipFallback.WeaponPaths(characterId);
        var bones = CharacterClipFallback.WeaponBones(characterId);
        for (var i = 0; i < paths.Count && i < bones.Count; i++)
        {
            if (!ResourceLoader.Exists(paths[i]))
            {
                continue;
            }

            var packed = GD.Load<PackedScene>(paths[i]);
            if (packed is null)
            {
                continue;
            }

            var hold = new BoneAttachment3D { BoneName = bones[i] };
            skeleton.AddChild(hold);
            hold.AddChild(packed.Instantiate<Node3D>());
        }
    }

    private void AttachClips()
    {
        if (_model is null)
        {
            return;
        }

        _player = new AnimationPlayer { Name = "CharacterClips" };
        _model.AddChild(_player);
        _player.AnimationFinished += OnClipFinished;
        var library = new AnimationLibrary();
        foreach (var path in CharacterClipFallback.AnimationLibraryPaths)
        {
            CopyClips(path, library);
        }

        _player.AddAnimationLibrary("", library);
    }

    private static void CopyClips(string path, AnimationLibrary library)
    {
        if (!ResourceLoader.Exists(path))
        {
            return;
        }

        var packed = GD.Load<PackedScene>(path);
        if (packed is null)
        {
            return;
        }

        var root = packed.Instantiate();
        var source = FindPlayer(root);
        if (source is null)
        {
            root.QueueFree();
            return;
        }

        foreach (var libraryName in source.GetAnimationLibraryList())
        {
            var sourceLibrary = source.GetAnimationLibrary(libraryName);
            foreach (var animationName in sourceLibrary.GetAnimationList())
            {
                if (library.HasAnimation(animationName))
                {
                    continue;
                }

                var clip = (Animation)sourceLibrary.GetAnimation(animationName).Duplicate();
                if (CharacterClipFallback.ShouldLoop(animationName))
                {
                    clip.LoopMode = Animation.LoopModeEnum.Linear;
                }

                library.AddAnimation(animationName, clip);
            }
        }

        root.QueueFree();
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

    private void FaceAim(double x, double y, double aimX, double aimY)
    {
        var dx = (float)(aimX - x);
        var dz = (float)(aimY - y);
        if ((dx * dx) + (dz * dz) < 0.0001f)
        {
            return;
        }

        Rotation = new Vector3(0, Mathf.Atan2(dx, dz), 0);
    }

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
        var length = _player.GetAnimation(clip).Length;
        _player.SpeedScale = (float)CharacterClipFallback.AttackSpeed(length, window);
        _player.Play(clip);
        _playing = clip;
        _action = ClipAction.Attack;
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

        _player.Play(clip);
        _playing = clip;
        _action = ClipAction.Death;
    }

    private void OnClipFinished(StringName animationName)
    {
        if (_player is null)
        {
            return;
        }

        if (_action == ClipAction.Death)
        {
            var hold = CharacterClipFallback.ResolveClip(
                CharacterClipFallback.DeathHoldFor(animationName.ToString()),
                LoadedClipNames());
            if (hold is null)
            {
                _player.Stop(true);
                _playing = null;
            }
            else
            {
                _player.Play(hold);
                _playing = hold;
            }

            _action = ClipAction.DeathHold;
            return;
        }

        if (_action == ClipAction.Attack && animationName.ToString() == _playing)
        {
            _action = ClipAction.None;
            _playing = null;
            _player.SpeedScale = 1;
        }
    }

    private void PlayLocomotion(double x, double y)
    {
        if (_player is null)
        {
            return;
        }

        var available = LoadedClipNames();
        var moving = _lastX is { } lastX
            && _lastY is { } lastY
            && Distance(lastX, lastY, x, y) > WalkMoveMeters;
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
            _player.Play(clip);
            _playing = clip;
        }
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
            names.Add(animation);
        }

        return names;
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
                if (material is StandardMaterial3D standard)
                {
                    var copy = (StandardMaterial3D)standard.Duplicate();
                    copy.AlbedoColor = tint;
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
        _playing = null;
        _lastX = null;
        _lastY = null;
        _tint = null;
        _seenCombat = false;
        _lastAttackCount = 0;
        _lastRmb = 0;
        _lastCharges = 0;
        _action = ClipAction.None;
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
        var boxes = new List<Aabb>();
        CollectAabb(model, Transform3D.Identity, boxes);
        if (boxes.Count == 0)
        {
            return 0;
        }

        var merged = boxes[0];
        for (var i = 1; i < boxes.Count; i++)
        {
            merged = merged.Merge(boxes[i]);
        }

        return merged.Size.Y;
    }

    private static void CollectAabb(Node node, Transform3D parent, List<Aabb> boxes)
    {
        var transform = parent;
        if (node is Node3D spatial)
        {
            transform = parent * spatial.Transform;
        }

        if (node is MeshInstance3D mesh && mesh.Mesh is not null)
        {
            boxes.Add(transform * mesh.Mesh.GetAabb());
        }

        foreach (var child in node.GetChildren())
        {
            CollectAabb(child, transform, boxes);
        }
    }

    private static double Distance(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }

    private enum ClipAction
    {
        None,
        Attack,
        Death,
        DeathHold,
    }
}
