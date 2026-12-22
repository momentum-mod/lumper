namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;

/// <summary>
/// Answers whether a point or box is inside a map's model the way the engine does: walk the model's tree to the
/// leaves, then test the brushes in them. In floats, and in the model's own space, i.e. relative to its entity.
/// </summary>
public sealed class CollisionModel(GeometrySnapshot s, int model)
{
    private const int ContentsSolid = 0x1;

    // A box this close to a node's plane is on both sides of it
    private const float DistEpsilon = 0.03125f;

    private readonly int _headNode = s.Models[model].HeadNode;

    /// <summary>Contents of the leaf a point is in: the brush's inside the model, 0 outside.</summary>
    public int PointContents(Vector3 point)
    {
        int index = _headNode;
        while (index >= 0)
        {
            DNode node = s.Nodes[index];
            index = Distance(s.Planes[node.PlaneNum], point) < 0 ? node.Child1 : node.Child0;
        }

        return s.Leafs[-1 - index].Contents;
    }

    /// <summary>Whether a box touches the model, as when a player stands in a trigger.</summary>
    public bool BoxTouches(Vector3 centre, Vector3 extents)
    {
        bool onlySolid = true;
        foreach (DLeaf leaf in BoxLeaves(centre, extents + Vector3.One))
        {
            onlySolid &= (leaf.Contents & ContentsSolid) != 0;
            for (uint i = 0; i < leaf.NumLeafBrushes; i++)
            {
                if (BoxTouchesBrush(s.Brushes[(int)s.LeafBrushes[(int)(leaf.FirstLeafBrush + i)]], centre, extents))
                    return true;
            }
        }

        return onlySolid;
    }

    // Outside if any side has the whole box in front of it. This is why brushes need bevels: without them, a box can
    // be clear of a brush and still not entirely in front of any one side.
    private bool BoxTouchesBrush(DBrush brush, Vector3 centre, Vector3 extents)
    {
        for (int i = 0; i < brush.NumSides; i++)
        {
            DPlane plane = s.Planes[(int)s.BrushSides[brush.FirstSide + i].PlaneNum];
            if (Distance(plane, centre) - Reach(plane, extents) > 0)
                return false;
        }

        return brush.NumSides > 0;
    }

    private IEnumerable<DLeaf> BoxLeaves(Vector3 centre, Vector3 extents)
    {
        var pending = new Stack<int>([_headNode]);
        while (pending.Count > 0)
        {
            int index = pending.Pop();
            if (index < 0)
            {
                yield return s.Leafs[-1 - index];
                continue;
            }

            DNode node = s.Nodes[index];
            DPlane plane = s.Planes[node.PlaneNum];
            float distance = Distance(plane, centre);
            float reach = Reach(plane, extents) + DistEpsilon;
            if (distance >= -reach)
                pending.Push(node.Child0);
            if (distance < reach)
                pending.Push(node.Child1);
        }
    }

    private static float Distance(DPlane plane, Vector3 point)
    {
        return Vector3.Dot(plane.Normal, point) - plane.Dist;
    }

    // How far a box reaches from its centre towards a plane
    private static float Reach(DPlane plane, Vector3 extents)
    {
        return Vector3.Dot(Vector3.Abs(plane.Normal), extents);
    }
}
