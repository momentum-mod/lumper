namespace Lumper.Lib.BrushEntities.Geometry;

using System.Globalization;

/// <summary>A double-precision 3D vector. Brush geometry is computed in doubles and written to the BSP as floats.</summary>
public readonly record struct Vec3d(double X, double Y, double Z)
{
    public static readonly Vec3d Zero = new(0, 0, 0);

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"({X} {Y} {Z})");
    }
}
