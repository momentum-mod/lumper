namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class SubmodelTreeBoundsTests
{
    private const int MaxCoord = 16384;

    // vbsp computes bounds in floats, from brush polygons that can be a few hundredths of a unit off on rotated
    // brushes (largest seen: 0.038)
    private const double Tolerance = 0.05;

    // Cases whose bounds must match vbsp's exactly: a box, two touching boxes and two boxes apart
    private static readonly string[] ExactCases = ["tm_01_box_basic", "tm_12_multi_touching", "tm_15_multi_disjoint"];

    [Test]
    public void BoundsAreThePaddedBoxCutByThePlanesAbove()
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord);
        SubmodelTree tree = SubmodelTreeBuilder.Build(
            [new TreeBrush(geometry.Brushes[0], SubmodelTreeBuilder.ContentsSolid)],
            new PlaneIndex(),
            MaxCoord
        );

        // The box padded by 8, cut down by each side's plane in turn (-X, +X, -Y, +Y, -Z, +Z)
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Bounds(tree.Nodes[0]), Is.EqualTo(Bounds(-40, -40, -40, 40, 40, 40)));
            Assert.That(Bounds(tree.Nodes[1]), Is.EqualTo(Bounds(-32, -40, -40, 40, 40, 40)));
            Assert.That(Bounds(tree.Nodes[2]), Is.EqualTo(Bounds(-32, -40, -40, 32, 40, 40)));
            Assert.That(Bounds(tree.Nodes[5]), Is.EqualTo(Bounds(-32, -32, -32, 32, 32, 40)));

            // The outside of -X, and the box itself
            Assert.That(Bounds(tree.Root.Back), Is.EqualTo(Bounds(-40, -40, -40, -32, 40, 40)));
            Assert.That(
                Bounds(tree.Leaves.Single(l => l.Contents != 0)),
                Is.EqualTo(Bounds(-32, -32, -32, 32, 32, 32))
            );
        }
    }

    [Test]
    public void BoundsPadTheBrushesTogether()
    {
        // Two boxes far apart: the root's bounds cover both, padded
        BrushEntityGeometry geometry = BrushBuilder.Build(
            Entity(Vec3d.Zero, Box(-100, -10, -10, -80, 10, 10), Box(80, -10, -10, 100, 10, 10)),
            MaxCoord
        );
        SubmodelTree tree = SubmodelTreeBuilder.Build(
            [.. geometry.Brushes.Select(b => new TreeBrush(b, SubmodelTreeBuilder.ContentsSolid))],
            new PlaneIndex(),
            MaxCoord
        );

        Assert.That(Bounds(tree.Root), Is.EqualTo(Bounds(-108, -18, -18, 108, 18, 18)));
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    /// <summary>
    /// Every node's and leaf's bounds against vbsp's, for every test trigger. v20 and v21 store bounds as shorts,
    /// truncated toward zero, so there ours must truncate to vbsp's value from within the tolerance; v25 stores
    /// floats.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspBounds(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(bsp);
        PlaneIndex planes = VbspTrees.Planes(snapshot);
        bool shorts = map.BspVersion < 25;
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        List<string> report = [];

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            SubmodelTree tree = VbspTrees.BuildOurs(snapshot, entities[e], 3 + e, planes);
            List<TreeElement> ours = VbspTrees.Elements(tree);
            List<VbspTrees.Element> vbsp = VbspTrees.Elements(snapshot, 3 + e);
            if (ours.Count != vbsp.Count)
            {
                problems.Add($"{name}: {ours.Count} nodes and leaves, vbsp has {vbsp.Count}");
                continue;
            }

            bool exact = ExactCases.Contains(name);
            int inexact = 0;
            double worst = 0;
            for (int i = 0; i < ours.Count; i++)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    foreach (
                        (double value, float vbspValue, string bound) in ((double, float, string)[])
                            [
                                (ours[i].Mins[axis], vbsp[i].Mins[axis], "mins"),
                                (ours[i].Maxs[axis], vbsp[i].Maxs[axis], "maxs"),
                            ]
                    )
                    {
                        double error = Error(value, vbspValue, shorts);
                        if (error == 0)
                            continue;

                        inexact++;
                        worst = Math.Max(worst, error);
                        if (exact || error > Tolerance)
                        {
                            problems.Add(
                                $"{name}: element {i} {bound}[{axis}] is {value}, vbsp's is {vbspValue}"
                                    + (shorts ? " (short)" : "")
                            );
                        }
                    }
                }
            }

            if (inexact > 0)
                report.Add($"  {name}: {inexact} bound values differ, by up to {worst:g2} before storing");
        }

        Assert.That(ExactCases.Except(entities.Select(e => e.Get("targetname"))), Is.Empty, "exact cases in the map");

        TestContext.Out.WriteLine(
            $"{map.Game}: {entities.Count - report.Count} of {entities.Count} models have exactly vbsp's bounds"
        );
        foreach (string line in report)
            TestContext.Out.WriteLine(line);

        Assert.That(problems, Is.Empty);
    }

    // 0 if ours stores as vbsp's value, otherwise how far ours is from a value that would
    private static double Error(double ours, float vbsp, bool shorts)
    {
        if (!shorts)
            return (float)ours == vbsp ? 0 : Math.Abs(ours - vbsp);

        if (Math.Truncate(ours) == vbsp)
            return 0;

        // The values that truncate to vbsp's: (v - 1, v] for negatives, [v, v + 1) for positives, and (-1, 1)
        // for zero
        double low = vbsp > 0 ? vbsp : vbsp - 1;
        double high = vbsp < 0 ? vbsp : vbsp + 1;
        return ours < low ? low - ours : ours - high;
    }

    private static (Vec3d, Vec3d) Bounds(TreeElement element)
    {
        return (element.Mins, element.Maxs);
    }

    private static (Vec3d, Vec3d) Bounds(double x0, double y0, double z0, double x1, double y1, double z1)
    {
        return (new Vec3d(x0, y0, z0), new Vec3d(x1, y1, z1));
    }
}
