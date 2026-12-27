using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Classic isometric camera: 45 degrees yaw, 30 degrees down, height 18 meters.
/// Semi-fixed follow moves toward the mouse until the character stays visible on one edge.
/// </summary>
public static class ArenaCamera
{
    public const string PlaceholderRejected = "placeholder";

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

    public static Vector3 SemiFixedLookAt(
        Camera3D camera,
        Vector3 character,
        Vector3 mouseWorld,
        Vector2 viewportSize)
    {
        ApplyIsometricPose(camera, character);
        if (!IsCharacterVisible(camera, character, viewportSize))
        {
            return character;
        }

        var toMouse = mouseWorld - character;
        toMouse.Y = 0;
        if (toMouse.LengthSquared() < 0.0001f)
        {
            return character;
        }

        var direction = toMouse.Normalized();
        var low = 0f;
        var high = toMouse.Length();
        for (var step = 0; step < 18; step++)
        {
            var mid = (low + high) * 0.5f;
            var candidate = character + (direction * mid);
            ApplyIsometricPose(camera, candidate);
            if (IsCharacterVisible(camera, character, viewportSize))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        var lookAt = character + (direction * low);
        ApplyIsometricPose(camera, lookAt);
        return lookAt;
    }

    public static bool IsCharacterVisible(Camera3D camera, Vector3 character, Vector2 viewportSize)
    {
        if (camera.IsPositionBehind(character))
        {
            return false;
        }

        var screen = camera.UnprojectPosition(character);
        return screen.X >= 0
            && screen.Y >= 0
            && screen.X <= viewportSize.X
            && screen.Y <= viewportSize.Y;
    }

    public static bool CharacterOnEdge(Camera3D camera, Vector3 character, Vector2 viewportSize)
    {
        var screen = camera.UnprojectPosition(character);
        const float edge = 2f;
        return screen.X <= edge
            || screen.Y <= edge
            || screen.X >= viewportSize.X - edge
            || screen.Y >= viewportSize.Y - edge;
    }
}
