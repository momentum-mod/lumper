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
    /// Build our tree for an entity vbsp compiled as a model, with brush contents taken from vbsp's brushes
    /// (resolving them from materials comes later).
    /// </summary>
    public static SubmodelTree BuildOurs(GeometrySnapshot s, ExportEntity entity, int model, PlaneIndex planes)
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(entity, s.Format.MaxCoord);
        List<uint> vbspBrushes = Brushes(s, model);
        List<TreeBrush> brushes =
        [
            .. geometry.Brushes.Select(
                (brush, i) =>
                    new TreeBrush(
                        brush,
                        s.Brushes[(int)vbspBrushes[i]].Contents,
                        [.. brush.Sides.Select(side => side.Side?.Translucent == true)]
                    )
            ),
        ];
        return SubmodelTreeBuilder.Build(brushes, planes, s.Format.MaxCoord);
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
