namespace Lumper.Lib.BrushEntities.Geometry;

using System.Collections.Generic;

/// <summary>A brush entity's brush as the tree builder takes it.</summary>
/// <param name="Brush">The brush, in the entity's local space, with bevels</param>
/// <param name="Contents">Brush contents (CONTENTS_* flags)</param>
/// <param name="Sides">
/// Surface information per side of <paramref name="Brush"/>, bevels included. Null for texinfo 0 on every
/// side, nothing translucent and nothing nodraw.
/// </param>
public sealed record TreeBrush(ConvexBrush Brush, int Contents, IReadOnlyList<TreeSide>? Sides = null)
{
    public TreeSide Side(int index)
    {
        return Sides?[index] ?? default;
    }
}

/// <summary>What the tree build needs to know about a brush side's surface.</summary>
/// <param name="TexInfo">
/// The side's texinfo. Faces only merge when theirs are equal, and a face takes its side's.
/// </param>
/// <param name="Translucent">Whether the material is translucent; translucent sides split last</param>
/// <param name="NoDraw">Whether the material is nodraw, which makes no faces</param>
public readonly record struct TreeSide(int TexInfo, bool Translucent = false, bool NoDraw = false);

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

    /// <summary>The faces on the node's plane, in the order vbsp writes them.</summary>
    public IReadOnlyList<TreeFace> Faces { get; internal set; } = [];

    /// <summary>Faces made on the node's plane, merged ones included, while faces are built.</summary>
    internal List<TreeFace> FaceList { get; } = [];
}

/// <summary>A visible polygon of a brush entity, on a node's plane.</summary>
public sealed class TreeFace
{
    /// <summary>The polygon, clockwise seen from the front of <see cref="PlaneNum"/>.</summary>
    public required Winding Winding { get; init; }

    /// <summary>The outward plane of the brush side the face is on.</summary>
    public required int PlaneNum { get; init; }

    /// <summary>The texinfo of the side.</summary>
    public required int TexInfo { get; init; }

    /// <summary>The brush the face's side belongs to.</summary>
    public required int Brush { get; init; }

    /// <summary>The side the face is on; for a merged face, the side of its first part.</summary>
    public required ConvexBrushSide Side { get; init; }

    /// <summary>The brushes whose sides make up the face, <see cref="Brush"/> first, each once.</summary>
    public IReadOnlyList<int> Brushes { get; internal set; } = [];

    internal bool NoDraw { get; init; }

    internal int Contents { get; init; }

    /// <summary>Set once the face is merged into a bigger one, which replaces it.</summary>
    internal bool Merged { get; set; }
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
