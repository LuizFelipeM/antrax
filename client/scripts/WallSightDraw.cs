using Antrax.Protocol;
using Godot;

namespace Antrax.Client;

/// <summary>
/// Uploads Kiln view walls and the current sight origin onto client materials.
/// </summary>
internal static class WallSightDraw
{
    internal const string ClipShaderPath = "res://shaders/sight_clip.gdshader";
    internal const string OverlayShaderPath = "res://shaders/sight_overlay.gdshader";
    internal const string FadeShaderPath = "res://shaders/wall_fade.gdshader";

    /// <summary>
    /// Mostly see-through camera-wall fade. The wall stays faintly visible.
    /// </summary>
    internal const float FadeAlpha = 0.25f;

    private static Shader? _clipShader;
    private static Shader? _overlayShader;
    private static Shader? _fadeShader;
    private static Godot.Collections.Array<Vector4>? _wallValues;

    public static ShaderMaterial FadeMaterial()
    {
        var material = new ShaderMaterial { Shader = LoadFadeShader() };
        material.SetShaderParameter("top_color", WallFaceShade.Top);
        material.SetShaderParameter("side_east_west_color", WallFaceShade.SideEastWest);
        material.SetShaderParameter("side_north_south_color", WallFaceShade.SideNorthSouth);
        material.SetShaderParameter("fade", false);
        material.SetShaderParameter("fade_alpha", FadeAlpha);
        return material;
    }

    public static ShaderMaterial ClipMaterial(Color color, bool noDepthTest, bool transparent)
    {
        var material = new ShaderMaterial { Shader = noDepthTest ? LoadOverlayShader() : LoadClipShader() };
        material.SetShaderParameter("albedo_color", color);
        material.SetShaderParameter("use_texture", false);
        material.SetShaderParameter("clip_sight", false);
        ApplyWalls(material);
        if (transparent)
        {
            material.RenderPriority = 1;
        }

        return material;
    }

    public static void ApplySight(ShaderMaterial material, SightOrigin origin, bool clip)
    {
        ApplyWalls(material);
        material.SetShaderParameter("clip_sight", clip && !origin.Full);
        material.SetShaderParameter("viewer_xz", new Vector2((float)origin.X, (float)origin.Y));
    }

    public static void ApplySight(Material? material, SightOrigin origin, bool clip)
    {
        if (material is ShaderMaterial shader)
        {
            ApplySight(shader, origin, clip);
        }
    }

    public static void ApplyFade(ShaderMaterial material, bool enabled)
    {
        material.SetShaderParameter("fade", enabled);
        material.SetShaderParameter("fade_alpha", FadeAlpha);
    }

    /// <summary>
    /// True when this wall box sits on a camera ray to the local body.
    /// Other walls stay opaque.
    /// </summary>
    public static bool WallSitsBetweenCameraAndLocal(
        Vector3 camera,
        Vector3 localFeet,
        Vector3 wallCenter,
        Vector3 wallSize)
    {
        var half = wallSize * 0.5f;
        var min = wallCenter - half;
        var max = wallCenter + half;
        foreach (var target in LocalBodySamples(localFeet))
        {
            if (SegmentHitsBox(camera, target, min, max))
            {
                return true;
            }
        }

        return false;
    }

    public static void ApplyNodeSight(Node node, SightOrigin origin, bool clip)
    {
        if (node is MeshInstance3D mesh)
        {
            ApplyMeshSight(mesh, origin, clip);
        }

        foreach (var child in node.GetChildren())
        {
            ApplyNodeSight(child, origin, clip);
        }
    }

    public static void ApplyMeshSight(MeshInstance3D mesh, SightOrigin origin, bool clip)
    {
        if (mesh.MaterialOverride is not null)
        {
            mesh.MaterialOverride = EnsureClipMaterial(mesh.MaterialOverride);
            ApplySight(mesh.MaterialOverride, origin, clip);
            return;
        }

        var count = mesh.GetSurfaceOverrideMaterialCount();
        if (count == 0 && mesh.Mesh is not null)
        {
            count = mesh.Mesh.GetSurfaceCount();
        }

        for (var surface = 0; surface < count; surface++)
        {
            var material = mesh.GetActiveMaterial(surface);
            if (material is null)
            {
                continue;
            }

            var clipMaterial = EnsureClipMaterial(material);
            mesh.SetSurfaceOverrideMaterial(surface, clipMaterial);
            ApplySight(clipMaterial, origin, clip);
        }
    }

    private static Material EnsureClipMaterial(Material material)
    {
        if (material is ShaderMaterial shader)
        {
            if (shader.Shader is null)
            {
                shader.Shader = LoadClipShader();
            }

            ApplyWalls(shader);
            return shader;
        }

        if (material is StandardMaterial3D standard)
        {
            var clip = ClipMaterial(
                standard.AlbedoColor,
                standard.NoDepthTest,
                standard.Transparency != BaseMaterial3D.TransparencyEnum.Disabled);
            if (standard.AlbedoTexture is not null)
            {
                clip.SetShaderParameter("use_texture", true);
                clip.SetShaderParameter("albedo_tex", standard.AlbedoTexture);
            }

            return clip;
        }

        return material;
    }

    private static void ApplyWalls(ShaderMaterial material)
    {
        material.SetShaderParameter("wall_count", WallSight.ViewWalls.Count);
        material.SetShaderParameter("walls", WallValues());
    }

    private static Godot.Collections.Array<Vector4> WallValues()
    {
        if (_wallValues is not null)
        {
            return _wallValues;
        }

        var values = new Godot.Collections.Array<Vector4>();
        foreach (var wall in WallSight.ViewWalls)
        {
            values.Add(new Vector4((float)wall.MinX, (float)wall.MaxX, (float)wall.MinY, (float)wall.MaxY));
        }

        while (values.Count < WallSight.MaxShaderWalls)
        {
            values.Add(Vector4.Zero);
        }

        _wallValues = values;
        return values;
    }

    private static Shader LoadClipShader()
    {
        return _clipShader ??= GD.Load<Shader>(ClipShaderPath);
    }

    private static Shader LoadOverlayShader()
    {
        return _overlayShader ??= GD.Load<Shader>(OverlayShaderPath);
    }

    private static Shader LoadFadeShader()
    {
        return _fadeShader ??= GD.Load<Shader>(FadeShaderPath);
    }

    private static Vector3[] LocalBodySamples(Vector3 localFeet)
    {
        var radius = ArenaCamera.BodyRadius;
        var midY = ArenaCamera.BodyHeight * 0.5f;
        var samples = new Vector3[11];
        samples[0] = localFeet + new Vector3(0f, 0.05f, 0f);
        samples[1] = localFeet + new Vector3(0f, midY, 0f);
        samples[2] = localFeet + new Vector3(0f, ArenaCamera.BodyHeight, 0f);
        for (var i = 0; i < 8; i++)
        {
            var angle = (Mathf.Tau * i) / 8f;
            samples[3 + i] = localFeet + new Vector3(Mathf.Cos(angle) * radius, midY, Mathf.Sin(angle) * radius);
        }

        return samples;
    }

    private static bool SegmentHitsBox(Vector3 from, Vector3 to, Vector3 min, Vector3 max)
    {
        var dir = to - from;
        var tMin = 0f;
        var tMax = 1f;
        if (!ClipAxis(from.X, dir.X, min.X, max.X, ref tMin, ref tMax)
            || !ClipAxis(from.Y, dir.Y, min.Y, max.Y, ref tMin, ref tMax)
            || !ClipAxis(from.Z, dir.Z, min.Z, max.Z, ref tMin, ref tMax))
        {
            return false;
        }

        return tMax >= 0f && tMin <= 1f && tMin < 0.999f;
    }

    private static bool ClipAxis(float origin, float dir, float lo, float hi, ref float tMin, ref float tMax)
    {
        if (Mathf.Abs(dir) < 0.0000001f)
        {
            return origin >= lo && origin <= hi;
        }

        var a = (lo - origin) / dir;
        var b = (hi - origin) / dir;
        tMin = Mathf.Max(tMin, Mathf.Min(a, b));
        tMax = Mathf.Min(tMax, Mathf.Max(a, b));
        return tMin <= tMax;
    }
}
