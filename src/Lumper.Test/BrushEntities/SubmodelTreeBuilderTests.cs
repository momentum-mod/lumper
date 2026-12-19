namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class SubmodelTreeBuilderTests
{
    private const int MaxCoord = 16384;

    private static readonly int[] FirstBrush = [0];
    private static readonly int[] SecondBrush = [1];
    private static readonly int[] BothBrushes = [0, 1];

    [Test]
    public void BoxSplitsOnItsSidesInAxialOrder()
    {
        SubmodelTree tree = Build(Box(-32, -32, -32, 32, 32, 32));

        // Even planes face the positive axis, so -X is x = -32 with the box in front, +X is x = 32 with the box
        // behind, and so on
        PlaneD[] expected =
        [
            new(new Vec3d(1, 0, 0), -32),
            new(new Vec3d(1, 0, 0), 32),
            new(new Vec3d(0, 1, 0), -32),
            new(new Vec3d(0, 1, 0), 32),
            new(new Vec3d(0, 0, 1), -32),
            new(new Vec3d(0, 0, 1), 32),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Nodes.Select(n => n.Plane), Is.EqualTo(expected));
            Assert.That(tree.Nodes.Select(n => n.PlaneNum % 2), Has.All.Zero);
            Assert.That(tree.Root, Is.SameAs(tree.Nodes[0]));

            // A chain: each node leads to the next on the box's side, and to an empty leaf on the other
            for (int i = 0; i < 6; i++)
            {
                TreeNode node = tree.Nodes[i];
                bool boxInFront = i % 2 == 0;
                TreeElement inside = boxInFront ? node.Front : node.Back;
                TreeElement outside = boxInFront ? node.Back : node.Front;

                Assert.That(outside, Is.TypeOf<TreeLeaf>().With.Property(nameof(TreeLeaf.Contents)).Zero, $"node {i}");
                if (i < 5)
                    Assert.That(inside, Is.SameAs(tree.Nodes[i + 1]), $"node {i}");
                else
                    Assert.That(inside, Is.TypeOf<TreeLeaf>().With.Property(nameof(TreeLeaf.Contents)).EqualTo(1));
            }

            Assert.That(tree.Leaves, Has.Count.EqualTo(7));
            Assert.That(tree.Leaves.Single(l => l.Contents != 0).Brushes, Is.EqualTo(FirstBrush));
            Assert.That(tree.Leaves.Where(l => l.Contents == 0).SelectMany(l => l.Brushes), Is.Empty);
        }
    }

    [Test]
    public void LeavesAreNumberedAsWritten()
    {
        SubmodelTree tree = Build(Box(-32, -32, -32, 32, 32, 32));

        // Depth first, front child first: the first node's front leads on, so the first leaf reached is the
        // second node's front, outside +X
        List<TreeElement> order = [];
        void Walk(TreeElement element)
        {
            order.Add(element);
            if (element is TreeNode node)
            {
                Walk(node.Front);
                Walk(node.Back);
            }
        }

        Walk(tree.Root);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Nodes, Is.EqualTo(order.OfType<TreeNode>()));
            Assert.That(tree.Leaves, Is.EqualTo(order.OfType<TreeLeaf>()));
            Assert.That(tree.Leaves[0], Is.SameAs(tree.Nodes[1].Front));
        }
    }

    [Test]
    public void LShapeSplitsFirstOnSharedPlane()
    {
        // Two boxes meeting at x = 0, the second half as deep
        SubmodelTree tree = Build(Box(-64, 0, 0, 0, 64, 64), Box(0, 0, 0, 64, 32, 64));

        using (Assert.EnterMultipleScope())
        {
            // Both brushes have a side on x = 0, which beats every other plane
            Assert.That(tree.Root.Plane, Is.EqualTo(new PlaneD(new Vec3d(1, 0, 0), 0)));
            Assert.That(SolidBrushes(tree.Root.Front), Is.EqualTo(SecondBrush));
            Assert.That(SolidBrushes(tree.Root.Back), Is.EqualTo(FirstBrush));

            // Planes both boxes share are used again on each side
            Assert.That(tree.Nodes.Count(n => n.Plane == new PlaneD(new Vec3d(0, 1, 0), 0)), Is.EqualTo(2));
            Assert.That(tree.Nodes.Count(n => n.Plane == new PlaneD(new Vec3d(0, 0, 1), 64)), Is.EqualTo(2));
        }
    }

    [Test]
    public void DisjointBoxesGetALeafEach()
    {
        SubmodelTree tree = Build(Box(-100, -32, -32, -50, 32, 32), Box(50, -32, -32, 100, 32, 32));

        List<TreeLeaf> solid = [.. tree.Leaves.Where(l => l.Contents != 0)];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(solid.Select(l => l.Brushes.Count), Has.All.EqualTo(1));
            Assert.That(solid.Select(l => l.Brushes[0]), Is.EquivalentTo(BothBrushes));
            Assert.That(solid.Select(l => l.Contents), Has.All.EqualTo(1));
            Assert.That(tree.Leaves.Where(l => l.Contents == 0).SelectMany(l => l.Brushes), Is.Empty);
        }
    }

    [TestCaseSource(nameof(SingleBrushes))]
    public void SingleBrushHasANodePerSide(ExportSolid solid)
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, solid), MaxCoord).Brushes.Single();
        SubmodelTree tree = Build(solid);

        int sides = brush.Sides.Count(s => !s.IsBevel);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Root, Is.TypeOf<TreeNode>());
            Assert.That(tree.Nodes, Has.Count.EqualTo(sides));
            Assert.That(tree.Leaves, Has.Count.EqualTo(sides + 1));
            Assert.That(tree.Leaves.Count(l => l.Contents == 1), Is.EqualTo(1));

            // Bevels never split
            Assert.That(
                tree.Nodes.Select(n => n.Plane),
                Is.EquivalentTo(brush.Sides.Where(s => !s.IsBevel).Select(s => EvenPlane(s.Plane)))
            );
        }
    }

    private static IEnumerable<TestCaseData> SingleBrushes()
    {
        yield return new TestCaseData(Box(0, 0, 0, 1, 1, 1)).SetArgDisplayNames("unit box");
        double c = Math.Cos(Math.PI / 6);
        double s = Math.Sin(Math.PI / 6);
        yield return new TestCaseData(
            FromPlanes(
                new PlaneD(new Vec3d(0, 0, 1), 64),
                new PlaneD(new Vec3d(0, 0, -1), 64),
                new PlaneD(new Vec3d(c, s, 0), 128),
                new PlaneD(new Vec3d(-c, -s, 0), 128),
                new PlaneD(new Vec3d(-s, c, 0), 64),
                new PlaneD(new Vec3d(s, -c, 0), 64)
            )
        ).SetArgDisplayNames("rotated box");
        double d = 128 / Math.Sqrt(2);
        yield return new TestCaseData(
            FromPlanes(
                new PlaneD(new Vec3d(0, 0, -1), 0),
                new PlaneD(new Vec3d(1, 0, 1).Normalize(), d),
                new PlaneD(new Vec3d(-1, 0, 1).Normalize(), d),
                new PlaneD(new Vec3d(0, 1, 1).Normalize(), d),
                new PlaneD(new Vec3d(0, -1, 1).Normalize(), d)
            )
        ).SetArgDisplayNames("pyramid");
    }

    [Test]
    public void TranslucentSidesSplitLast()
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord).Brushes[0];

        // The -X side comes first, so it would otherwise be the first split
        bool[] translucent = [.. brush.Sides.Select((_, i) => i == 0)];
        SubmodelTree tree = SubmodelTreeBuilder.Build(
            [new TreeBrush(brush, 1, translucent)],
            new PlaneIndex(),
            MaxCoord
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Nodes[^1].Plane, Is.EqualTo(new PlaneD(new Vec3d(1, 0, 0), -32)));
            Assert.That(tree.Root.Plane, Is.EqualTo(new PlaneD(new Vec3d(1, 0, 0), 32)));
        }
    }

    [Test]
    public void LeafContentsComeFromBrushes()
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord).Brushes[0];

        // Window | translucent, as for glass
        const int glass = 0x10000002;
        SubmodelTree tree = SubmodelTreeBuilder.Build([new TreeBrush(brush, glass)], new PlaneIndex(), MaxCoord);

        Assert.That(tree.Leaves.Select(l => l.Contents).Where(c => c != 0), Is.EqualTo(new[] { glass }));
    }

    [Test]
    public void RejectsNoBrushes()
    {
        Assert.Throws<ArgumentException>(() => SubmodelTreeBuilder.Build([], new PlaneIndex(), MaxCoord));
    }

    [Test]
    public void PlanePairsStartWithPositiveAxialPlane()
    {
        var planes = new PlaneIndex();
        int negative = planes.Find(new PlaneD(new Vec3d(0, -1, 0), 8));
        Vec3d slanted = new Vec3d(-1, -1, 0).Normalize();
        int slantedNum = planes.Find(new PlaneD(slanted, 8));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(negative, Is.EqualTo(1));
            Assert.That(planes[0], Is.EqualTo(new PlaneD(new Vec3d(0, 1, 0), -8)));

            // A non-axial pair starts with the plane asked for, whichever way it faces
            Assert.That(slantedNum, Is.EqualTo(2));
            Assert.That(planes[3], Is.EqualTo(new PlaneD(-slanted, -8)));
            Assert.That(planes.Count, Is.EqualTo(4));
        }
    }

    [Test]
    public void PlaneIndexReusesPlanesWithinEpsilon()
    {
        var planes = new PlaneIndex();
        int first = planes.Find(new PlaneD(new Vec3d(1, 0, 0), 10));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(planes.Find(new PlaneD(new Vec3d(1, 0, 0), 10.005)), Is.EqualTo(first));
            Assert.That(planes.Find(new PlaneD(new Vec3d(-1, 0, 0), -10)), Is.EqualTo(first + 1));
            Assert.That(planes.Find(new PlaneD(new Vec3d(1, 0, 0), 10.5)), Is.Not.EqualTo(first));
        }
    }

    [Test]
    public void PlaneIndexKeepsExistingNumbers()
    {
        PlaneD plane = new(new Vec3d(0, 0, 1), 5);
        var planes = new PlaneIndex(
            [new PlaneD(new Vec3d(1, 0, 0), 1), new PlaneD(new Vec3d(-1, 0, 0), -1), -plane, plane]
        );

        using (Assert.EnterMultipleScope())
        {
            // An existing pair keeps its order, even one that doesn't start with the positive plane
            Assert.That(planes.Find(plane), Is.EqualTo(3));
            Assert.Throws<ArgumentException>(() => _ = new PlaneIndex([plane]));
        }
    }

    private static SubmodelTree Build(params ExportSolid[] solids)
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(Entity(Vec3d.Zero, solids), MaxCoord);
        return SubmodelTreeBuilder.Build(
            [.. geometry.Brushes.Select(b => new TreeBrush(b, SubmodelTreeBuilder.ContentsSolid))],
            new PlaneIndex(),
            MaxCoord
        );
    }

    // The brushes in solid leaves under an element
    private static List<int> SolidBrushes(TreeElement element)
    {
        return element switch
        {
            TreeLeaf leaf => leaf.Contents != 0 ? [.. leaf.Brushes] : [],
            TreeNode node => [.. SolidBrushes(node.Front).Concat(SolidBrushes(node.Back)).Distinct().Order()],
            _ => [],
        };
    }

    // The plane of its pair a node uses: an axial plane faces the positive axis, others keep the side's facing
    // because the side's plane is the first of its pair to be added
    private static PlaneD EvenPlane(PlaneD plane)
    {
        bool flip = PlaneIndex.IsAxial(plane) && (plane.Normal.X < 0 || plane.Normal.Y < 0 || plane.Normal.Z < 0);
        return flip ? -plane : plane;
    }
}
