namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>
/// An exported solid as plain geometry, straight from its sides' points. It knows nothing of planes snapped to the
/// map's, trees or bevels, so it can say what those should amount to.
/// </summary>
public sealed class ConvexSolid
{
    private readonly List<PlaneD> _planes;

    // Every direction that can separate the solid from a box, with the solid's extent along it
    private readonly List<(Vec3d Axis, double Min, double Max)> _axes = [];

    public ConvexSolid(ExportSolid solid)
    {
        _planes = [.. solid.Sides.Select(s => PlaneD.FromPoints(s.Points[0], s.Points[1], s.Points[2])!.Value)];
        Vertices = FindVertices(_planes);

        List<Vec3d> axes = [.. _planes.Select(p => p.Normal), new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)];
        foreach (Vec3d edge in Edges())
            axes.AddRange([new(0, edge.Z, -edge.Y), new(-edge.Z, 0, edge.X), new(edge.Y, -edge.X, 0)]);

        foreach (Vec3d axis in axes.Where(a => a.Length() > 1e-6).Select(a => a.Normalize()))
        {
            List<double> along = [.. Vertices.Select(v => Vec3d.Dot(v, axis))];
            _axes.Add((axis, along.Min(), along.Max()));
        }
    }

    public IReadOnlyList<Vec3d> Vertices { get; }

    /// <summary>How far a point is outside the solid's furthest plane; negative inside.</summary>
    public double PointGap(Vec3d point)
    {
        return _planes.Max(p => p.DistanceTo(point));
    }

    /// <summary>
    /// The widest gap between the solid and a box along any axis that can separate them; negative if they overlap.
    /// </summary>
    public double BoxGap(Vec3d centre, Vec3d extents)
    {
        return _axes.Max(a =>
        {
            double at = Vec3d.Dot(centre, a.Axis);
            double reach = Reach(a.Axis, extents);
            return Math.Max(at - reach - a.Max, a.Min - (at + reach));
        });
    }

    /// <summary>The same looking only at the solid's own sides, which is all a brush without bevels has.</summary>
    public double BoxGapWithoutBevels(Vec3d centre, Vec3d extents)
    {
        return _planes.Max(p => p.DistanceTo(centre) - Reach(p.Normal, extents));
    }

    private static double Reach(Vec3d axis, Vec3d extents)
    {
        return (Math.Abs(axis.X) * extents.X) + (Math.Abs(axis.Y) * extents.Y) + (Math.Abs(axis.Z) * extents.Z);
    }

    // Where three planes meet, if that isn't cut off by another
    private static List<Vec3d> FindVertices(List<PlaneD> planes)
    {
        List<Vec3d> vertices = [];
        for (int i = 0; i < planes.Count; i++)
        {
            for (int j = i + 1; j < planes.Count; j++)
            {
                for (int k = j + 1; k < planes.Count; k++)
                {
                    (PlaneD a, PlaneD b, PlaneD c) = (planes[i], planes[j], planes[k]);
                    var bc = Vec3d.Cross(b.Normal, c.Normal);
                    double determinant = Vec3d.Dot(a.Normal, bc);
                    if (Math.Abs(determinant) < 1e-9)
                        continue;

                    Vec3d point =
                        (
                            (bc * a.Dist)
                            + (Vec3d.Cross(c.Normal, a.Normal) * b.Dist)
                            + (Vec3d.Cross(a.Normal, b.Normal) * c.Dist)
                        ) / determinant;
                    if (planes.All(p => p.DistanceTo(point) < 0.001) && vertices.All(v => (v - point).Length() > 0.001))
                    {
                        vertices.Add(point);
                    }
                }
            }
        }

        return vertices;
    }

    // Pairs of vertices on the same two planes
    private IEnumerable<Vec3d> Edges()
    {
        for (int i = 0; i < Vertices.Count; i++)
        {
            for (int j = i + 1; j < Vertices.Count; j++)
            {
                (Vec3d a, Vec3d b) = (Vertices[i], Vertices[j]);
                if (_planes.Count(p => Math.Abs(p.DistanceTo(a)) < 0.01 && Math.Abs(p.DistanceTo(b)) < 0.01) >= 2)
                    yield return (b - a).Normalize();
            }
        }
    }
}
