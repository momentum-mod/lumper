namespace Lumper.Lib.BrushEntities.Geometry;

/// <summary>
/// A polygon on the boundary between two tree elements (or an element and the outside), on a node's plane or
/// on the padded box around the brushes. Front is the element the plane faces.
/// </summary>
internal sealed class Portal
{
    public required PlaneD Plane { get; init; }

    public required Winding Winding { get; set; }

    /// <summary>The node whose plane this is on, null for the outer box.</summary>
    public TreeNode? OnNode { get; init; }

    /// <summary>The brush side the portal shows, if any; see <see cref="TreeFaces"/>.</summary>
    public (int Brush, int Side)? Side { get; set; }

    /// <summary>Whether <see cref="Side"/> was looked for.</summary>
    public bool SideFound { get; set; }

    public TreeElement Front { get; private set; } = null!;

    public TreeElement Back { get; private set; } = null!;

    public void Link(TreeElement front, TreeElement back)
    {
        Front = front;
        Back = back;

        // vbsp keeps each element's portals in a list it adds to at the head
        front.Portals.Insert(0, this);
        back.Portals.Insert(0, this);
    }

    public void Unlink()
    {
        _ = Front.Portals.Remove(this);
        _ = Back.Portals.Remove(this);
    }

    public Portal CopyWith(Winding winding)
    {
        return new Portal
        {
            Plane = Plane,
            Winding = winding,
            OnNode = OnNode,
        };
    }
}

/// <summary>
/// Portals between a tree's elements, built the way vbsp builds them, and the node and leaf bounds that come
/// from them.
///
/// The first portals are the six sides of the brushes' bounds padded by <see cref="Padding"/>, between the root
/// and the outside. Going down the tree, each node adds a portal on its plane, cut to the node's region, and
/// hands its portals to its children, split by its plane. Portal pieces too small to matter are dropped. An
/// element's bounds are the bounds of the portals it has when it's reached, so they're the padded box cut down
/// by the planes above, not the region's own bounds.
/// </summary>
internal static class TreePortals
{
    /// <summary>Space added around the brushes' bounds.</summary>
    public const double Padding = 8;

    // Epsilons for the outer box, for cutting a node's plane to its region, for cutting it by the node's
    // portals, and for splitting portals
    private const double OuterEpsilon = 0.1;
    private const double ParentEpsilon = 0.001;
    private const double PortalEpsilon = 0.1;
    private const double SplitEpsilon = 0.001;

    // A polygon with fewer than three edges longer than this is too small to keep
    private const double TinyEdgeLength = 0.2;

    /// <summary>Build the portals and set every node's and leaf's bounds.</summary>
    /// <param name="root">The tree's root</param>
    /// <param name="outside">The element beyond the outer box</param>
    /// <param name="mins">Bounds of the brushes</param>
    /// <param name="maxs">Bounds of the brushes</param>
    public static void Build(TreeNode root, TreeLeaf outside, Vec3d mins, Vec3d maxs)
    {
        AddOuterPortals(root, outside, mins, maxs);
        Build(root);
    }

    private static void AddOuterPortals(TreeNode root, TreeLeaf outside, Vec3d mins, Vec3d maxs)
    {
        var padding = new Vec3d(Padding, Padding, Padding);
        Vec3d low = mins - padding;
        Vec3d high = maxs + padding;

        // Sides in the order +X, -X, +Y, -Y, +Z, -Z, each facing in
        var portals = new Portal[6];
        for (int axis = 0; axis < 3; axis++)
        {
            for (int j = 0; j < 2; j++)
            {
                PlaneD plane = j == 0 ? new(Axis(axis, 1), low[axis]) : new(Axis(axis, -1), -high[axis]);
                var portal = new Portal { Plane = plane, Winding = Winding.ForPlane(plane) };
                portal.Link(root, outside);
                portals[(j * 3) + axis] = portal;
            }
        }

        for (int i = 0; i < 6; i++)
        {
            Winding? winding = portals[i].Winding;
            for (int j = 0; j < 6 && winding is not null; j++)
            {
                if (i != j)
                    winding = winding.Chop(portals[j].Plane, OuterEpsilon);
            }

            // The box's sides always meet, so none is cut away
            portals[i].Winding = winding!;
        }
    }

    private static void Build(TreeElement element)
    {
        SetBounds(element);
        if (element is not TreeNode node)
            return;

        AddNodePortal(node);
        SplitPortals(node);
        Build(node.Front);
        Build(node.Back);
    }

    private static void SetBounds(TreeElement element)
    {
        var mins = new Vec3d(float.MaxValue, float.MaxValue, float.MaxValue);
        var maxs = new Vec3d(-float.MaxValue, -float.MaxValue, -float.MaxValue);
        foreach (Portal portal in element.Portals)
        {
            (Vec3d pMins, Vec3d pMaxs) = portal.Winding.Bounds();
            mins = Vec3d.Min(mins, pMins);
            maxs = Vec3d.Max(maxs, pMaxs);
        }

        element.Mins = mins;
        element.Maxs = maxs;
    }

    // The node's plane, cut to the part of space above nodes leave it and then by its portals
    private static void AddNodePortal(TreeNode node)
    {
        var winding = Winding.ForPlane(node.Plane);
        TreeElement child = node;
        for (TreeNode? parent = node.Parent; parent is not null && winding is not null; parent = parent.Parent)
        {
            PlaneD keep = parent.Front == child ? parent.Plane : -parent.Plane;
            winding = winding.Chop(keep, ParentEpsilon);
            child = parent;
        }

        foreach (Portal portal in node.Portals)
        {
            if (winding is null)
                break;

            winding = winding.Chop(portal.Front == node ? portal.Plane : -portal.Plane, PortalEpsilon);
        }

        if (winding is null || IsTiny(winding))
            return;

        new Portal
        {
            Plane = node.Plane,
            Winding = winding,
            OnNode = node,
        }.Link(node.Front, node.Back);
    }

    // Move the node's portals to its children, splitting those that cross its plane
    private static void SplitPortals(TreeNode node)
    {
        foreach (Portal portal in node.Portals.ToArray())
        {
            bool nodeInFront = portal.Front == node;
            TreeElement other = nodeInFront ? portal.Back : portal.Front;
            portal.Unlink();

            (Winding? front, Winding? back) = portal.Winding.Clip(node.Plane, SplitEpsilon);
            if (front is not null && IsTiny(front))
                front = null;
            if (back is not null && IsTiny(back))
                back = null;

            if (front is null && back is null)
                continue;

            if (front is null || back is null)
            {
                // Whole on one side; it keeps its own polygon
                Link(portal, front is null ? node.Back : node.Front, other, nodeInFront);
                continue;
            }

            Portal backPortal = portal.CopyWith(back);
            portal.Winding = front;
            Link(portal, node.Front, other, nodeInFront);
            Link(backPortal, node.Back, other, nodeInFront);
        }

        node.Portals.Clear();
    }

    // Link a portal between a child and the element on its other side, keeping which side faces which
    private static void Link(Portal portal, TreeElement child, TreeElement other, bool childInFront)
    {
        if (childInFront)
            portal.Link(child, other);
        else
            portal.Link(other, child);
    }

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
