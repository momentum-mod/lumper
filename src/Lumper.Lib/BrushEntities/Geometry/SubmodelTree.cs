namespace Lumper.Lib.BrushEntities.Geometry;

using System.Collections.Generic;

/// <summary>A brush entity's brush as the tree builder takes it.</summary>
/// <param name="Brush">The brush, in the entity's local space, with bevels</param>
/// <param name="Contents">Brush contents (CONTENTS_* flags)</param>
/// <param name="Translucent">
/// Per side of <paramref name="Brush"/>, whether its material is translucent; translucent sides split last.
/// Null if none are.
/// </param>
public sealed record TreeBrush(ConvexBrush Brush, int Contents, IReadOnlyList<bool>? Translucent = null);

/// <summary>
/// A brush entity's BSP tree. Nodes and leaves are numbered in the order vbsp writes them: nodes depth first,
/// front child first, and leaves in the order that walk reaches them.
/// </summary>
public sealed class SubmodelTree
{
    public required TreeNode Root { get; init; }

    public required IReadOnlyList<TreeNode> Nodes { get; init; }

    public required IReadOnlyList<TreeLeaf> Leaves { get; init; }

    /// <summary>The space beyond the padded box around the brushes; not part of the tree.</summary>
    internal TreeLeaf Outside { get; init; } = null!;
}

public abstract class TreeElement
{
    public TreeNode? Parent { get; internal set; }

    /// <summary>
    /// Bounds of the element's part of the box around the brushes, padded by 8 units: the padded box cut by the
    /// planes above, as vbsp computes them.
    /// </summary>
    public Vec3d Mins { get; internal set; }

    /// <summary>See <see cref="Mins"/>.</summary>
    public Vec3d Maxs { get; internal set; }

    /// <summary>The region of space this covers, as a convex polytope.</summary>
    internal BspBrush Volume { get; set; } = null!;

    /// <summary>The portals on the element's boundary. Emptied for nodes once their children have them.</summary>
    internal List<Portal> Portals { get; } = [];
}

public sealed class TreeNode : TreeElement
{
    /// <summary>Index of the node's plane in the <see cref="PlaneIndex"/>; always even.</summary>
    public required int PlaneNum { get; init; }

    /// <summary>The node's plane. Front is the side it faces.</summary>
    public required PlaneD Plane { get; init; }

    public TreeElement Front { get; internal set; } = null!;

    public TreeElement Back { get; internal set; } = null!;
}

public sealed class TreeLeaf : TreeElement
{
    /// <summary>CONTENTS_* flags of the brushes in the leaf, 0 for empty space.</summary>
    public required int Contents { get; init; }

    /// <summary>Indices of the brushes the leaf is inside, each once.</summary>
    public required IReadOnlyList<int> Brushes { get; init; }

    /// <summary>The brush pieces in the leaf.</summary>
    internal IReadOnlyList<BspBrush> Fragments { get; init; } = [];
}
