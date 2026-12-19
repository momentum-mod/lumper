namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>A side of a brush or brush fragment while the tree is built.</summary>
internal sealed class BspSide
{
    public required int PlaneNum { get; init; }

    public required Winding? Winding { get; set; }

    public bool Bevel { get; init; }

    /// <summary>Whether the side has a polygon of its own; sides vbsp adds on split planes don't.</summary>
    public bool Visible { get; init; }

    /// <summary>Whether the side is on the plane of a node above, so it can't split again.</summary>
    public bool OnNode { get; set; }

    public bool Translucent { get; init; }

    /// <summary>Whether this plane was already scored for the current split choice.</summary>
    public bool Tested { get; set; }

    /// <summary>The brush side this came from, null for split planes and the volume's sides.</summary>
    public ConvexBrushSide? Source { get; init; }

    public BspSide Copy()
    {
        return new BspSide
        {
            PlaneNum = PlaneNum,
            Winding = Winding,
            Bevel = Bevel,
            Visible = Visible,
            OnNode = OnNode,
            Translucent = Translucent,
            Tested = false,
            Source = Source,
        };
    }
}

/// <summary>
/// A convex brush, or a piece of one, while the tree is built; also each tree element's volume. Ports vbsp's
/// splitting, including its epsilons and its rules for pieces too small to keep.
/// </summary>
internal sealed class BspBrush
{
    // Points this far from a plane count as on one side for splitting
    private const double SplitEpsilon = 0.1;

    // A split polygon with fewer than three edges longer than this doesn't really split
    private const double TinyEdgeLength = 0.2;

    // Pieces with less volume than this are dropped
    private const double MinVolume = 1;

    /// <summary>Index of the brush this is (a piece of) in the entity, -1 for volumes.</summary>
    public required int Original { get; init; }

    public required List<BspSide> Sides { get; init; }

    public Vec3d Mins { get; private set; }

    public Vec3d Maxs { get; private set; }

    /// <summary>Which side of the plane being scored this brush is on (<see cref="PlaneSides"/>).</summary>
    public int TestSide { get; set; }

    /// <summary>Which side of the chosen split plane this brush is on.</summary>
    public int SplitSide { get; set; }

    /// <summary>An axial box with sides +X, +Y, +Z, −X, −Y, −Z.</summary>
    public static BspBrush FromBounds(PlaneIndex planes, Vec3d mins, Vec3d maxs)
    {
        int[] planeNums = new int[6];
        for (int axis = 0; axis < 3; axis++)
        {
            planeNums[axis] = planes.Find(new PlaneD(Axis(axis, 1), maxs[axis]));
            planeNums[3 + axis] = planes.Find(new PlaneD(Axis(axis, -1), -mins[axis]));
        }

        var sides = new List<BspSide>(6);
        for (int i = 0; i < 6; i++)
        {
            var winding = Winding.ForPlane(planes[planeNums[i]]);
            for (int j = 0; j < 6 && winding is not null; j++)
            {
                if (i != j)
                    winding = winding.Chop(planes[planeNums[j] ^ 1], 0);
            }

            sides.Add(new BspSide { PlaneNum = planeNums[i], Winding = winding });
        }

        var brush = new BspBrush { Original = -1, Sides = sides };
        brush.Bound();
        return brush;
    }

    public void Bound()
    {
        var mins = new Vec3d(double.MaxValue, double.MaxValue, double.MaxValue);
        var maxs = new Vec3d(double.MinValue, double.MinValue, double.MinValue);
        foreach (BspSide side in Sides)
        {
            if (side.Winding is null)
                continue;

            (Vec3d wMins, Vec3d wMaxs) = side.Winding.Bounds();
            mins = Vec3d.Min(mins, wMins);
            maxs = Vec3d.Max(maxs, wMaxs);
        }

        Mins = mins;
        Maxs = maxs;
    }

    public BspBrush Copy()
    {
        var copy = new BspBrush
        {
            Original = Original,
            Sides = [.. Sides.Select(s => s.Copy())],
            Mins = Mins,
            Maxs = Maxs,
        };
        return copy;
    }

    /// <summary>Volume from tetrahedra between the first polygon's first point and every polygon.</summary>
    public double Volume(PlaneIndex planes)
    {
        int first = Sides.FindIndex(s => s.Winding is not null);
        if (first == -1)
            return 0;

        Vec3d corner = Sides[first].Winding![0];
        double volume = 0;
        for (int i = first; i < Sides.Count; i++)
        {
            if (Sides[i].Winding is not { } winding)
                continue;

            double d = -planes[Sides[i].PlaneNum].DistanceTo(corner);
            volume += d * winding.Area();
        }

        return volume / 3;
    }

    /// <summary>
    /// Split into the parts in front of and behind a plane. Either is null if nothing (worth keeping) is on that
    /// side; a brush that doesn't really cross the plane is copied whole to one side.
    /// </summary>
    public (BspBrush? Front, BspBrush? Back) Split(PlaneIndex planes, int planeNum, int maxCoord)
    {
        PlaneD plane = planes[planeNum];

        double dFront = 0;
        double dBack = 0;
        foreach (BspSide side in Sides)
        {
            if (side.Winding is null)
                continue;

            foreach (Vec3d point in side.Winding.Points)
            {
                double d = plane.DistanceTo(point);
                if (d > 0 && d > dFront)
                    dFront = d;
                if (d < 0 && d < dBack)
                    dBack = d;
            }
        }

        if (dFront < SplitEpsilon)
            return (null, Copy());
        if (dBack > -SplitEpsilon)
            return (Copy(), null);

        // The polygon where the plane cuts the brush
        var mid = Winding.ForPlane(plane);
        for (int i = 0; i < Sides.Count && mid is not null; i++)
            mid = mid.Chop(planes[Sides[i].PlaneNum ^ 1], 0);

        if (mid is null || IsTiny(mid))
        {
            return MostlyOnSide(plane) == PlaneSides.Front ? (Copy(), null) : (null, Copy());
        }

        BspBrush?[] parts =
        [
            new BspBrush { Original = Original, Sides = [] },
            new BspBrush { Original = Original, Sides = [] },
        ];
        foreach (BspSide side in Sides)
        {
            if (side.Winding is null)
                continue;

            (Winding? front, Winding? back) = side.Winding.Clip(plane, 0);
            if (front is not null)
                parts[0]!.Sides.Add(WithWinding(side, front));
            if (back is not null)
                parts[1]!.Sides.Add(WithWinding(side, back));
        }

        for (int i = 0; i < 2; i++)
        {
            BspBrush part = parts[i]!;
            part.Bound();
            bool outOfRange =
                Math.Min(part.Mins.X, Math.Min(part.Mins.Y, part.Mins.Z)) < -maxCoord
                || Math.Max(part.Maxs.X, Math.Max(part.Maxs.Y, part.Maxs.Z)) > maxCoord;
            if (part.Sides.Count < 3 || outOfRange)
                parts[i] = null;
        }

        if (parts[0] is null || parts[1] is null)
        {
            if (parts[0] is not null)
                return (Copy(), null);
            if (parts[1] is not null)
                return (null, Copy());
            return (null, null);
        }

        // Both parts get a side on the split plane, facing out of each. vbsp gives both the same polygon,
        // unflipped; nothing that reads these sides depends on which way it winds.
        for (int i = 0; i < 2; i++)
        {
            parts[i]!.Sides.Add(
                new BspSide
                {
                    PlaneNum = planeNum ^ i ^ 1,
                    Winding = mid,
                    OnNode = true,
                }
            );
        }

        for (int i = 0; i < 2; i++)
        {
            if (parts[i]!.Volume(planes) < MinVolume)
                parts[i] = null;
        }

        return (parts[0], parts[1]);
    }

    /// <summary>The side of a plane the brush's farthest point is on.</summary>
    public int MostlyOnSide(PlaneD plane)
    {
        double max = 0;
        int side = PlaneSides.Front;
        foreach (BspSide s in Sides)
        {
            if (s.Winding is null)
                continue;

            foreach (Vec3d point in s.Winding.Points)
            {
                double d = plane.DistanceTo(point);
                if (d > max)
                {
                    max = d;
                    side = PlaneSides.Front;
                }

                if (-d > max)
                {
                    max = -d;
                    side = PlaneSides.Back;
                }
            }
        }

        return side;
    }

    private static BspSide WithWinding(BspSide side, Winding winding)
    {
        BspSide copy = side.Copy();
        copy.Winding = winding;
        return copy;
    }

    // Fewer than three edges longer than TinyEdgeLength
    private static bool IsTiny(Winding winding)
    {
        int edges = 0;
        for (int i = 0; i < winding.Count; i++)
        {
            if ((winding[(i + 1) % winding.Count] - winding[i]).Length() > TinyEdgeLength && ++edges == 3)
                return false;
        }

        return true;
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

/// <summary>Which sides of a plane something is on, as flags.</summary>
internal static class PlaneSides
{
    public const int Front = 1;
    public const int Back = 2;
    public const int Both = Front | Back;

    /// <summary>The brush has a side on the plane.</summary>
    public const int Facing = 4;
}
