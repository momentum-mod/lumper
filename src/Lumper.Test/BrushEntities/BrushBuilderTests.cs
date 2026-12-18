namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;

[TestFixture]
public class BrushBuilderTests
{
    private const int MaxCoord = 16384;

    [Test]
    public void BuildsBox()
    {
        ExportEntity entity = Entity(origin: new Vec3d(32, 32, 32), Box(0, 0, 0, 64, 64, 64));

        BrushEntityGeometry geometry = BrushBuilder.Build(entity, MaxCoord);
        ConvexBrush brush = geometry.Brushes.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(geometry.Origin, Is.EqualTo(new Vec3d(32, 32, 32)));
            Assert.That(geometry.OriginSource, Is.EqualTo(OriginSource.OriginKey));
            Assert.That((geometry.Mins, geometry.Maxs), Is.EqualTo((new Vec3d(-32, -32, -32), new Vec3d(32, 32, 32))));
            Assert.That((brush.Mins, brush.Maxs), Is.EqualTo((geometry.Mins, geometry.Maxs)));
            Assert.That(
                brush.Sides.Select(s => s.Plane),
                Is.EqualTo(
                    new PlaneD[]
                    {
                        new(new Vec3d(0, 0, 1), 32),
                        new(new Vec3d(0, 0, -1), 32),
                        new(new Vec3d(-1, 0, 0), 32),
                        new(new Vec3d(1, 0, 0), 32),
                        new(new Vec3d(0, -1, 0), 32),
                        new(new Vec3d(0, 1, 0), 32),
                    }
                )
            );
            Assert.That(brush.Sides.Select(s => s.Winding.Area()), Has.All.EqualTo(64 * 64));
            Assert.That(brush.Sides.Select(s => s.Thin), Has.All.False);
            Assert.That(brush.Sides.Select(s => s.Side), Is.EqualTo(entity.Solids[0].Sides));

            // Polygons face out of the brush, like the planes
            Assert.That(
                brush.Sides.Select(s => PlaneD.FromPoints(s.Winding[0], s.Winding[1], s.Winding[2])!.Value.Normal),
                Is.EqualTo(brush.Sides.Select(s => s.Plane.Normal))
            );
        }
    }

    [Test]
    public void OriginDefaultsToBoundsCentre()
    {
        BrushEntityGeometry geometry = BrushBuilder.Build(
            Entity(null, Box(0, 0, 0, 64, 64, 64), Box(100, 0, 0, 200, 10, 20)),
            MaxCoord
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(geometry.Origin, Is.EqualTo(new Vec3d(100, 32, 32)));
            Assert.That(geometry.OriginSource, Is.EqualTo(OriginSource.BoundsCentre));
            Assert.That(geometry.Brushes, Has.Count.EqualTo(2));
            Assert.That(
                (geometry.Mins, geometry.Maxs),
                Is.EqualTo((new Vec3d(-100, -32, -32), new Vec3d(100, 32, 32)))
            );
        }
    }

    [Test]
    public void OriginBrushSetsOriginTruncated()
    {
        // The origin brush's centre (10.5, -10.5, 4) is truncated toward zero, and wins over the origin key
        ExportSolid origin = Box(0, -21, 0, 21, 0, 8, ExportSolid.OriginMaterial);
        ExportEntity entity = Entity(new Vec3d(500, 500, 500), Box(0, 0, 0, 64, 64, 64), origin);

        BrushEntityGeometry geometry = BrushBuilder.Build(entity, MaxCoord);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(geometry.Origin, Is.EqualTo(new Vec3d(10, -10, 4)));
            Assert.That(geometry.OriginSource, Is.EqualTo(OriginSource.OriginBrush));
            Assert.That(geometry.Brushes.Single().Solid, Is.SameAs(entity.Solids[0]));
            Assert.That(geometry.Brushes.Single().Mins, Is.EqualTo(new Vec3d(-10, 10, -4)));
        }
    }

    [TestCase(8, true)]
    [TestCase(16, true)]
    [TestCase(17, false)]
    public void ThinSides(int height, bool verticalSidesThin)
    {
        ConvexBrush brush = BrushBuilder.Build(Entity(null, Box(0, 0, 0, 256, 256, height)), MaxCoord).Brushes[0];

        // Top and bottom have 256-unit edges; the four vertical sides have edges as long as the box is tall
        Assert.That(
            brush.Sides.Select(s => s.Thin),
            Is.EqualTo(
                new[] { false, false, verticalSidesThin, verticalSidesThin, verticalSidesThin, verticalSidesThin }
            )
        );
    }

    [Test]
    public void ThinEdgeUsesVbspEpsilon()
    {
        static Winding Rectangle(double width) =>
            new([new Vec3d(0, 0, 0), new Vec3d(0, width, 0), new Vec3d(100, width, 0), new Vec3d(100, 0, 0)]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BrushBuilder.IsThin(Rectangle(16.00003)), Is.True);
            Assert.That(BrushBuilder.IsThin(Rectangle(16.0001)), Is.False);
        }
    }

    [Test]
    public void RejectsCollinearPlanePoints()
    {
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides[2] = Side(new Vec3d(0, 0, 0), new Vec3d(0, 1, 1), new Vec3d(0, 2, 2), id: 99);

        AssertError(solid, "side 99 (line 7) has its three plane points on one line");
    }

    [Test]
    public void RejectsDuplicatePlane()
    {
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides.Add(Side(new Vec3d(0, 0, 64.005), new Vec3d(0, 64, 64.005), new Vec3d(64, 64, 64.005), id: 99));

        AssertError(solid, "side 99 (line 7) is on the same plane as side 1 (line 7)");
    }

    [Test]
    public void RejectsMirroredPlane()
    {
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides.Add(Side(new Vec3d(64, 64, 64), new Vec3d(0, 64, 64), new Vec3d(0, 0, 64), id: 99));

        AssertError(
            solid,
            "side 99 (line 7) is on the same plane as side 1 (line 7), facing the other way, so the solid has no volume"
        );
    }

    [Test]
    public void RejectsRedundantPlane()
    {
        // A second top, above the first: it never touches the solid
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides.Add(Side(new Vec3d(0, 0, 100), new Vec3d(0, 64, 100), new Vec3d(64, 64, 100), id: 99));

        AssertError(
            solid,
            "side 99 (line 7) isn't part of the solid's surface. Its plane is redundant or contradicts the other "
                + "sides; a concave shape needs one solid per convex piece"
        );
    }

    [Test]
    public void RejectsContradictoryPlane()
    {
        // A side facing up at z = -10 leaves nothing of a box above z = 0
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides.Add(Side(new Vec3d(0, 0, -10), new Vec3d(0, 64, -10), new Vec3d(64, 64, -10), id: 99));

        BrushBuildException ex = Assert.Throws<BrushBuildException>(
            () => BrushBuilder.Build(Entity(null, solid), MaxCoord)
        );
        Assert.That(ex.Message, Does.Contain("isn't part of the solid's surface"));
    }

    [Test]
    public void RejectsOpenSolid()
    {
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        solid.Sides.RemoveAt(0);

        AssertError(solid, "isn't closed, its sides don't enclose a volume");
    }

    [TestCase(16384, false)]
    [TestCase(65536, true)]
    public void ChecksCoordinateLimit(int maxCoord, bool valid)
    {
        ExportEntity entity = Entity(null, Box(16000, 0, 0, 16400, 64, 64));

        if (valid)
        {
            Assert.That(BrushBuilder.Build(entity, maxCoord).Brushes, Has.Count.EqualTo(1));
        }
        else
        {
            AssertError(entity, maxCoord, "reaches past ±16384, the largest coordinate this map allows");
        }
    }

    [Test]
    public void RejectsTooManySides()
    {
        ExportSolid solid = Box(0, 0, 0, 64, 64, 64);
        while (solid.Sides.Count <= BrushBuilder.MaxBrushSides)
            solid.Sides.Add(solid.Sides[0]);

        AssertError(solid, "has 129 sides, the most a brush can have is 128");
    }

    [Test]
    public void RejectsOnlyOriginBrushes()
    {
        ExportEntity entity = Entity(null, Box(0, 0, 0, 8, 8, 8, ExportSolid.OriginMaterial));

        BrushBuildException ex = Assert.Throws<BrushBuildException>(() => BrushBuilder.Build(entity, MaxCoord));
        Assert.That(ex.Message, Is.EqualTo("trigger_multiple 'test' (line 3) has no solids besides origin brushes"));
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    // Sides vbsp marks thin on the v25 map only, because its float clipping leaves a near-duplicate point at the
    // apex. Hammer's points for these sides are clean triangles.
    private static readonly HashSet<(string Game, int SideId)> VbspOnlyThin = [("mom", 270), ("mom", 273)];

    /// <summary>
    /// For every test trigger, our brushes are vbsp's brushes: same count and order, and each of our side planes
    /// is a non-bevel side of the matching vbsp brush, with the same thin flag where the map stores one.
    /// vbsp sometimes adds extra non-bevel sides, always axial and right next to the brush bounds.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspBrushes(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(bsp);
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            BrushEntityGeometry geometry = BrushBuilder.Build(entities[e], snapshot.Format.MaxCoord);

            if (geometry.Origin != entities[e].Origin)
                problems.Add($"{name}: origin {geometry.Origin}, the VMF says {entities[e].Origin}");

            // Test triggers are models 3 onward, in VMF order
            List<uint> vbspBrushes = ModelBrushes(snapshot, 3 + e);
            if (vbspBrushes.Count != geometry.Brushes.Count)
            {
                problems.Add($"{name}: {geometry.Brushes.Count} brushes, vbsp has {vbspBrushes.Count}");
                continue;
            }

            for (int b = 0; b < geometry.Brushes.Count; b++)
                problems.AddRange(
                    CompareBrush(snapshot, map, name, geometry.Brushes[b], snapshot.Brushes[(int)vbspBrushes[b]])
                );
        }

        Assert.That(problems, Is.Empty);
    }

    private static List<string> CompareBrush(
        GeometrySnapshot s,
        TriggerMakerMap map,
        string name,
        ConvexBrush ours,
        DBrush vbsp
    )
    {
        List<string> problems = [];
        List<DBrushSide> vbspSides =
        [
            .. Enumerable
                .Range(vbsp.FirstSide, vbsp.NumSides)
                .Select(i => s.BrushSides[i])
                .Where(side => side.Bevel == 0),
        ];
        HashSet<DBrushSide> matched = [];

        foreach (ConvexBrushSide side in ours.Sides)
        {
            DBrushSide? hit = vbspSides
                .Cast<DBrushSide?>()
                .FirstOrDefault(v => SamePlane(s.Planes[(int)v!.Value.PlaneNum], side.Plane));
            if (hit is not { } vbspSide)
            {
                problems.Add($"{name} side {side.Side.Id}: plane {side.Plane} isn't a side of vbsp's brush");
                continue;
            }

            _ = matched.Add(vbspSide);
            bool vbspThin = vbspSide.Thin != 0;
            bool storesThin = s.Format.BrushSideLayout != BrushSideLayout.Version0ShortBevel;
            if (
                storesThin
                && vbspThin != side.Thin
                && !(vbspThin && VbspOnlyThin.Contains((map.Game, side.Side.Id!.Value)))
            )
                problems.Add($"{name} side {side.Side.Id}: thin is {side.Thin}, vbsp's is {vbspThin}");
        }

        foreach (DBrushSide extra in vbspSides.Where(v => !matched.Contains(v)))
        {
            DPlane plane = s.Planes[(int)extra.PlaneNum];
            int axis = plane.Type;
            double bound = plane.Normal[axis] > 0 ? ours.Maxs[axis] : -ours.Mins[axis];
            if (axis > 2 || Math.Abs(plane.Dist - bound) > 0.05)
                problems.Add(
                    $"{name}: vbsp has an extra side {plane.Normal} {plane.Dist} that isn't next to the bounds"
                );
        }

        return problems;
    }

    private static bool SamePlane(DPlane vbsp, PlaneD ours)
    {
        var normal = ours.Normal.ToVector3();
        float dist = (float)ours.Dist;
        return (vbsp.Normal == normal && vbsp.Dist == dist)
            || (Vector3.Distance(vbsp.Normal, normal) < 2e-5 && Math.Abs(vbsp.Dist - dist) < 2e-4);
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

    private static void AssertError(ExportSolid solid, string problem)
    {
        AssertError(Entity(null, solid), MaxCoord, problem);
    }

    private static void AssertError(ExportEntity entity, int maxCoord, string problem)
    {
        BrushBuildException ex = Assert.Throws<BrushBuildException>(() => BrushBuilder.Build(entity, maxCoord));
        Assert.That(ex.Message, Is.EqualTo($"trigger_multiple 'test' (line 3), solid 1 (line 5) {problem}"));
    }

    private static ExportEntity Entity(Vec3d? origin, params ExportSolid[] solids)
    {
        var entity = new ExportEntity
        {
            ClassName = "trigger_multiple",
            TriggerMakerId = "test",
            Origin = origin,
            Line = 3,
        };
        entity.KeyValues.Add(new KeyValuePair<string, string>("targetname", "test"));
        entity.Solids.AddRange(solids);
        return entity;
    }

    // An axis-aligned box, sides in Hammer's order: top, bottom, -X, +X, -Y, +Y
    private static ExportSolid Box(
        double x0,
        double y0,
        double z0,
        double x1,
        double y1,
        double z1,
        string material = "TOOLS/TOOLSTRIGGER"
    )
    {
        var solid = new ExportSolid { Id = 1, Line = 5 };
        solid.Sides.AddRange(
            [
                Side(new Vec3d(x0, y0, z1), new Vec3d(x0, y1, z1), new Vec3d(x1, y1, z1), 1, material),
                Side(new Vec3d(x0, y1, z0), new Vec3d(x0, y0, z0), new Vec3d(x1, y0, z0), 2, material),
                Side(new Vec3d(x0, y0, z0), new Vec3d(x0, y1, z0), new Vec3d(x0, y1, z1), 3, material),
                Side(new Vec3d(x1, y1, z0), new Vec3d(x1, y0, z0), new Vec3d(x1, y0, z1), 4, material),
                Side(new Vec3d(x1, y0, z0), new Vec3d(x0, y0, z0), new Vec3d(x0, y0, z1), 5, material),
                Side(new Vec3d(x0, y1, z0), new Vec3d(x1, y1, z0), new Vec3d(x1, y1, z1), 6, material),
            ]
        );
        return solid;
    }

    private static ExportSide Side(Vec3d p0, Vec3d p1, Vec3d p2, int id, string material = "TOOLS/TOOLSTRIGGER")
    {
        return new ExportSide
        {
            Id = id,
            Points = [p0, p1, p2],
            Material = material,
            Line = 7,
        };
    }
}
