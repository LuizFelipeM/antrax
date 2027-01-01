namespace Antrax.Client;

/// <summary>
/// Locomotion and attack playback choice. Walk stays on while the drawn pose
/// is still catching up between snapshots. A moving attack keeps the walk cycle
/// on the legs. Idle clip names stay with <see cref="CharacterClipFallback"/>.
/// </summary>
internal static class CharacterPlayback
{
    public const double WalkMoveMeters = 0.02;
    public const double WalkHoldSeconds = 0.12;

    public static CharacterPlaybackMode Choose(bool dead, bool attacking, bool moving)
    {
        if (dead)
        {
            return CharacterPlaybackMode.Death;
        }

        if (attacking && moving)
        {
            return CharacterPlaybackMode.WalkAttack;
        }

        if (attacking)
        {
            return CharacterPlaybackMode.Attack;
        }

        return moving ? CharacterPlaybackMode.Walk : CharacterPlaybackMode.Idle;
    }

    /// <summary>
    /// Bones that keep the walk cycle while an attack plays on the upper body.
    /// </summary>
    public static bool IsLocomotionBone(string boneName)
    {
        if (string.IsNullOrEmpty(boneName))
        {
            return false;
        }

        return boneName is "Root" or "Hips"
            || boneName.StartsWith("UpperLeg", StringComparison.Ordinal)
            || boneName.StartsWith("LowerLeg", StringComparison.Ordinal)
            || boneName.StartsWith("Foot", StringComparison.Ordinal)
            || boneName.StartsWith("Toe", StringComparison.Ordinal)
            || boneName.StartsWith("PoleTarget", StringComparison.Ordinal);
    }

    public static string BoneNameFromTrackPath(string trackPath)
    {
        if (string.IsNullOrEmpty(trackPath))
        {
            return "";
        }

        var colon = trackPath.LastIndexOf(':');
        return colon >= 0 && colon < trackPath.Length - 1
            ? trackPath[(colon + 1)..]
            : trackPath;
    }
}

internal enum CharacterPlaybackMode
{
    Idle,
    Walk,
    Attack,
    WalkAttack,
    Death,
}

/// <summary>
/// Holds walk across frames whose drawn position does not change, such as the
/// local body sitting on the latest snapshot between arena ticks.
/// </summary>
internal sealed class CharacterLocomotion
{
    private double? _lastX;
    private double? _lastY;
    private double _secondsSinceMove = double.PositiveInfinity;

    public bool Moving => _secondsSinceMove <= CharacterPlayback.WalkHoldSeconds;

    public void Reset()
    {
        _lastX = null;
        _lastY = null;
        _secondsSinceMove = double.PositiveInfinity;
    }

    public void Advance(double deltaSeconds)
    {
        if (deltaSeconds <= 0 || double.IsPositiveInfinity(_secondsSinceMove))
        {
            return;
        }

        _secondsSinceMove += deltaSeconds;
    }

    public void ObservePosition(double x, double y)
    {
        if (_lastX is { } lastX
            && _lastY is { } lastY
            && Distance(lastX, lastY, x, y) > CharacterPlayback.WalkMoveMeters)
        {
            _secondsSinceMove = 0;
        }

        _lastX = x;
        _lastY = y;
    }

    private static double Distance(double fromX, double fromY, double toX, double toY)
    {
        var dx = toX - fromX;
        var dy = toY - fromY;
        return Math.Sqrt((dx * dx) + (dy * dy));
    }
}
