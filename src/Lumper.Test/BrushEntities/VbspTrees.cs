namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>Reading vbsp's submodel trees from a compiled map, and building ours to compare.</summary>
public static class VbspTrees
{
    /// <summary>Bounds of one of vbsp's nodes or leaves.</summary>
    public readonly record struct Element(bool IsLeaf, Vector3 Mins, Vector3 Maxs);

    /// <summary>A model's nodes and leaves, depth first, front child first, as vbsp writes them.</summary>
    public static List<Element> Elements(GeometrySnapshot s, int model)
    {
        List<Element> elements = [];
        void Walk(int index)
        {
            DNode node = s.Nodes[index];
            elements.Add(new Element(false, node.Mins, node.Maxs));
            foreach (int child in (int[])[node.Child0, node.Child1])
            {
                if (child >= 0)
                {
                    Walk(child);
                }
                else
                {
                    DLeaf leaf = s.Leafs[-(child + 1)];
                    elements.Add(new Element(true, leaf.Mins, leaf.Maxs));
                }
            }
        }

        Walk(s.Models[model].HeadNode);
        return elements;
    }

    /// <summary>A model's brushes, found through the leaves of its tree, in index order.</summary>
    public static List<uint> Brushes(GeometrySnapshot s, int model)
    {
        SortedSet<uint> brushes = [];
        var nodes = new Stack<int>([s.Models[model].HeadNode]);
        while (nodes.Count > 0)
        {
            DNode node = s.Nodes[nodes.Pop()];
            foreach (int child in (int[])[node.Child0, node.Child1])
            {
                if (child >= 0)
                {
                    nodes.Push(child);
                    continue;
                }

                DLeaf leaf = s.Leafs[-(child + 1)];
                for (uint i = 0; i < leaf.NumLeafBrushes; i++)
                    _ = brushes.Add(s.LeafBrushes[(int)(leaf.FirstLeafBrush + i)]);
            }
        }

        return [.. brushes];
    }

    /// <summary>The map's planes, numbered as in its plane lump.</summary>
    public static PlaneIndex Planes(GeometrySnapshot s)
    {
        return new PlaneIndex(
            Enumerable
                .Range(0, s.Planes.Count)
                .Select(i => new PlaneD(Vec3d.FromVector3(s.Planes[i].Normal), s.Planes[i].Dist))
        );
    }

    /// <summary>
    /// Build our tree for an entity vbsp compiled as a model. Brush contents and side texinfos are taken from
    /// vbsp's brushes (resolving them from materials comes later): each side gets the texinfo of vbsp's side on
    /// the same plane, so faces can be compared by texinfo.
    /// </summary>
    public static SubmodelTree BuildOurs(GeometrySnapshot s, ExportEntity entity, int model, PlaneIndex planes)
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(entity, s.Format.MaxCoord);
        List<uint> vbspBrushes = Brushes(s, model);
        List<TreeBrush> brushes = [];
        for (int i = 0; i < geometry.Brushes.Count; i++)
        {
            ConvexBrush brush = geometry.Brushes[i];
            DBrush vbsp = s.Brushes[(int)vbspBrushes[i]];
            List<DBrushSide> vbspSides =
            [
                .. Enumerable
                    .Range(vbsp.FirstSide, vbsp.NumSides)
                    .Select(k => s.BrushSides[k])
                    .Where(k => k.Bevel == 0),
            ];

            List<TreeSide> sides = [];
            foreach (ConvexBrushSide side in brush.Sides)
            {
                if (side.Side is not { } exportSide)
                {
                    sides.Add(default);
                    continue;
                }

                int planeNum = planes.Find(side.Plane);
                int texInfo = vbspSides.First(v => v.PlaneNum == planeNum).TexInfo;
                bool nodraw =
                    exportSide.Nodraw == true
                    || exportSide.Material.Equals("TOOLS/TOOLSNODRAW", StringComparison.OrdinalIgnoreCase);
                sides.Add(new TreeSide(texInfo, exportSide.Translucent == true, nodraw));
            }

            brushes.Add(new TreeBrush(brush, vbsp.Contents, sides));
        }

        return SubmodelTreeBuilder.Build(brushes, planes, s.Format.MaxCoord);
    }

    /// <summary>A face's polygon, from the map's surfedges.</summary>
    public static List<Vec3d> Polygon(GeometrySnapshot s, DFace face)
    {
        return
        [
            .. Enumerable
                .Range(face.FirstEdge, face.NumEdges)
                .Select(k =>
                {
                    int surfedge = s.Surfedges[k];
                    DEdge edge = s.Edges[Math.Abs(surfedge)];
                    return Vec3d.FromVector3(s.Vertexes[(int)(surfedge >= 0 ? edge.V0 : edge.V1)]);
                }),
        ];
    }

    /// <summary>
    /// Largest distance between two polygons' matching points, over the best starting point. Infinite if they have
    /// different numbers of points.
    /// </summary>
    public static double PolygonError(List<Vec3d> ours, List<Vec3d> vbsp)
    {
        if (ours.Count != vbsp.Count)
            return double.PositiveInfinity;

        double best = double.PositiveInfinity;
        for (int offset = 0; offset < vbsp.Count; offset++)
        {
            double error = 0;
            for (int i = 0; i < ours.Count; i++)
                error = Math.Max(error, (ours[i] - vbsp[(i + offset) % vbsp.Count]).Length());
            best = Math.Min(best, error);
        }

        return best;
    }

    /// <summary>A polygon without the points in the middle of a straight edge.</summary>
    public static List<Vec3d> WithoutStraightCorners(List<Vec3d> polygon)
    {
        List<Vec3d> points = [.. polygon];
        for (int i = 0; i < points.Count && points.Count > 3; )
        {
            Vec3d before = (points[i] - points[(i + points.Count - 1) % points.Count]).Normalize();
            Vec3d after = (points[(i + 1) % points.Count] - points[i]).Normalize();
            if (Vec3d.Cross(before, after).Length() < 1e-3 && Vec3d.Dot(before, after) > 0)
                points.RemoveAt(i);
            else
                i++;
        }

        return points;
    }

    /// <summary>A model's nodes, depth first, front child first, as vbsp writes them.</summary>
    public static List<DNode> Nodes(GeometrySnapshot s, int model)
    {
        List<DNode> nodes = [];
        void Walk(int index)
        {
            DNode node = s.Nodes[index];
            nodes.Add(node);
            foreach (int child in (int[])[node.Child0, node.Child1])
            {
                if (child >= 0)
                    Walk(child);
            }
        }

        Walk(s.Models[model].HeadNode);
        return nodes;
    }

    /// <summary>Our nodes and leaves in the order <see cref="Elements"/> lists vbsp's.</summary>
    public static List<TreeElement> Elements(SubmodelTree tree)
    {
        List<TreeElement> elements = [];
        void Walk(TreeElement element)
        {
            elements.Add(element);
            if (element is TreeNode node)
            {
                Walk(node.Front);
                Walk(node.Back);
            }
        }

        Walk(tree.Root);
        return elements;
    }
}
