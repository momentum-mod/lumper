namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class SubmodelTreeFacesTests
{
    private const int MaxCoord = 16384;

    // vbsp computes face polygons in floats; largest difference seen: 0.008, on rotated brushes in v25
    private const double Tolerance = 0.01;

    private static readonly int[] AllThree = [0, 1, 2];

    [Test]
    public void BoxHasAFacePerSideOnItsNode()
    {
        (ConvexBrush brush, SubmodelTree tree) = Build(Box(-32, -32, -32, 32, 32, 32));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Nodes.Select(n => n.Faces.Count), Has.All.EqualTo(1));
            foreach (TreeNode node in tree.Nodes)
            {
                TreeFace face = node.Faces[0];
                Assert.That(face.Winding.Area(), Is.EqualTo(64 * 64).Within(1e-9));
                Assert.That(face.Brushes, Is.EqualTo(new[] { face.Brush }));

                // On the brush side's own (outward) plane, wound clockwise seen from outside
                Assert.That(face.Side, Is.SameAs(brush.Sides.Single(s => PlaneSnap.AreEqual(s.Plane, Plane(face)))));
                Assert.That((Normal(face.Winding) - face.Side.Plane.Normal).Length(), Is.LessThan(1e-9));
            }
        }
    }

    [Test]
    public void TouchingBoxesHaveNoFacesBetweenThem()
    {
        // An L: the second box is half as deep, so half of the first box's +X side stays visible
        (_, SubmodelTree tree) = Build(Box(-64, 0, 0, 0, 64, 64), Box(0, 0, 0, 64, 32, 64));
        List<TreeFace> faces = [.. tree.Nodes.SelectMany(n => n.Faces)];

        var shared = new PlaneD(new Vec3d(1, 0, 0), 0);
        using (Assert.EnterMultipleScope())
        {
            // Both boxes' surface areas, less the shared rectangle on each
            Assert.That(faces.Sum(f => f.Winding.Area()), Is.EqualTo(24576 + 16384 - (2 * 32 * 64)).Within(1e-6));
            Assert.That(
                faces.Where(f => PlaneSnap.AreEqual(Plane(f), shared)).Sum(f => f.Winding.Area()),
                Is.EqualTo(32 * 64).Within(1e-6)
            );
            Assert.That(faces.Where(f => PlaneSnap.AreEqual(Plane(f), -shared)), Is.Empty);
        }
    }

    [Test]
    public void OverlappingBoxesShowOnlyTheirOutside()
    {
        (_, SubmodelTree tree) = Build(Box(0, 0, 0, 64, 64, 64), Box(32, 0, 0, 96, 64, 64));
        BrushEntityGeometry geometry = BrushBuilder.Build(
            Entity(Vec3d.Zero, Box(0, 0, 0, 64, 64, 64), Box(32, 0, 0, 96, 64, 64)),
            MaxCoord
        );
        List<TreeFace> faces = [.. tree.Nodes.SelectMany(n => n.Faces)];

        using (Assert.EnterMultipleScope())
        {
            // The surface of the 96 x 64 x 64 union
            Assert.That(
                faces.Sum(f => f.Winding.Area()),
                Is.EqualTo(2 * ((96 * 64) + (96 * 64) + (64 * 64))).Within(1e-6)
            );

            // No face is inside the other box
            foreach (TreeFace face in faces)
            {
                Vec3d centre = face.Winding.Centre();
                Assert.That(geometry.Brushes.Any(b => b.Sides.All(s => s.Plane.DistanceTo(centre) < -0.01)), Is.False);
            }
        }
    }

    [Test]
    public void FacesMergeAcrossBrushes()
    {
        // Three boxes in a row look like one box: its four long sides are each one face over all three brushes
        (_, SubmodelTree tree) = Build(Box(0, 0, 0, 32, 64, 64), Box(32, 0, 0, 64, 64, 64), Box(64, 0, 0, 96, 64, 64));
        List<TreeFace> faces = [.. tree.Nodes.SelectMany(n => n.Faces)];
        List<TreeFace> merged = [.. faces.Where(f => f.Brushes.Count > 1)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(faces, Has.Count.EqualTo(6));
            Assert.That(merged, Has.Count.EqualTo(4));
            foreach (TreeFace face in merged)
            {
                Assert.That(face.Brushes.Order(), Is.EqualTo(AllThree));
                Assert.That(face.Brushes[0], Is.EqualTo(face.Brush));

                // Corners left straight by the merge are dropped
                Assert.That(face.Winding.Count, Is.EqualTo(4));
                Assert.That(face.Winding.Area(), Is.EqualTo(96 * 64).Within(1e-6));
            }
        }
    }

    [Test]
    public void NodrawSidesMakeNoFaces()
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord).Brushes[0];

        // Sides are in axial order, so the last is +Z
        TreeSide[] topNodraw = [.. brush.Sides.Select((_, i) => new TreeSide(0, NoDraw: i == 5))];
        TreeSide[] allNodraw = [.. brush.Sides.Select(_ => new TreeSide(0, NoDraw: true))];

        SubmodelTree mixed = SubmodelTreeBuilder.Build(
            [new TreeBrush(brush, 1, topNodraw)],
            new PlaneIndex(),
            MaxCoord
        );
        SubmodelTree none = SubmodelTreeBuilder.Build([new TreeBrush(brush, 1, allNodraw)], new PlaneIndex(), MaxCoord);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mixed.Nodes.SelectMany(n => n.Faces).Select(f => f.Side), Is.EquivalentTo(brush.Sides.Take(5)));
            Assert.That(none.Nodes.SelectMany(n => n.Faces), Is.Empty);
        }
    }

    [Test]
    public void FacesTakeTheirSidesTexinfo()
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord).Brushes[0];
        TreeSide[] sides = [.. brush.Sides.Select((_, i) => new TreeSide(10 + i))];

        SubmodelTree tree = SubmodelTreeBuilder.Build([new TreeBrush(brush, 1, sides)], new PlaneIndex(), MaxCoord);

        foreach (TreeFace face in tree.Nodes.SelectMany(n => n.Faces))
            Assert.That(face.TexInfo, Is.EqualTo(10 + brush.Sides.ToList().IndexOf(face.Side)));
    }

    [Test]
    public void WindowsAreOnlySeenFromOutside()
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord).Brushes[0];

        // Window | translucent, as for glass
        SubmodelTree tree = SubmodelTreeBuilder.Build([new TreeBrush(brush, 0x10000002)], new PlaneIndex(), MaxCoord);
        List<TreeFace> faces = [.. tree.Nodes.SelectMany(n => n.Faces)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(faces, Has.Count.EqualTo(6));
            foreach (TreeFace face in faces)
                Assert.That((Normal(face.Winding) - face.Side.Plane.Normal).Length(), Is.LessThan(1e-9));
        }
    }

    [TestCaseSource(nameof(Shapes))]
    public void EveryFaceLiesOnItsNodesPlane(ExportSolid[] solids)
    {
        (_, SubmodelTree tree) = Build(solids);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(tree.Nodes.SelectMany(n => n.Faces), Is.Not.Empty);
            foreach (TreeNode node in tree.Nodes)
            {
                foreach (TreeFace face in node.Faces)
                {
                    Assert.That(face.PlaneNum & ~1, Is.EqualTo(node.PlaneNum));
                    Assert.That(face.Winding.Points.Max(p => Math.Abs(node.Plane.DistanceTo(p))), Is.LessThan(1e-6));
                }
            }
        }
    }

    private static IEnumerable<TestCaseData> Shapes()
    {
        yield return new TestCaseData((object)new[] { Box(0, 0, 0, 16, 64, 8) }).SetArgDisplayNames("box");
        yield return new TestCaseData(
            (object)new[] { Box(-64, 0, 0, 0, 64, 64), Box(0, 0, 0, 64, 32, 64) }
        ).SetArgDisplayNames("L");
        yield return new TestCaseData(
            (object)new[] { Box(0, 0, 0, 64, 64, 64), Box(32, 16, 16, 96, 48, 48) }
        ).SetArgDisplayNames("overlap");
        double d = 128 / Math.Sqrt(2);
        yield return new TestCaseData(
            (object)
                new[]
                {
                    FromPlanes(
                        new PlaneD(new Vec3d(0, 0, -1), 0),
                        new PlaneD(new Vec3d(1, 0, 1).Normalize(), d),
                        new PlaneD(new Vec3d(-1, 0, 1).Normalize(), d),
                        new PlaneD(new Vec3d(0, 1, 1).Normalize(), d),
                        new PlaneD(new Vec3d(0, -1, 1).Normalize(), d)
                    ),
                }
        ).SetArgDisplayNames("pyramid");
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    /// <summary>
    /// Every node's faces against vbsp's, for every test trigger: the same faces in the same order, each with the
    /// same plane, texinfo and polygon (same winding, any starting point). vbsp adds vertices along edges where
    /// another face's corner meets them (T-junctions); those are dropped before comparing.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspFaces(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(bsp);
        PlaneIndex planes = VbspTrees.Planes(snapshot);
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        int faceCount = 0;
        int tJunctionFaces = 0;
        double worst = 0;

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            SubmodelTree tree = VbspTrees.BuildOurs(snapshot, entities[e], 3 + e, planes);
            List<DNode> vbspNodes = VbspTrees.Nodes(snapshot, 3 + e);
            if (vbspNodes.Count != tree.Nodes.Count)
            {
                problems.Add($"{name}: {tree.Nodes.Count} nodes, vbsp has {vbspNodes.Count}");
                continue;
            }

            for (int n = 0; n < tree.Nodes.Count; n++)
            {
                IReadOnlyList<TreeFace> ours = tree.Nodes[n].Faces;
                List<DFace> vbsp =
                [
                    .. Enumerable
                        .Range((int)vbspNodes[n].FirstFace, (int)vbspNodes[n].NumFaces)
                        .Select(i => snapshot.Faces[i]),
                ];
                if (ours.Count != vbsp.Count)
                {
                    problems.Add($"{name} node {n}: {ours.Count} faces, vbsp has {vbsp.Count}");
                    continue;
                }

                for (int f = 0; f < ours.Count; f++)
                {
                    faceCount++;
                    List<Vec3d> polygon = VbspTrees.Polygon(snapshot, vbsp[f]);
                    List<Vec3d> withoutTJunctions = WithoutStraightCorners(polygon);
                    if (withoutTJunctions.Count != polygon.Count)
                        tJunctionFaces++;

                    string where = $"{name} node {n} face {f}";
                    if (ours[f].PlaneNum != vbsp[f].PlaneNum)
                        problems.Add($"{where}: plane {ours[f].PlaneNum}, vbsp's is {vbsp[f].PlaneNum}");
                    if (ours[f].TexInfo != vbsp[f].TexInfo)
                        problems.Add($"{where}: texinfo {ours[f].TexInfo}, vbsp's is {vbsp[f].TexInfo}");

                    double error = PolygonError([.. ours[f].Winding.Points], withoutTJunctions);
                    if (error > Tolerance)
                        problems.Add(
                            $"{where}: polygon {ours[f].Winding} differs from vbsp's {string.Join(" ", polygon)}"
                        );
                    else
                        worst = Math.Max(worst, error);
                }
            }
        }

        TestContext.Out.WriteLine(
            $"{map.Game}: {faceCount} faces compared, largest point difference {worst:g2}, "
                + $"{tJunctionFaces} of vbsp's have T-junction vertices"
        );
        Assert.That(problems, Is.Empty);
    }

    // Largest distance between matching points, over the best starting point; infinite if the counts differ
    private static double PolygonError(List<Vec3d> ours, List<Vec3d> vbsp)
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

    private static List<Vec3d> WithoutStraightCorners(List<Vec3d> polygon)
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

    private static (ConvexBrush First, SubmodelTree Tree) Build(params ExportSolid[] solids)
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(Entity(Vec3d.Zero, solids), MaxCoord);
        SubmodelTree tree = SubmodelTreeBuilder.Build(
            [.. geometry.Brushes.Select(b => new TreeBrush(b, SubmodelTreeBuilder.ContentsSolid))],
            new PlaneIndex(),
            MaxCoord
        );
        return (geometry.Brushes[0], tree);
    }

    private static PlaneD Plane(TreeFace face)
    {
        return face.Side.Plane;
    }

    private static Vec3d Normal(Winding winding)
    {
        return PlaneD.FromPoints(winding[0], winding[1], winding[2])!.Value.Normal;
    }
}
