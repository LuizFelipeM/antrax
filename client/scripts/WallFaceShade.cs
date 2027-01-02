using Godot;

namespace Antrax.Client;

/// <summary>
/// Flat gray shades for each wall face. Top is lightest, east-west sides are
/// mid, and north-south sides are darkest, so edges, corners, and joined walls read.
/// </summary>
public static class WallFaceShade
{
    public static readonly Color Top = new(0.40f, 0.40f, 0.43f);
    public static readonly Color SideEastWest = new(0.26f, 0.26f, 0.28f);
    public static readonly Color SideNorthSouth = new(0.12f, 0.12f, 0.14f);
    public static readonly Color BaseGray = new(0.22f, 0.22f, 0.24f);

    public static Color ColorForNormal(Vector3 normal)
    {
        var axis = normal.Abs();
        if (axis.Y >= axis.X && axis.Y >= axis.Z)
        {
            return Top;
        }

        if (axis.X >= axis.Z)
        {
            return SideEastWest;
        }

        return SideNorthSouth;
    }

    public static float Luma(Color color)
    {
        return (0.2126f * color.R) + (0.7152f * color.G) + (0.0722f * color.B);
    }
}
