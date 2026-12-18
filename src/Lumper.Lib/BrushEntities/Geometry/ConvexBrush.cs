namespace Lumper.Lib.BrushEntities.Geometry;

using System.Collections.Generic;
using Lumper.Lib.BrushEntities.Export;

/// <summary>A brush entity's solids as convex brushes in the entity's local space, ready to be added to a map.</summary>
public sealed class BrushEntityGeometry
{
    public required ExportEntity Entity { get; init; }

    /// <summary>
    /// The entity origin, in world space: the origin brush centre if there is one, else the export's
    /// <c>origin</c>, else the centre of the solids' bounds.
    /// </summary>
    public required Vec3d Origin { get; init; }

    /// <summary>Where <see cref="Origin"/> came from.</summary>
    public required OriginSource OriginSource { get; init; }

    /// <summary>The solids, without origin brushes, in export order.</summary>
    public required IReadOnlyList<ConvexBrush> Brushes { get; init; }

    /// <summary>Bounds of all brushes, in local space.</summary>
    public required Vec3d Mins { get; init; }

    public required Vec3d Maxs { get; init; }
}

public enum OriginSource
{
    OriginBrush,
    OriginKey,
    BoundsCentre,
}

/// <summary>A convex solid: the intersection of the spaces behind its sides' planes.</summary>
public sealed class ConvexBrush
{
    public required ExportSolid Solid { get; init; }

    /// <summary>The sides, in export order. Bevels are added separately.</summary>
    public required IReadOnlyList<ConvexBrushSide> Sides { get; init; }

    public required Vec3d Mins { get; init; }

    public required Vec3d Maxs { get; init; }
}

public sealed class ConvexBrushSide
{
    public required ExportSide Side { get; init; }

    /// <summary>The side's plane, facing out of the brush, snapped as vbsp snaps it.</summary>
    public required PlaneD Plane { get; init; }

    /// <summary>The side's polygon, clockwise seen from outside.</summary>
    public required Winding Winding { get; init; }

    /// <summary>
    /// Whether an edge of the polygon is 16 units or shorter, which vbsp stores as the side's thin flag.
    /// </summary>
    public required bool Thin { get; init; }
}
