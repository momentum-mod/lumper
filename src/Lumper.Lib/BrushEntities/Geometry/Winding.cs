namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// A convex polygon, as a list of points. For a brush side the points run clockwise seen from the front of the
/// side's plane, i.e. from outside the brush.
///
/// Clipping follows vbsp: points within an epsilon of the clip plane count as on it, are kept on both sides and
/// don't create split points; split points on axial planes get the plane's exact coordinate.
/// </summary>
public sealed class Winding(IEnumerable<Vec3d> points)
{
    /// <summary>Half the edge length of <see cref="ForPlane"/> windings: four times the largest map coordinate.</summary>
    public const double BaseSize = 65536 * 4;

    /// <summary>Epsilon vbsp uses to clip brush side windings.</summary>
    public const double BrushClipEpsilon = 0.01;

    private readonly Vec3d[] _points = [.. points];

    public IReadOnlyList<Vec3d> Points => _points;

    public int Count => _points.Length;

    public Vec3d this[int index] => _points[index];

    /// <summary>
    /// A square of side 2 × <see cref="BaseSize"/> on the plane, centred on the point of the plane closest to the
    /// origin, wound clockwise seen from the front. Clipping it by a brush's other planes gives the side's polygon.
    /// </summary>
    public static Winding ForPlane(PlaneD plane)
    {
        Vec3d normal = plane.Normal;

        // Largest normal component; ties go to the earlier axis
        int axis = -1;
        double max = -1;
        for (int i = 0; i < 3; i++)
        {
            double v = Math.Abs(normal[i]);
            if (v > max)
            {
                axis = i;
                max = v;
            }
        }

        Vec3d up = axis == 2 ? new Vec3d(1, 0, 0) : new Vec3d(0, 0, 1);
        up = (up - (normal * Vec3d.Dot(up, normal))).Normalize();
        var right = Vec3d.Cross(up, normal);

        Vec3d origin = normal * plane.Dist;
        up *= BaseSize;
        right *= BaseSize;

        return new Winding([origin - right + up, origin + right + up, origin + right - up, origin - right - up]);
    }

    /// <summary>Split by a plane.</summary>
    /// <returns>
    /// The parts in front of and behind the plane; null where there's none. If every point is within the epsilon of
    /// the plane, the whole winding is returned as the back part.
    /// </returns>
    public (Winding? Front, Winding? Back) Clip(PlaneD plane, double epsilon)
    {
        (double[] dists, Side[] sides, bool anyFront, bool anyBack) = Classify(plane, epsilon);

        if (!anyFront)
            return (null, this);
        if (!anyBack)
            return (this, null);

        var front = new List<Vec3d>(Count + 4);
        var back = new List<Vec3d>(Count + 4);
        for (int i = 0; i < Count; i++)
        {
            Vec3d p = _points[i];
            if (sides[i] == Side.On)
            {
                front.Add(p);
                back.Add(p);
                continue;
            }

            (sides[i] == Side.Front ? front : back).Add(p);

            int next = (i + 1) % Count;
            if (sides[next] == Side.On || sides[next] == sides[i])
                continue;

            Vec3d mid = SplitPoint(plane, p, _points[next], dists[i], dists[next]);
            front.Add(mid);
            back.Add(mid);
        }

        return (new Winding(front), new Winding(back));
    }

    /// <summary>The part in front of a plane, as vbsp clips brush sides.</summary>
    /// <returns>The front part, or null if there's none. Points within the epsilon of the plane are kept.</returns>
    public Winding? Chop(PlaneD plane, double epsilon)
    {
        (double[] dists, Side[] sides, bool anyFront, bool anyBack) = Classify(plane, epsilon);

        // Unlike Clip, a winding lying in the plane is removed
        if (!anyFront)
            return null;
        if (!anyBack)
            return this;

        var front = new List<Vec3d>(Count + 4);
        for (int i = 0; i < Count; i++)
        {
            Vec3d p = _points[i];
            if (sides[i] == Side.On)
            {
                front.Add(p);
                continue;
            }

            if (sides[i] == Side.Front)
                front.Add(p);

            int next = (i + 1) % Count;
            if (sides[next] == Side.On || sides[next] == sides[i])
                continue;

            front.Add(SplitPoint(plane, p, _points[next], dists[i], dists[next]));
        }

        return new Winding(front);
    }

    /// <summary>Area, as the sum of the fan triangles from the first point.</summary>
    public double Area()
    {
        double total = 0;
        for (int i = 2; i < Count; i++)
            total += Vec3d.Cross(_points[i - 1] - _points[0], _points[i] - _points[0]).Length();

        return total * 0.5;
    }

    public (Vec3d Mins, Vec3d Maxs) Bounds()
    {
        if (Count == 0)
            throw new InvalidOperationException("An empty winding has no bounds");

        Vec3d mins = _points[0];
        Vec3d maxs = _points[0];
        foreach (Vec3d p in _points)
        {
            mins = Vec3d.Min(mins, p);
            maxs = Vec3d.Max(maxs, p);
        }

        return (mins, maxs);
    }

    /// <summary>Average of the points.</summary>
    public Vec3d Centre()
    {
        if (Count == 0)
            throw new InvalidOperationException("An empty winding has no centre");

        Vec3d sum = Vec3d.Zero;
        foreach (Vec3d p in _points)
            sum += p;

        return sum / Count;
    }

    public Winding Translate(Vec3d offset)
    {
        return new Winding(_points.Select(p => p + offset));
    }

    /// <summary>The same polygon wound the other way, i.e. facing the other way.</summary>
    public Winding Reverse()
    {
        return new Winding(_points.Reverse());
    }

    public override string ToString()
    {
        return string.Join(" ", _points);
    }

    private enum Side
    {
        Front,
        Back,
        On,
    }

    private (double[] Dists, Side[] Sides, bool AnyFront, bool AnyBack) Classify(PlaneD plane, double epsilon)
    {
        double[] dists = new double[Count];
        var sides = new Side[Count];
        bool anyFront = false;
        bool anyBack = false;

        for (int i = 0; i < Count; i++)
        {
            double d = plane.DistanceTo(_points[i]);
            dists[i] = d;
            if (d > epsilon)
            {
                sides[i] = Side.Front;
                anyFront = true;
            }
            else if (d < -epsilon)
            {
                sides[i] = Side.Back;
                anyBack = true;
            }
            else
            {
                sides[i] = Side.On;
            }
        }

        return (dists, sides, anyFront, anyBack);
    }

    // Where the edge p1 → p2 crosses the plane. On an axial plane the crossing coordinate is the plane's own, so
    // it's exact.
    private static Vec3d SplitPoint(PlaneD plane, Vec3d p1, Vec3d p2, double dist1, double dist2)
    {
        double t = dist1 / (dist1 - dist2);

        double Component(int axis)
        {
            double n = plane.Normal[axis];
            if (n == 1)
                return plane.Dist;
            if (n == -1)
                return -plane.Dist;
            return p1[axis] + (t * (p2[axis] - p1[axis]));
        }

        return new Vec3d(Component(0), Component(1), Component(2));
    }
}
