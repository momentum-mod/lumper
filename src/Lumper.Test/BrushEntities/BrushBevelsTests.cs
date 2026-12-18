namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class BrushBevelsTests
{
    private const int MaxCoord = 16384;

    // vbsp computes bevels in floats; these bound how far its planes are from ours (largest seen: 1.4e-4, 0.025)
    private const float NormalTolerance = 2e-4f;
    private const float DistTolerance = 0.03f;

    [Test]
    public void BoxHasNoBevels()
    {
        ConvexBrush brush = Build(Box(0, 0, 0, 64, 64, 64));

        Assert.That(brush.Sides.Select(s => s.IsBevel), Has.All.False);
    }

    [Test]
    public void RotatedBoxGetsAxialBevels()
    {
        // 256 x 128 x 128 box turned 30 degrees around Z, as in test case 06. Sides given as +Z, -Z, then the
        // four vertical sides.
        double c = Math.Cos(Math.PI / 6);
        double s = Math.Sin(Math.PI / 6);
        PlaneD r1 = new(new Vec3d(c, s, 0), 128);
        PlaneD r2 = new(new Vec3d(-c, -s, 0), 128);
        PlaneD r3 = new(new Vec3d(-s, c, 0), 64);
        PlaneD r4 = new(new Vec3d(s, -c, 0), 64);
        PlaneD top = new(new Vec3d(0, 0, 1), 64);
        PlaneD bottom = new(new Vec3d(0, 0, -1), 64);

        ConvexBrush brush = Build(FromPlanes(top, bottom, r1, r2, r3, r4));

        // Bevels at the bounds for X and Y; vbsp's swaps leave the vertical sides in this order
        double xExtent = (128 * c) + (64 * s);
        double yExtent = (128 * s) + (64 * c);
        PlaneD[] expected =
        [
            new(new Vec3d(-1, 0, 0), xExtent),
            new(new Vec3d(1, 0, 0), xExtent),
            new(new Vec3d(0, -1, 0), yExtent),
            new(new Vec3d(0, 1, 0), yExtent),
            bottom,
            top,
            r4,
            r3,
            r1,
            r2,
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                brush.Sides.Select(side => side.IsBevel),
                Is.EqualTo(Enumerable.Range(0, 10).Select(i => i < 4))
            );
            for (int i = 0; i < expected.Length; i++)
            {
                Assert.That(
                    (brush.Sides[i].Plane.Normal - expected[i].Normal).Length(),
                    Is.LessThan(1e-9),
                    $"side {i}"
                );
                Assert.That(brush.Sides[i].Plane.Dist, Is.EqualTo(expected[i].Dist).Within(1e-9), $"side {i}");
            }
        }
    }

    [Test]
    public void WedgeGetsMissingAxialBevels()
    {
        // A ramp rising along X from z = 0 at x = 0 to z = 64 at x = 128: no -X side and no top
        PlaneD slope = new(new Vec3d(-64, 0, 128).Normalize(), 0);
        ConvexBrush brush = Build(
            FromPlanes(
                new PlaneD(new Vec3d(0, 0, -1), 0),
                new PlaneD(new Vec3d(0, -1, 0), 0),
                new PlaneD(new Vec3d(0, 1, 0), 64),
                new PlaneD(new Vec3d(1, 0, 0), 128),
                slope
            ),
            origin: Vec3d.Zero
        );

        using (Assert.EnterMultipleScope())
        {
            // The slope's edges run along Y or along the slope, which only give planes it already has
            Assert.That(brush.Sides, Has.Count.EqualTo(7));
            Assert.That(brush.Sides[0].Plane, Is.EqualTo(new PlaneD(new Vec3d(-1, 0, 0), 0)));
            Assert.That(brush.Sides[0].IsBevel, Is.True);
            Assert.That(brush.Sides[5].Plane, Is.EqualTo(new PlaneD(new Vec3d(0, 0, 1), 64)));
            Assert.That(brush.Sides[5].IsBevel, Is.True);
            Assert.That(brush.Sides.Count(side => side.IsBevel), Is.EqualTo(2));
            Assert.That((brush.Sides[6].Plane.Normal - slope.Normal).Length(), Is.LessThan(1e-12));
            Assert.That(brush.Sides[6].Plane.Dist, Is.EqualTo(slope.Dist));
        }
    }

    [Test]
    public void PyramidOnlyGetsAxialBevels()
    {
        // Each slanted edge only gives planes the pyramid already has, or vertical planes through its middle
        ConvexBrush brush = Build(Pyramid(), origin: Vec3d.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brush.Sides.Take(6).Select(s => s.Plane.Normal), Is.EqualTo(CanonicalAxes));
            Assert.That(brush.Sides.Select(s => s.IsBevel), Is.EqualTo(PyramidBevels));
        }
    }

    [Test]
    public void FullyRotatedBoxGetsEdgeBevelsOnTheHull()
    {
        // A 128-unit cube turned 20, 35 and 50 degrees about X, Y and Z, as in test case 07
        Vec3d[] axes = [Rotate(new Vec3d(1, 0, 0)), Rotate(new Vec3d(0, 1, 0)), Rotate(new Vec3d(0, 0, 1))];
        ConvexBrush brush = Build(
            FromPlanes([.. axes.SelectMany(a => new PlaneD[] { new(a, 64), new(-a, 64) })]),
            origin: Vec3d.Zero
        );

        Vec3d[] vertices = [.. brush.Sides.Where(s => !s.IsBevel).SelectMany(s => s.Winding!.Points)];
        List<ConvexBrushSide> bevels = [.. brush.Sides.Where(s => s.IsBevel)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brush.Sides.Take(6).Select(s => s.Plane.Normal), Is.EqualTo(CanonicalAxes));
            Assert.That(brush.Sides.Take(6).Select(s => s.IsBevel), Has.All.True);
            Assert.That(brush.Sides.Skip(6).Take(6).Select(s => s.IsBevel), Has.All.False);

            // As many as vbsp gives the cube in test case 07
            Assert.That(bevels, Has.Count.EqualTo(24));

            // Each bevel has the whole brush behind it and touches it
            foreach (ConvexBrushSide bevel in bevels)
                Assert.That(vertices.Max(bevel.Plane.DistanceTo), Is.InRange(-0.1, 0.1), $"{bevel.Plane}");

            // No plane twice
            for (int i = 0; i < brush.Sides.Count; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    Assert.That(
                        PlaneSnap.AreEqual(brush.Sides[i].Plane, brush.Sides[j].Plane),
                        Is.False,
                        $"sides {j} and {i}"
                    );
                }
            }
        }
    }

    [Test]
    public void BevelsDontShapeTheBrush()
    {
        ConvexBrush brush = Build(Pyramid(), origin: Vec3d.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brush.Sides.Single(s => s.Side?.Id == 1).Winding!.Area(), Is.EqualTo(256 * 256).Within(1e-6));
            Assert.That((brush.Mins - new Vec3d(-128, -128, 0)).Length(), Is.LessThan(1e-9));
            Assert.That((brush.Maxs - new Vec3d(128, 128, 128)).Length(), Is.LessThan(1e-9));
        }
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    /// <summary>
    /// Every test trigger's brushes, bevels included, against vbsp's:
    /// <list type="bullet">
    /// <item>our sides are vbsp's first sides, in the same order with the same bevel flags, each plane within
    /// vbsp's float error of its plane;</item>
    /// <item>vbsp's remaining sides (duplicate bevels from float error, and the axial sides it adds when writing)
    /// are within that error of one of our planes, so vbsp has no collision plane we lack.</item>
    /// </list>
    /// Where planes aren't exactly equal, the report in the test output says by how much.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspBevels(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(bsp);
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        List<string> report = [];
        int brushCount = 0;
        int exactBrushes = 0;

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            BrushEntityGeometry geometry = BrushBuilder.Build(entities[e], snapshot.Format.MaxCoord);
            List<DBrush> vbspBrushes = [.. ModelBrushes(snapshot, 3 + e).Select(i => snapshot.Brushes[(int)i])];
            if (vbspBrushes.Count != geometry.Brushes.Count)
            {
                problems.Add($"{name}: {geometry.Brushes.Count} brushes, vbsp has {vbspBrushes.Count}");
                continue;
            }

            for (int b = 0; b < geometry.Brushes.Count; b++)
            {
                brushCount++;
                string brushName = geometry.Brushes.Count > 1 ? $"{name} brush {b}" : name;
                (bool exact, List<string> brushReport) = CompareBrush(
                    snapshot,
                    brushName,
                    geometry.Brushes[b],
                    vbspBrushes[b],
                    problems
                );
                if (exact)
                    exactBrushes++;
                report.AddRange(brushReport);
            }
        }

        TestContext.Out.WriteLine(
            $"{map.Game}: {exactBrushes} of {brushCount} brushes have exactly vbsp's sides and bevels"
        );
        foreach (string line in report)
            TestContext.Out.WriteLine(line);

        Assert.That(problems, Is.Empty);
    }

    private static (bool Exact, List<string> Report) CompareBrush(
        GeometrySnapshot s,
        string name,
        ConvexBrush ours,
        DBrush vbsp,
        List<string> problems
    )
    {
        List<DBrushSide> vbspSides = [.. Enumerable.Range(vbsp.FirstSide, vbsp.NumSides).Select(i => s.BrushSides[i])];
        if (vbspSides.Count < ours.Sides.Count)
        {
            problems.Add($"{name}: {ours.Sides.Count} sides, vbsp has only {vbspSides.Count}");
            return (false, []);
        }

        int inexact = 0;
        double worstNormal = 0;
        double worstDist = 0;
        for (int i = 0; i < ours.Sides.Count; i++)
        {
            ConvexBrushSide side = ours.Sides[i];
            DPlane plane = s.Planes[(int)vbspSides[i].PlaneNum];
            string what = side.IsBevel ? "bevel" : $"side {side.Side!.Id}";

            if (vbspSides[i].Bevel != 0 != side.IsBevel)
                problems.Add(
                    $"{name}: side {i} is {what}, vbsp's {(vbspSides[i].Bevel != 0 ? "is" : "isn't")} a bevel"
                );

            (float normalError, float distError) = Error(plane, side.Plane);
            if (normalError == 0 && distError == 0)
                continue;

            inexact++;
            worstNormal = Math.Max(worstNormal, normalError);
            worstDist = Math.Max(worstDist, distError);
            if (normalError > NormalTolerance || distError > DistTolerance)
                problems.Add($"{name}: side {i} ({what}) is {side.Plane}, vbsp's is {plane.Normal} {plane.Dist}");
        }

        // vbsp's extra sides must each be one of our planes, give or take its float error
        int extraBevels = 0;
        int extraSides = 0;
        foreach (DBrushSide extra in vbspSides.Skip(ours.Sides.Count))
        {
            DPlane plane = s.Planes[(int)extra.PlaneNum];
            if (extra.Bevel != 0)
                extraBevels++;
            else
                extraSides++;

            if (
                !ours.Sides.Any(side =>
                    Error(plane, side.Plane) is { Normal: <= NormalTolerance, Dist: <= DistTolerance }
                )
            )
                problems.Add($"{name}: vbsp has an extra plane {plane.Normal} {plane.Dist} that's none of ours");
        }

        List<string> report = [];
        if (inexact > 0)
        {
            report.Add(
                $"  {name}: {inexact} of {ours.Sides.Count} planes differ from vbsp's, by up to {worstNormal:g2} in the "
                    + $"normal and {worstDist:g2} in distance"
            );
        }

        if (extraBevels + extraSides > 0)
        {
            report.Add(
                $"  {name}: vbsp has {extraBevels} duplicate bevel(s) and {extraSides} axial side(s) more, "
                    + "each a copy of one of our planes within its float error"
            );
        }

        return (inexact == 0 && extraBevels == 0, report);
    }

    private static (float Normal, float Dist) Error(DPlane vbsp, PlaneD ours)
    {
        var normal = ours.Normal.ToVector3();
        return (Vector3.Distance(vbsp.Normal, normal), Math.Abs(vbsp.Dist - (float)ours.Dist));
    }

    // A model's brushes, found through the leaves of its tree, in index order
    private static List<uint> ModelBrushes(GeometrySnapshot s, int model)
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

    private static readonly Vec3d[] CanonicalAxes =
    [
        new(-1, 0, 0),
        new(1, 0, 0),
        new(0, -1, 0),
        new(0, 1, 0),
        new(0, 0, -1),
        new(0, 0, 1),
    ];

    // In order: the -X, +X, -Y and +Y bevels, the base, the +Z bevel, then the four slopes
    private static readonly bool[] PyramidBevels = [true, true, true, true, false, true, false, false, false, false];

    // Square base at z = 0, ±128, apex at (0, 0, 128)
    private static ExportSolid Pyramid()
    {
        double d = 128 / Math.Sqrt(2);
        return FromPlanes(
            new PlaneD(new Vec3d(0, 0, -1), 0),
            new PlaneD(new Vec3d(1, 0, 1).Normalize(), d),
            new PlaneD(new Vec3d(-1, 0, 1).Normalize(), d),
            new PlaneD(new Vec3d(0, 1, 1).Normalize(), d),
            new PlaneD(new Vec3d(0, -1, 1).Normalize(), d)
        );
    }

    // Rotate 20 degrees about X, then 35 about Y, then 50 about Z
    private static Vec3d Rotate(Vec3d v)
    {
        static Vec3d About(Vec3d v, int axis, double degrees)
        {
            double c = Math.Cos(degrees * Math.PI / 180);
            double s = Math.Sin(degrees * Math.PI / 180);
            return axis switch
            {
                0 => new Vec3d(v.X, (c * v.Y) - (s * v.Z), (s * v.Y) + (c * v.Z)),
                1 => new Vec3d((c * v.X) + (s * v.Z), v.Y, (-s * v.X) + (c * v.Z)),
                _ => new Vec3d((c * v.X) - (s * v.Y), (s * v.X) + (c * v.Y), v.Z),
            };
        }

        return About(About(About(v, 0, 20), 1, 35), 2, 50);
    }

    private static ConvexBrush Build(ExportSolid solid, Vec3d? origin = null)
    {
        return BrushBuilder.Build(Entity(origin ?? Vec3d.Zero, solid), MaxCoord).Brushes.Single();
    }
}
