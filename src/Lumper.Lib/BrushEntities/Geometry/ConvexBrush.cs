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

    /// <summary>
    /// The sides and bevels in vbsp's order: the six axial planes first (−X, +X, −Y, +Y, −Z, +Z), whether sides or
    /// bevels, then the remaining sides, then edge bevels.
    /// </summary>
    public required IReadOnlyList<ConvexBrushSide> Sides { get; init; }

    public required Vec3d Mins { get; init; }

    public required Vec3d Maxs { get; init; }
}

public sealed class ConvexBrushSide
{
    /// <summary>The export side, or null for a bevel.</summary>
    public required ExportSide? Side { get; init; }

    /// <summary>A bevel only affects collision against boxes; it isn't part of the brush's surface.</summary>
    public bool IsBevel => Side is null;

    /// <summary>The side's plane, facing out of the brush, snapped as vbsp snaps it.</summary>
    public required PlaneD Plane { get; init; }

    /// <summary>
    /// The side's polygon, clockwise seen from outside. For a bevel it's whatever is left of the plane inside the
    /// brush, usually nothing.
    /// </summary>
    public required Winding? Winding { get; init; }

    /// <summary>
    /// Whether an edge of the polygon is 16 units or shorter, which vbsp stores as the side's thin flag.
    /// </summary>
    public required bool Thin { get; init; }
}
