namespace Antrax.Protocol;

/// <summary>
/// One axis-aligned wall on the shared map, in meters.
/// </summary>
public readonly record struct MapBox(double MinX, double MaxX, double MinY, double MaxY)
{
    public double Width => MaxX - MinX;

    public double Depth => MaxY - MinY;

    public double CenterX => (MinX + MaxX) / 2;

    public double CenterY => (MinY + MaxY) / 2;
}
