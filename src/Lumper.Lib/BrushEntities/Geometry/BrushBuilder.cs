namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;
using System.Linq;
using Lumper.Lib.BrushEntities.Export;

/// <summary>
/// Turns an export entity's solids into convex brushes, the way vbsp reads VMF brushes, and rejects solids that
/// don't describe a closed convex volume.
///
/// Per solid: each side's plane is made from its three points and snapped; each side's polygon is the plane's base
/// winding chopped by every other side. A side whose polygon comes out empty is redundant (or contradicts another
/// side), which is how a concave shape written as one solid shows up. Brushes are then moved to the entity's local
/// space by shifting and snapping the planes again and rebuilding the polygons.
/// </summary>
public static class BrushBuilder
{
    /// <summary>Most sides a brush may have, bevels included.</summary>
    public const int MaxBrushSides = 128;

    /// <summary>Edges this long or shorter make a side thin (compared squared, with vbsp's epsilon).</summary>
    public const double ThinEdgeLength = 16;

    // Smallest side polygon area that counts as part of the brush
    private const double MinArea = 0.01;

    /// <summary>Build an entity's brushes.</summary>
    /// <param name="entity">Entity from the export</param>
    /// <param name="maxCoord">Largest coordinate the map allows, see <see cref="Bsp.BspFormat.MaxCoord"/></param>
    /// <exception cref="BrushBuildException">A solid isn't a valid convex brush</exception>
    public static BrushEntityGeometry Build(ExportEntity entity, int maxCoord)
    {
        List<WorldBrush> world = [.. entity.Solids.Select(solid => BuildWorld(entity, solid, maxCoord))];

        List<WorldBrush> solids = [.. world.Where(b => !b.Solid.IsOriginBrush)];
        if (solids.Count == 0)
            throw new BrushBuildException(entity.Describe(), "has no solids besides origin brushes");

        (Vec3d origin, OriginSource source) = FindOrigin(entity, world, solids);

        List<ConvexBrush> brushes = [.. solids.Select(b => ToLocal(entity, b, origin))];
        return new BrushEntityGeometry
        {
            Entity = entity,
            Origin = origin,
            OriginSource = source,
            Brushes = brushes,
            Mins = brushes.Select(b => b.Mins).Aggregate(Vec3d.Min),
            Maxs = brushes.Select(b => b.Maxs).Aggregate(Vec3d.Max),
        };
    }

    /// <summary>Whether a polygon has an edge of <see cref="ThinEdgeLength"/> units or shorter.</summary>
    public static bool IsThin(Winding winding)
    {
        const double thinSquared = ThinEdgeLength * ThinEdgeLength;
        const double equalEpsilon = 0.001;

        for (int i = 0; i < winding.Count; i++)
        {
            Vec3d edge = winding[i] - winding[(i + 1) % winding.Count];
            if (edge.LengthSquared() - thinSquared < equalEpsilon)
                return true;
        }

        return false;
    }

    private sealed record WorldBrush(ExportSolid Solid, PlaneD[] Planes, Winding[] Windings, Vec3d Mins, Vec3d Maxs);

    private static WorldBrush BuildWorld(ExportEntity entity, ExportSolid solid, int maxCoord)
    {
        string where = $"{entity.Describe()}, {solid.Describe()}";

        if (solid.Sides.Count > MaxBrushSides)
            throw new BrushBuildException(
                where,
                $"has {solid.Sides.Count} sides, the most a brush can have is {MaxBrushSides}"
            );

        var planes = new PlaneD[solid.Sides.Count];
        for (int i = 0; i < planes.Length; i++)
        {
            ExportSide side = solid.Sides[i];
            planes[i] =
                PlaneSnap.FromSidePoints(side.Points[0], side.Points[1], side.Points[2])
                ?? throw new BrushBuildException(where, $"{Describe(side)} has its three plane points on one line");

            for (int j = 0; j < i; j++)
            {
                if (PlaneSnap.AreEqual(planes[i], planes[j]))
                    throw new BrushBuildException(
                        where,
                        $"{Describe(side)} is on the same plane as {Describe(solid.Sides[j])}"
                    );
                if (PlaneSnap.AreEqual(planes[i], -planes[j]))
                {
                    throw new BrushBuildException(
                        where,
                        $"{Describe(side)} is on the same plane as {Describe(solid.Sides[j])}, facing the other way, "
                            + "so the solid has no volume"
                    );
                }
            }
        }

        Winding[] windings = BuildWindings(where, solid, planes);
        (Vec3d mins, Vec3d maxs) = Bounds(windings);

        // An open solid keeps parts of the huge base windings
        if (Math.Max(Max(maxs), -Min(mins)) > Winding.BaseSize / 2)
            throw new BrushBuildException(where, "isn't closed, its sides don't enclose a volume");
        if (Math.Max(Max(maxs), -Min(mins)) > maxCoord)
            throw new BrushBuildException(where, $"reaches past ±{maxCoord}, the largest coordinate this map allows");

        return new WorldBrush(solid, planes, windings, mins, maxs);
    }

    // Each side's polygon: its base winding chopped by every other side, as vbsp does with a 0.01 epsilon
    private static Winding[] BuildWindings(string where, ExportSolid solid, PlaneD[] planes)
    {
        var windings = new Winding[planes.Length];
        for (int i = 0; i < planes.Length; i++)
        {
            var winding = Winding.ForPlane(planes[i]);
            for (int j = 0; j < planes.Length && winding is not null; j++)
            {
                if (i != j)
                    winding = winding.Chop(-planes[j], Winding.BrushClipEpsilon);
            }

            if (winding is null || winding.Count < 3 || winding.Area() < MinArea)
            {
                throw new BrushBuildException(
                    where,
                    $"{Describe(solid.Sides[i])} isn't part of the solid's surface. Its plane is redundant or "
                        + "contradicts the other sides; a concave shape needs one solid per convex piece"
                );
            }

            windings[i] = winding;
        }

        return windings;
    }

    // Origin brush centre (truncated to integers, as vbsp writes it) > origin key > centre of the solids' bounds
    private static (Vec3d Origin, OriginSource Source) FindOrigin(
        ExportEntity entity,
        List<WorldBrush> all,
        List<WorldBrush> solids
    )
    {
        // With several origin brushes, vbsp keeps the last
        if (all.LastOrDefault(b => b.Solid.IsOriginBrush) is { } originBrush)
        {
            Vec3d centre = (originBrush.Mins + originBrush.Maxs) / 2;
            return (
                new Vec3d(Math.Truncate(centre.X), Math.Truncate(centre.Y), Math.Truncate(centre.Z)),
                OriginSource.OriginBrush
            );
        }

        if (entity.Origin is { } origin)
            return (origin, OriginSource.OriginKey);

        Vec3d mins = solids.Select(b => b.Mins).Aggregate(Vec3d.Min);
        Vec3d maxs = solids.Select(b => b.Maxs).Aggregate(Vec3d.Max);
        return ((mins + maxs) / 2, OriginSource.BoundsCentre);
    }

    private static ConvexBrush ToLocal(ExportEntity entity, WorldBrush brush, Vec3d origin)
    {
        string where = $"{entity.Describe()}, {brush.Solid.Describe()}";
        PlaneD[] planes = [.. brush.Planes.Select(p => PlaneSnap.ToLocal(p, origin))];
        Winding[] windings = BuildWindings(where, brush.Solid, planes);
        (Vec3d mins, Vec3d maxs) = Bounds(windings);

        return new ConvexBrush
        {
            Solid = brush.Solid,
            Sides =
            [
                .. brush.Solid.Sides.Select(
                    (side, i) =>
                        new ConvexBrushSide
                        {
                            Side = side,
                            Plane = planes[i],
                            Winding = windings[i],
                            Thin = IsThin(windings[i]),
                        }
                ),
            ],
            Mins = mins,
            Maxs = maxs,
        };
    }

    private static (Vec3d Mins, Vec3d Maxs) Bounds(Winding[] windings)
    {
        (Vec3d mins, Vec3d maxs) = windings[0].Bounds();
        foreach (Winding w in windings.Skip(1))
        {
            (Vec3d wMins, Vec3d wMaxs) = w.Bounds();
            mins = Vec3d.Min(mins, wMins);
            maxs = Vec3d.Max(maxs, wMaxs);
        }

        return (mins, maxs);
    }

    private static double Max(Vec3d v)
    {
        return Math.Max(v.X, Math.Max(v.Y, v.Z));
    }

    private static double Min(Vec3d v)
    {
        return Math.Min(v.X, Math.Min(v.Y, v.Z));
    }

    private static string Describe(ExportSide side)
    {
        return side.Id is { } id ? $"side {id} (line {side.Line})" : $"side at line {side.Line}";
    }
}

/// <summary>A solid that isn't a valid convex brush.</summary>
public sealed class BrushBuildException(string where, string problem) : Exception($"{where} {problem}");
