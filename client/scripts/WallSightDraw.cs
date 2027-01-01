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
    internal const string CutawayShaderPath = "res://shaders/wall_cutaway.gdshader";
    internal const float CutawayRadius = CombatView.AimRingOuterRadius;
    internal const float CutawayHeight = ArenaCamera.OverlayHeight;

    private static Shader? _clipShader;
    private static Shader? _overlayShader;
    private static Shader? _cutawayShader;
    private static Godot.Collections.Array<Vector4>? _wallValues;

    public static ShaderMaterial CutawayMaterial(Color color)
    {
        var material = new ShaderMaterial { Shader = LoadCutawayShader() };
        material.SetShaderParameter("albedo_color", color);
        material.SetShaderParameter("cutaway", false);
        material.SetShaderParameter("hole_radius", CutawayRadius);
        material.SetShaderParameter("hole_height", CutawayHeight);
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

    public static void ApplyCutaway(ShaderMaterial material, Camera3D camera, Vector3 localFeet, bool enabled)
    {
        material.SetShaderParameter("cutaway", enabled);
        material.SetShaderParameter("camera_pos", camera.GlobalPosition);
        material.SetShaderParameter("local_feet", localFeet);
        material.SetShaderParameter("hole_radius", CutawayRadius);
        material.SetShaderParameter("hole_height", CutawayHeight);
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

    private static Shader LoadCutawayShader()
    {
        return _cutawayShader ??= GD.Load<Shader>(CutawayShaderPath);
    }
}
