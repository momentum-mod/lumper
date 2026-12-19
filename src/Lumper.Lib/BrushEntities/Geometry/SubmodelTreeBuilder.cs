namespace Lumper.Lib.BrushEntities.Geometry;

using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Builds a brush entity's BSP tree the way vbsp builds a submodel's, so the tree comes out the same.
///
/// The tree starts from a volume covering the whole coordinate range. At each node a split plane is chosen from
/// the sides of the brushes in it, scored by how many brushes lie on it, how many polygons it would cut and how
/// evenly it divides the brushes. Axial planes score higher, translucent sides lower, and the first best
/// candidate in brush and side order wins. Only planes that cut the node's volume in two count. Brushes are
/// split across the plane and the build goes on in each half until no candidate is left, which makes a leaf.
///
/// Like vbsp, the brush list comes out reversed in each half, and that order decides later ties. Bounds and
/// faces then come from the tree's portals (see <see cref="TreePortals"/> and <see cref="TreeFaces"/>).
///
/// vbsp also carves overlapping brushes into pieces first. This doesn't: overlapping brushes are kept as they
/// are, which is harmless for triggers. Without overlaps, vbsp's carving leaves the brushes in their order.
/// </summary>
public static class SubmodelTreeBuilder
{
    public const int ContentsSolid = 0x1;

    // Bounding box sides closer than this to a plane don't count as crossing it
    private const double BoxEpsilon = 0.001;

    // Polygon points this far from a plane are on one side of it, when counting cut polygons
    private const double SplitEpsilon = 0.1;

    /// <summary>Build an entity's tree.</summary>
    /// <param name="brushes">The entity's brushes, in order</param>
    /// <param name="planes">Plane numbering; the brushes' planes are added to it, in brush and side order</param>
    /// <param name="maxCoord">Largest coordinate the map allows, see <see cref="Bsp.BspFormat.MaxCoord"/></param>
    public static SubmodelTree Build(IReadOnlyList<TreeBrush> brushes, PlaneIndex planes, int maxCoord)
    {
        if (brushes.Count == 0)
            throw new ArgumentException("A brush entity needs at least one brush", nameof(brushes));

        List<BspBrush> list = [.. brushes.Select((b, i) => FromTreeBrush(b, i, planes))];
        int[][] sidePlanes = [.. list.Select(b => b.Sides.Select(s => s.PlaneNum).ToArray())];
        var context = new Context(planes, maxCoord, brushes);

        var max = new Vec3d(maxCoord, maxCoord, maxCoord);
        var root = new TreeLeaf
        {
            Contents = 0,
            Brushes = [],
            Volume = BspBrush.FromBounds(planes, -max, max),
        };

        TreeElement top = BuildTree(context, root, list);
        if (top is not TreeNode rootNode)
            throw new InvalidOperationException("The tree has no node, which the engine can't load");

        // Portals and bounds start from the brushes' bounds
        var outside = new TreeLeaf { Contents = 0, Brushes = [] };
        TreePortals.Build(
            rootNode,
            outside,
            list.Select(b => b.Mins).Aggregate(Vec3d.Min),
            list.Select(b => b.Maxs).Aggregate(Vec3d.Max)
        );

        List<TreeNode> nodes = [];
        List<TreeLeaf> leaves = [];
        Number(rootNode, nodes, leaves);

        var tree = new SubmodelTree
        {
            Root = rootNode,
            Nodes = nodes,
            Leaves = leaves,
            Outside = outside,
        };
        TreeFaces.Build(tree, brushes, sidePlanes, planes);
        return tree;
    }

    private sealed record Context(PlaneIndex Planes, int MaxCoord, IReadOnlyList<TreeBrush> Brushes);

    private static BspBrush FromTreeBrush(TreeBrush brush, int index, PlaneIndex planes)
    {
        IReadOnlyList<ConvexBrushSide> sides = brush.Brush.Sides;
        var bsp = new BspBrush
        {
            Original = index,
            Sides =
            [
                .. sides.Select(
                    (side, i) =>
                        new BspSide
                        {
                            PlaneNum = planes.Find(side.Plane),
                            Winding = side.Winding,
                            Bevel = side.IsBevel,
                            Visible = side.Winding is not null,
                            Translucent = brush.Side(i).Translucent,
                            Source = side,
                        }
                ),
            ],
        };
        bsp.Bound();
        return bsp;
    }

    // `element` is a placeholder leaf carrying the volume; the result replaces it
    private static TreeElement BuildTree(Context context, TreeElement element, List<BspBrush> brushes)
    {
        int? planeNum = SelectSplitPlane(context, element, brushes);
        if (planeNum is not { } split)
        {
            return new TreeLeaf
            {
                Parent = element.Parent,
                Volume = element.Volume,
                Contents = LeafContents(context, brushes),
                Brushes = [.. brushes.Select(b => b.Original).Distinct()],
                Fragments = brushes,
            };
        }

        var node = new TreeNode
        {
            Parent = element.Parent,
            Volume = element.Volume,
            PlaneNum = split,
            Plane = context.Planes[split],
        };

        (List<BspBrush> front, List<BspBrush> back) = SplitBrushList(context, brushes, split);
        (BspBrush? frontVolume, BspBrush? backVolume) = element.Volume.Split(context.Planes, split, context.MaxCoord);

        var frontLeaf = new TreeLeaf
        {
            Parent = node,
            Volume = frontVolume!,
            Contents = 0,
            Brushes = [],
        };
        var backLeaf = new TreeLeaf
        {
            Parent = node,
            Volume = backVolume!,
            Contents = 0,
            Brushes = [],
        };
        node.Front = BuildTree(context, frontLeaf, front);
        node.Back = BuildTree(context, backLeaf, back);
        return node;
    }

    // The even plane of the best side to split on, or null if none can split
    private static int? SelectSplitPlane(Context context, TreeElement element, List<BspBrush> brushes)
    {
        PlaneIndex planes = context.Planes;
        int bestValue = -99999;
        int? best = null;

        // Visible sides first; non-visible ones only if no visible side can split
        for (int pass = 0; pass < 2 && best is null; pass++)
        {
            foreach (BspBrush brush in brushes)
            {
                foreach (BspSide side in brush.Sides)
                {
                    if (side.Bevel || side.Winding is null || side.OnNode || side.Tested)
                        continue;
                    if (side.Visible != (pass == 0))
                        continue;

                    int planeNum = side.PlaneNum & ~1;
                    for (TreeNode? parent = element.Parent; parent is not null; parent = parent.Parent)
                    {
                        if (parent.PlaneNum == planeNum)
                            throw new InvalidOperationException($"Plane {planeNum} was already used above");
                    }

                    // A plane that doesn't cut the volume in two would make an empty half
                    (BspBrush? front, BspBrush? back) = element.Volume.Split(planes, planeNum, context.MaxCoord);
                    if (front is null || back is null)
                        continue;

                    int fronts = 0;
                    int backs = 0;
                    int facing = 0;
                    int splits = 0;
                    int epsilonBrushes = 0;
                    foreach (BspBrush test in brushes)
                    {
                        int s = TestBrushToPlane(planes, test, planeNum, out int brushSplits, ref epsilonBrushes);
                        splits += brushSplits;
                        test.TestSide = s;

                        // A brush with a side on this plane doesn't need it scored again
                        if ((s & PlaneSides.Facing) != 0)
                        {
                            facing++;
                            foreach (BspSide testSide in test.Sides)
                            {
                                if ((testSide.PlaneNum & ~1) == planeNum)
                                    testSide.Tested = true;
                            }
                        }

                        if ((s & PlaneSides.Front) != 0)
                            fronts++;
                        if ((s & PlaneSides.Back) != 0)
                            backs++;
                    }

                    int value = (5 * facing) - (5 * splits) - Math.Abs(fronts - backs);
                    if (PlaneIndex.IsAxial(planes[planeNum]))
                        value += 5;
                    value -= epsilonBrushes * 1000;
                    if (side.Translucent)
                        value -= 500;

                    if (value > bestValue)
                    {
                        bestValue = value;
                        best = planeNum;
                        foreach (BspBrush test in brushes)
                            test.SplitSide = test.TestSide;
                    }
                }
            }
        }

        foreach (BspSide side in brushes.SelectMany(b => b.Sides))
            side.Tested = false;

        return best;
    }

    // Which sides of a plane a brush is on, and how many of its visible polygons the plane cuts. Counts the
    // brush in epsilonBrushes if it reaches less than a unit past the plane on a side.
    private static int TestBrushToPlane(
        PlaneIndex planes,
        BspBrush brush,
        int planeNum,
        out int splits,
        ref int epsilonBrushes
    )
    {
        splits = 0;

        foreach (BspSide side in brush.Sides)
        {
            if (side.PlaneNum == planeNum)
                return PlaneSides.Back | PlaneSides.Facing;
            if (side.PlaneNum == (planeNum ^ 1))
                return PlaneSides.Front | PlaneSides.Facing;
        }

        PlaneD plane = planes[planeNum];
        int s = BoxOnPlaneSide(brush.Mins, brush.Maxs, plane);
        if (s != PlaneSides.Both)
            return s;

        double dFront = 0;
        double dBack = 0;
        foreach (BspSide side in brush.Sides)
        {
            if (side.OnNode || !side.Visible || side.Winding is null)
                continue;

            bool front = false;
            bool back = false;
            foreach (Vec3d point in side.Winding.Points)
            {
                double d = plane.DistanceTo(point);
                dFront = Math.Max(dFront, d);
                dBack = Math.Min(dBack, d);
                front |= d > SplitEpsilon;
                back |= d < -SplitEpsilon;
            }

            if (front && back)
                splits++;
        }

        if (dFront is > 0 and < 1 || dBack is < 0 and > -1)
            epsilonBrushes++;

        return s;
    }

    private static int BoxOnPlaneSide(Vec3d mins, Vec3d maxs, PlaneD plane)
    {
        int side = 0;

        // Node planes are even, and an axial even plane faces the positive axis
        if (PlaneIndex.IsAxial(plane))
        {
            int axis =
                Math.Abs(plane.Normal.X) == 1 ? 0
                : Math.Abs(plane.Normal.Y) == 1 ? 1
                : 2;
            if (maxs[axis] > plane.Dist + BoxEpsilon)
                side |= PlaneSides.Front;
            if (mins[axis] < plane.Dist - BoxEpsilon)
                side |= PlaneSides.Back;
            return side;
        }

        // The box corners farthest in front of and behind the plane
        Vec3d front = new(
            plane.Normal.X < 0 ? mins.X : maxs.X,
            plane.Normal.Y < 0 ? mins.Y : maxs.Y,
            plane.Normal.Z < 0 ? mins.Z : maxs.Z
        );
        Vec3d back = new(
            plane.Normal.X < 0 ? maxs.X : mins.X,
            plane.Normal.Y < 0 ? maxs.Y : mins.Y,
            plane.Normal.Z < 0 ? maxs.Z : mins.Z
        );

        // vbsp's epsilon test isn't symmetric: a box ending just short of the plane still counts as behind it
        if (plane.DistanceTo(front) >= BoxEpsilon)
            side = PlaneSides.Front;
        if (plane.DistanceTo(back) < BoxEpsilon)
            side |= PlaneSides.Back;
        return side;
    }

    // Each brush goes to the side it was found on when the plane was chosen, split if on both. Sides on the
    // plane are marked so they aren't chosen again. Each list comes out in reverse, as in vbsp.
    private static (List<BspBrush> Front, List<BspBrush> Back) SplitBrushList(
        Context context,
        List<BspBrush> brushes,
        int planeNum
    )
    {
        List<BspBrush> front = [];
        List<BspBrush> back = [];
        foreach (BspBrush brush in brushes)
        {
            if (brush.SplitSide == PlaneSides.Both)
            {
                (BspBrush? f, BspBrush? b) = brush.Split(context.Planes, planeNum, context.MaxCoord);
                if (f is not null)
                    front.Add(f);
                if (b is not null)
                    back.Add(b);
                continue;
            }

            BspBrush copy = brush.Copy();
            if ((brush.SplitSide & PlaneSides.Facing) != 0)
            {
                foreach (BspSide side in copy.Sides)
                {
                    if ((side.PlaneNum & ~1) == planeNum)
                        side.OnNode = true;
                }
            }

            if ((brush.SplitSide & PlaneSides.Front) != 0)
                front.Add(copy);
            else if ((brush.SplitSide & PlaneSides.Back) != 0)
                back.Add(copy);
        }

        front.Reverse();
        back.Reverse();
        return (front, back);
    }

    // OR of the brushes' contents, except that a solid brush whose sides are all on nodes fills the leaf
    private static int LeafContents(Context context, List<BspBrush> brushes)
    {
        int contents = 0;
        foreach (BspBrush brush in brushes)
        {
            int brushContents = context.Brushes[brush.Original].Contents;
            if ((brushContents & ContentsSolid) != 0 && brush.Sides.All(s => s.OnNode))
                return ContentsSolid;

            contents |= brushContents;
        }

        return contents;
    }

    private static void Number(TreeNode node, List<TreeNode> nodes, List<TreeLeaf> leaves)
    {
        nodes.Add(node);
        foreach (TreeElement child in (TreeElement[])[node.Front, node.Back])
        {
            if (child is TreeLeaf leaf)
                leaves.Add(leaf);
            else
                Number((TreeNode)child, nodes, leaves);
        }
    }
}
