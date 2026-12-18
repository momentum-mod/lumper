namespace Lumper.Lib.BrushEntities.Geometry;

using System;

/// <summary>
/// vbsp's plane snapping: normals within an epsilon of an axis become exactly axial, and distances within an
/// epsilon of an integer become that integer. Without it, rounding error in Hammer's plane points gives planes that
/// are almost, but not quite, the ones vbsp writes.
/// </summary>
public static class PlaneSnap
{
    /// <summary>A normal component this close to ±1 snaps the normal to that axis.</summary>
    public const double NormalEpsilon = 0.00001;

    /// <summary>A distance this close to an integer is rounded to it.</summary>
    public const double DistEpsilon = 0.01;

    /// <summary>Round half up, as vbsp does: 2.5 → 3, −2.5 → −2.</summary>
    public static double RoundInt(double value)
    {
        return Math.Floor(value + 0.5);
    }

    /// <summary>Snap a normal to the first axis it's within <see cref="NormalEpsilon"/> of.</summary>
    /// <returns>Whether the normal is axial now</returns>
    public static bool SnapVector(ref Vec3d normal)
    {
        for (int axis = 0; axis < 3; axis++)
        {
            double n = normal[axis];
            if (Math.Abs(n - 1) < NormalEpsilon || Math.Abs(n + 1) < NormalEpsilon)
            {
                normal = Axis(axis, n > 0 ? 1 : -1);
                return true;
            }
        }

        return false;
    }

    /// <summary>Snap the normal, then round the distance if it's close to an integer.</summary>
    public static PlaneD SnapPlane(PlaneD plane)
    {
        Vec3d normal = plane.Normal;
        _ = SnapVector(ref normal);
        return new PlaneD(normal, SnapDist(plane.Dist));
    }

    /// <summary>
    /// Snap a plane made from three points. If the normal snaps, the distance is taken again from the centroid of
    /// the points, so the plane turns around their middle instead of around the first point.
    /// </summary>
    /// <param name="snapAxialPlanes">Round the distance of axial planes to an integer however far off it is,
    /// as vbsp's <c>-snapaxial</c> option does</param>
    public static PlaneD SnapPlane(PlaneD plane, Vec3d p0, Vec3d p1, Vec3d p2, bool snapAxialPlanes = false)
    {
        Vec3d normal = plane.Normal;
        double dist = plane.Dist;

        if (SnapVector(ref normal))
        {
            dist = Vec3d.Dot(normal, (p0 + p1 + p2) / 3);
            if (snapAxialPlanes)
                dist = RoundInt(dist);
        }

        return new PlaneD(normal, SnapDist(dist));
    }

    /// <summary>
    /// The plane of a VMF brush side, as vbsp makes it: through the three points, snapped with them, then snapped
    /// again when it's added to the map's plane list.
    /// </summary>
    /// <returns>The plane, or null if the points are on one line</returns>
    public static PlaneD? FromSidePoints(Vec3d p0, Vec3d p1, Vec3d p2, bool snapAxialPlanes = false)
    {
        if (PlaneD.FromPoints(p0, p1, p2) is not { } plane)
            return null;

        return SnapPlane(SnapPlane(plane, p0, p1, p2, snapAxialPlanes));
    }

    /// <summary>
    /// A world-space plane moved into an entity's local space (its origin at 0 0 0) and snapped again, as vbsp
    /// does for brush entities with an origin.
    /// </summary>
    public static PlaneD ToLocal(PlaneD plane, Vec3d origin)
    {
        if (origin == Vec3d.Zero)
            return plane;

        return SnapPlane(plane.Translate(-origin));
    }

    /// <summary>
    /// Whether two planes are the same as far as vbsp is concerned: each normal component within
    /// <see cref="NormalEpsilon"/> and the distances within <see cref="DistEpsilon"/>.
    /// </summary>
    public static bool AreEqual(PlaneD a, PlaneD b)
    {
        return Math.Abs(a.Normal.X - b.Normal.X) < NormalEpsilon
            && Math.Abs(a.Normal.Y - b.Normal.Y) < NormalEpsilon
            && Math.Abs(a.Normal.Z - b.Normal.Z) < NormalEpsilon
            && Math.Abs(a.Dist - b.Dist) < DistEpsilon;
    }

    private static double SnapDist(double dist)
    {
        double rounded = RoundInt(dist);
        return Math.Abs(dist - rounded) < DistEpsilon ? rounded : dist;
    }

    private static Vec3d Axis(int axis, double sign)
    {
        return axis switch
        {
            0 => new Vec3d(sign, 0, 0),
            1 => new Vec3d(0, sign, 0),
            _ => new Vec3d(0, 0, sign),
        };
    }
}
