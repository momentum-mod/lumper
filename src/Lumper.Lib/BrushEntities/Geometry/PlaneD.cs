namespace Lumper.Lib.BrushEntities.Geometry;

using System.Globalization;

/// <summary>
/// A double-precision plane: the points p with <c>Normal · p = Dist</c>. The front is the side the normal points to.
/// </summary>
public readonly record struct PlaneD(Vec3d Normal, double Dist)
{
    /// <summary>
    /// The plane through three points, facing the side from which they run clockwise. Hammer writes brush side
    /// points in that order, so the normal points out of the brush.
    /// </summary>
    /// <returns>The plane, or null if the points are on one line</returns>
    public static PlaneD? FromPoints(Vec3d p0, Vec3d p1, Vec3d p2)
    {
        Vec3d normal = Vec3d.Cross(p0 - p1, p2 - p1).Normalize();
        if (normal == Vec3d.Zero)
            return null;

        return new PlaneD(normal, Vec3d.Dot(p0, normal));
    }

    /// <summary>Signed distance of a point: positive in front, negative behind.</summary>
    public double DistanceTo(Vec3d point)
    {
        return Vec3d.Dot(Normal, point) - Dist;
    }

    /// <summary>The same plane facing the other way.</summary>
    public static PlaneD operator -(PlaneD plane) => new(-plane.Normal, -plane.Dist);

    /// <summary>The plane moved by an offset.</summary>
    public PlaneD Translate(Vec3d offset)
    {
        return new PlaneD(Normal, Dist + Vec3d.Dot(Normal, offset));
    }

    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Normal} {Dist}");
    }
}
