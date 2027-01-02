using Antrax.Client;
using Godot;

namespace Antrax.UnitTests;

public sealed class WallFaceShadeTests
{
    [Fact]
    public void TopIsLightestAndTheTwoSidesDiffer()
    {
        Assert.True(WallFaceShade.Luma(WallFaceShade.Top) > WallFaceShade.Luma(WallFaceShade.SideEastWest) + 0.08f);
        Assert.True(WallFaceShade.Luma(WallFaceShade.SideEastWest) > WallFaceShade.Luma(WallFaceShade.SideNorthSouth) + 0.08f);
        Assert.InRange(WallFaceShade.BaseGray.R, 0.20f, 0.24f);
        Assert.Equal(WallFaceShade.BaseGray.R, WallFaceShade.BaseGray.G);
        Assert.True(WallFaceShade.BaseGray.B > WallFaceShade.BaseGray.R);
        AssertSameGrayFamily(WallFaceShade.Top);
        AssertSameGrayFamily(WallFaceShade.SideEastWest);
        AssertSameGrayFamily(WallFaceShade.SideNorthSouth);
    }

    [Fact]
    public void FaceNormalsPickTheSettledShades()
    {
        Assert.Equal(WallFaceShade.Top, WallFaceShade.ColorForNormal(Vector3.Up));
        Assert.Equal(WallFaceShade.Top, WallFaceShade.ColorForNormal(Vector3.Down));
        Assert.Equal(WallFaceShade.SideEastWest, WallFaceShade.ColorForNormal(Vector3.Right));
        Assert.Equal(WallFaceShade.SideEastWest, WallFaceShade.ColorForNormal(Vector3.Left));
        Assert.Equal(WallFaceShade.SideNorthSouth, WallFaceShade.ColorForNormal(Vector3.Back));
        Assert.Equal(WallFaceShade.SideNorthSouth, WallFaceShade.ColorForNormal(Vector3.Forward));
        Assert.NotEqual(
            WallFaceShade.ColorForNormal(Vector3.Right),
            WallFaceShade.ColorForNormal(Vector3.Back));
    }

    [Fact]
    public void EveryDrawnWallUsesTheSameFaceShadedMaterial()
    {
        var root = FindRepoRoot();
        var arena = File.ReadAllText(Path.Combine(root, "client", "scripts", "ArenaPlay.cs"));
        Assert.Contains("var wallColor = WallFaceShade.BaseGray;", arena, StringComparison.Ordinal);
        Assert.Contains("CreateWall(\"wall-west\"", arena, StringComparison.Ordinal);
        Assert.Contains("CreateWall(\"wall-east\"", arena, StringComparison.Ordinal);
        Assert.Contains("CreateWall(\"wall-south\"", arena, StringComparison.Ordinal);
        Assert.Contains("CreateWall(\"wall-north\"", arena, StringComparison.Ordinal);
        Assert.Contains("foreach (var wall in ArenaMap.ShellWalls)", arena, StringComparison.Ordinal);
        Assert.Contains("foreach (var wall in ArenaMap.InteriorWalls)", arena, StringComparison.Ordinal);
        Assert.Contains("mesh.MaterialOverride = WallSightDraw.FadeMaterial();", arena, StringComparison.Ordinal);
        Assert.Contains("WallSightDraw.ApplyFade(material, between);", arena, StringComparison.Ordinal);
        Assert.DoesNotContain("StandardMaterial3D { AlbedoColor = wallColor }", arena, StringComparison.Ordinal);
        Assert.DoesNotContain("CutawayMaterial", arena, StringComparison.Ordinal);

        var draw = File.ReadAllText(Path.Combine(root, "client", "scripts", "WallSightDraw.cs"));
        Assert.Contains("material.SetShaderParameter(\"top_color\", WallFaceShade.Top);", draw, StringComparison.Ordinal);
        Assert.Contains("material.SetShaderParameter(\"side_east_west_color\", WallFaceShade.SideEastWest);", draw, StringComparison.Ordinal);
        Assert.Contains("material.SetShaderParameter(\"side_north_south_color\", WallFaceShade.SideNorthSouth);", draw, StringComparison.Ordinal);
    }

    [Fact]
    public void WallShaderShadesFacesWithoutATextureOrEdgeLines()
    {
        var root = FindRepoRoot();
        var shader = File.ReadAllText(Path.Combine(root, "client", "shaders", "wall_fade.gdshader"));
        Assert.False(File.Exists(Path.Combine(root, "client", "shaders", "wall_cutaway.gdshader")));
        Assert.Contains("uniform vec4 top_color : source_color = vec4(0.40, 0.40, 0.43, 1.0);", shader, StringComparison.Ordinal);
        Assert.Contains("uniform vec4 side_east_west_color : source_color = vec4(0.26, 0.26, 0.28, 1.0);", shader, StringComparison.Ordinal);
        Assert.Contains("uniform vec4 side_north_south_color : source_color = vec4(0.12, 0.12, 0.14, 1.0);", shader, StringComparison.Ordinal);
        Assert.Contains("ALBEDO = face_shade(world_normal);", shader, StringComparison.Ordinal);
        Assert.Contains("unshaded, shadows_disabled, specular_disabled", shader, StringComparison.Ordinal);
        Assert.Contains("uniform bool fade = false;", shader, StringComparison.Ordinal);
        Assert.Contains("ALPHA = fade ? fade_alpha : 1.0;", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("sampler2D", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("texture(", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("edge", shader, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("cutaway", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("discard", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("hole_radius", shader, StringComparison.Ordinal);
    }

    private static void AssertSameGrayFamily(Color color)
    {
        Assert.Equal(color.R, color.G);
        Assert.True(color.B > color.R);
        Assert.InRange(color.B - color.R, 0.01f, 0.04f);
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
}
