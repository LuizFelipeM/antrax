using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Match camera: 45 degrees yaw, 36 degrees down, height 21.5 meters.
/// The view stays 13.25 meters tall, halfway between the earlier 18 m view
/// and the closer 8.5 m view. Follow, mouse lean, and edge visibility stay.
/// Semi-fixed follow offsets the view from the cursor's screen position in the
/// character-centered view, up to where the whole character body stays on one edge.
/// </summary>
public static class ArenaCamera
{
    public const float BodyRadius = 0.525f;
    public const float BodyHeight = 1.8f;
    public const float OverlayHeight = 2.2f;

    public static Vector3 WorldFromMap(double x, double y, double height = 0)
    {
        return new Vector3((float)x, (float)height, (float)y);
    }

    public static void ApplyIsometricPose(Camera3D camera, Vector3 lookAt)
    {
        camera.Projection = Camera3D.ProjectionType.Orthogonal;
        var yaw = Mathf.DegToRad((float)ArenaMap.CameraYawDegrees);
        var pitch = Mathf.DegToRad((float)ArenaMap.CameraPitchDownDegrees);
        var height = (float)ArenaMap.CameraHeightMeters;
        var horizontal = height / Mathf.Tan(pitch);
        var offset = new Vector3(Mathf.Sin(yaw) * horizontal, height, Mathf.Cos(yaw) * horizontal);
        camera.GlobalPosition = lookAt + offset;
        camera.LookAt(lookAt, Vector3.Up);
    }

    /// <summary>
    /// Places the camera for one frame. The offset depends only on the cursor's
    /// screen position, so the previous camera pose never feeds back into it.
    /// </summary>
    public static Vector3 SemiFixedLookAt(
        Camera3D camera,
        Vector3 character,
        Vector2 cursor,
        Vector2 viewportSize)
    {
        ApplyIsometricPose(camera, character);
        if (viewportSize.X < 1 || viewportSize.Y < 1 || !IsCharacterVisible(camera, character, viewportSize))
        {
            return character;
        }

        var center = viewportSize * 0.5f;
        var fromCenter = cursor - center;
        var reach = Mathf.Max(Mathf.Abs(fromCenter.X) / center.X, Mathf.Abs(fromCenter.Y) / center.Y);
        if (reach <= 0f)
        {
            return character;
        }

        var fraction = Mathf.Min(reach, 1f);
        var onScreen = center + (fromCenter / Mathf.Max(1f, reach));
        var toCursor = GroundPoint(camera, onScreen, character) - character;
        toCursor.Y = 0;
        if (toCursor.LengthSquared() < 0.0001f)
        {
            return character;
        }

        var direction = toCursor.Normalized();
        var limit = MaxOffset(camera, character, direction, viewportSize);
        var lookAt = character + (direction * (limit * fraction));
        ApplyIsometricPose(camera, lookAt);
        return lookAt;
    }

    /// <summary>
    /// Largest offset along a ground direction that keeps the whole body on screen.
    /// </summary>
    public static float MaxOffset(Camera3D camera, Vector3 character, Vector3 direction, Vector2 viewportSize)
    {
        var low = 0f;
        var high = camera.Size * 4f * Mathf.Max(1f, viewportSize.X / viewportSize.Y);
        for (var step = 0; step < 24; step++)
        {
            var mid = (low + high) * 0.5f;
            ApplyIsometricPose(camera, character + (direction * mid));
            if (IsCharacterVisible(camera, character, viewportSize))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        ApplyIsometricPose(camera, character + (direction * low));
        return low;
    }

    /// <summary>
    /// Ground point under a screen position through the camera's current pose.
    /// </summary>
    public static Vector3 GroundPoint(Camera3D camera, Vector2 screen, Vector3 fallback)
    {
        var from = camera.ProjectRayOrigin(screen);
        var direction = camera.ProjectRayNormal(screen);
        if (Mathf.Abs(direction.Y) < 0.0001f)
        {
            return fallback;
        }

        var t = -from.Y / direction.Y;
        return from + (direction * t);
    }

    public static Rect2 BodyScreenRect(Camera3D camera, Vector3 character)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        for (var corner = 0; corner < 8; corner++)
        {
            var point = character + new Vector3(
                (corner & 1) == 0 ? -BodyRadius : BodyRadius,
                (corner & 2) == 0 ? 0f : OverlayHeight,
                (corner & 4) == 0 ? -BodyRadius : BodyRadius);
            var screen = camera.UnprojectPosition(point);
            min = min.Min(screen);
            max = max.Max(screen);
        }

        return new Rect2(min, max - min);
    }

    public static bool IsCharacterVisible(Camera3D camera, Vector3 character, Vector2 viewportSize)
    {
        if (camera.IsPositionBehind(character))
        {
            return false;
        }

        var body = BodyScreenRect(camera, character);
        return body.Position.X >= 0
            && body.Position.Y >= 0
            && body.End.X <= viewportSize.X
            && body.End.Y <= viewportSize.Y;
    }

    public static bool CharacterOnEdge(Camera3D camera, Vector3 character, Vector2 viewportSize)
    {
        var body = BodyScreenRect(camera, character);
        const float edge = 2f;
        return body.Position.X <= edge
            || body.Position.Y <= edge
            || body.End.X >= viewportSize.X - edge
            || body.End.Y >= viewportSize.Y - edge;
    }
}
