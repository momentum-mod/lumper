namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;

/// <summary>
/// Adds bevel planes to a brush, as vbsp does when it loads brushes.
///
/// Collision against a box (a player's hull) is tested by pushing every brush plane out by the box's extent. Near
/// a slanted edge or corner, the pushed-out planes meet further out than the box can reach, so the box would
/// touch the brush too early. Bevels cut those corners off: every axial plane at the brush bounds, and planes
/// along non-axial edges that are parallel to an axis. They don't change the brush's shape, only how far it
/// reaches once expanded by a box.
///
/// The axial planes, existing sides or added bevels, are moved to the front in the order −X, +X, −Y, +Y, −Z, +Z,
/// the order vbsp writes them in.
/// </summary>
public static class BrushBevels
{
    /// <summary>A brush side after adding bevels: one of the brush's own sides, or a bevel.</summary>
    /// <param name="Plane">The side's plane, in the space the brush was given in</param>
    /// <param name="Winding">The side's polygon; null for bevels</param>
    /// <param name="Source">Index of the brush's own side, null for bevels</param>
    public sealed record Side(PlaneD Plane, Winding? Winding, int? Source)
    {
        public bool IsBevel => Source is null;
    }

    // An edge shorter than this, or a bevel normal shorter than this before normalizing, is skipped
    private const double MinLength = 0.5;

    // A bevel within this of an existing plane is a duplicate
    private const double DuplicateEpsilon = 0.01;

    // A point this far in front of a candidate bevel means the plane cuts into the brush
    private const double HullEpsilon = 0.1;

    /// <summary>Add bevels to a brush.</summary>
    /// <param name="planes">The brush's own sides' planes, facing out</param>
    /// <param name="windings">The sides' polygons</param>
    /// <param name="mins">Brush bounds</param>
    /// <param name="maxs">Brush bounds</param>
    /// <param name="stored">
    /// Plane numbering to take new bevels' planes from, as vbsp does; null to only snap them
    /// </param>
    /// <returns>The brush's sides and bevels, axial ones first</returns>
    public static List<Side> Add(
        IReadOnlyList<PlaneD> planes,
        IReadOnlyList<Winding> windings,
        Vec3d mins,
        Vec3d maxs,
        PlaneIndex? stored = null
    )
    {
        PlaneD Resolve(PlaneD plane) => stored?.Resolve(plane) ?? PlaneSnap.SnapPlane(plane);

        List<Side> sides = [];
        for (int i = 0; i < planes.Count; i++)
            sides.Add(new Side(planes[i], windings[i], i));

        AddAxialBevels(sides, mins, maxs, Resolve);

        // A box has nothing else to bevel
        if (sides.Count == 6)
            return sides;

        AddEdgeBevels(sides, Resolve);
        return sides;
    }

    // Make sure each axial direction has a plane, and move them to the front in canonical order
    private static void AddAxialBevels(List<Side> sides, Vec3d mins, Vec3d maxs, Func<PlaneD, PlaneD> resolve)
    {
        int order = 0;
        for (int axis = 0; axis < 3; axis++)
        {
            for (int dir = -1; dir <= 1; dir += 2, order++)
            {
                int i = sides.FindIndex(side => side.Plane.Normal[axis] == dir);
                if (i == -1)
                {
                    double dist = dir == 1 ? maxs[axis] : -mins[axis];
                    sides.Add(new Side(resolve(new PlaneD(AxisVector(axis, dir), dist)), null, null));
                    i = sides.Count - 1;
                }

                if (i != order)
                    (sides[order], sides[i]) = (sides[i], sides[order]);
            }
        }
    }

    // For each non-axial edge of a non-axial side, try the six planes through the edge that are parallel to an
    // axis. One that has the whole brush behind it is a bevel.
    private static void AddEdgeBevels(List<Side> sides, Func<PlaneD, PlaneD> resolve)
    {
        // Bevels added here have no polygon, so the loop doesn't look at them even though it runs over them
        for (int i = 6; i < sides.Count; i++)
        {
            Winding? winding = sides[i].Winding;
            if (winding is null)
                continue;

            for (int j = 0; j < winding.Count; j++)
            {
                Vec3d edge = winding[j] - winding[(j + 1) % winding.Count];
                double length = edge.Length();
                if (length < MinLength)
                    continue;

                edge /= length;
                _ = PlaneSnap.SnapVector(ref edge);
                if (IsAxial(edge))
                    continue;

                for (int axis = 0; axis < 3; axis++)
                {
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        var normal = Vec3d.Cross(edge, AxisVector(axis, dir));
                        double normalLength = normal.Length();
                        if (normalLength < MinLength)
                            continue;

                        normal /= normalLength;
                        var bevel = new PlaneD(normal, Vec3d.Dot(winding[j], normal));
                        if (IsOuterHull(sides, bevel))
                            sides.Add(new Side(resolve(bevel), null, null));
                    }
                }
            }
        }
    }

    // Whether a candidate isn't already a side and has every point of the brush behind it
    private static bool IsOuterHull(List<Side> sides, PlaneD candidate)
    {
        foreach (Side side in sides)
        {
            if (IsDuplicate(side.Plane, candidate))
                return false;

            if (side.Winding is null)
                continue;

            foreach (Vec3d point in side.Winding.Points)
            {
                if (candidate.DistanceTo(point) > HullEpsilon)
                    return false;
            }
        }

        return true;
    }

    private static bool IsDuplicate(PlaneD a, PlaneD b)
    {
        return Math.Abs(a.Normal.X - b.Normal.X) < DuplicateEpsilon
            && Math.Abs(a.Normal.Y - b.Normal.Y) < DuplicateEpsilon
            && Math.Abs(a.Normal.Z - b.Normal.Z) < DuplicateEpsilon
            && Math.Abs(a.Dist - b.Dist) < DuplicateEpsilon;
    }

    private static bool IsAxial(Vec3d v)
    {
        return v.X is 1 or -1 || v.Y is 1 or -1 || v.Z is 1 or -1;
    }

    private static Vec3d AxisVector(int axis, double sign)
    {
        return axis switch
        {
            0 => new Vec3d(sign, 0, 0),
            1 => new Vec3d(0, sign, 0),
            _ => new Vec3d(0, 0, sign),
        };
    }
}
