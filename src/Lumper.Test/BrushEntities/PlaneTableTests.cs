namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class PlaneTableTests
{
    private const int MaxCoord = 16384;

    private static readonly Vec3d X = new(1, 0, 0);
    private static readonly Vec3d Z = new(0, 0, 1);

    [Test]
    public void FindsPlanesAcrossWholeUnits()
    {
        // A stored plane just under 8 still matches one at 8
        var planes = new PlaneIndex([new PlaneD(X, 7.995), new PlaneD(-X, -7.995)]);

        Assert.That(planes.Find(new PlaneD(X, 8.002)), Is.Zero);
    }

    [Test]
    public void LowestIndexWinsAmongMatches()
    {
        PlaneD low = new(X, 10.496);
        PlaneD high = new(X, 10.504);
        var lowFirst = new PlaneIndex([low, -low, high, -high]);
        var highFirst = new PlaneIndex([high, -high, low, -low]);

        using (Assert.EnterMultipleScope())
        {
            // 10.5 is within the epsilon of both
            Assert.That(lowFirst.Find(new PlaneD(X, 10.5)), Is.Zero);
            Assert.That(highFirst.Find(new PlaneD(X, 10.5)), Is.Zero);
            Assert.That(highFirst.Find(new PlaneD(X, 10.499)), Is.Zero);
        }
    }

    [Test]
    public void TryFindAndResolveDontAdd()
    {
        PlaneD stored = new(Z, 32.004);
        var planes = new PlaneIndex([stored, -stored]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(planes.TryFind(new PlaneD(Z, 32), out int found), Is.True);
            Assert.That(found, Is.Zero);
            Assert.That(planes.TryFind(new PlaneD(Z, 40), out int missing), Is.False);
            Assert.That(missing, Is.EqualTo(-1));

            // A match gives the stored values; no match gives the plane, snapped
            Assert.That(planes.Resolve(new PlaneD(Z, 32)), Is.EqualTo(stored));
            Assert.That(planes.Resolve(new PlaneD(Z, 40.003)), Is.EqualTo(new PlaneD(Z, 40)));
            Assert.That(planes.Count, Is.EqualTo(2));
        }
    }

    [Test]
    public void StoresNewPlanesAsFloats()
    {
        var planes = new PlaneIndex(storeAsFloat: true);
        Vec3d normal = new Vec3d(1, 2, 3).Normalize();
        PlaneD stored = planes[planes.Find(new PlaneD(normal, 10.123456789))];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stored.Normal.X, Is.EqualTo((double)(float)normal.X));
            Assert.That(stored.Normal.Y, Is.EqualTo((double)(float)normal.Y));
            Assert.That(stored.Normal.Z, Is.EqualTo((double)(float)normal.Z));
            Assert.That(stored.Dist, Is.EqualTo((double)10.123456789f));
            Assert.That(planes[1], Is.EqualTo(-stored));
        }
    }

    [Test]
    public void BrushesUseStoredPlanes()
    {
        // The map has a plane just off the box's top; vbsp builds the brush on the map's plane
        PlaneD stored = new(Z, 32.004);
        var planes = new PlaneIndex([stored, -stored]);

        ConvexBrush brush = BrushBuilder
            .Build(Entity(Vec3d.Zero, Box(-32, -32, -32, 32, 32, 32)), MaxCoord, planes)
            .Brushes[0];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brush.Sides.Select(s => s.Plane), Does.Contain(stored));
            Assert.That(brush.Maxs.Z, Is.EqualTo(32.004));

            // The other sides' planes were added: the new pairs after the stored one
            Assert.That(planes.Count, Is.EqualTo(2 + (5 * 2)));
        }
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(Maps))]
    public void KeepsTheMapsPlanes(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        var snapshot = GeometrySnapshot.Load(bsp);
        var table = new PlaneTable(snapshot);

        // The odd plane of the last pair finds itself, not a new pair
        int existing = snapshot.Planes.Count - 2;
        DPlane record = snapshot.Planes[existing + 1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.FirstNew, Is.EqualTo(snapshot.Planes.Count));
            Assert.That(
                table.Find(new PlaneD(Vec3d.FromVector3(record.Normal), record.Dist)),
                Is.EqualTo(existing + 1)
            );
            Assert.That(table.NewCount, Is.Zero);
            Assert.That(table.NewRecords(), Is.Empty);
        }
    }

    [TestCaseSource(nameof(Maps))]
    public void AppendsNewPlanesInPairs(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        var table = new PlaneTable(GeometrySnapshot.Load(bsp));

        Vec3d slanted = new Vec3d(-3, 1, 7).Normalize();
        int slantedNum = table.Find(new PlaneD(slanted, 1234.5));
        int axialNum = table.Find(new PlaneD(new Vec3d(0, -1, 0), 4321.5));
        List<DPlane> records = [.. table.NewRecords()];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(slantedNum, Is.EqualTo(table.FirstNew));
            Assert.That(axialNum, Is.EqualTo(table.FirstNew + 3));
            Assert.That(records, Has.Count.EqualTo(4));

            Assert.That(records[0].Normal, Is.EqualTo(slanted.ToVector3()));
            Assert.That(records[0].Dist, Is.EqualTo(1234.5f));
            Assert.That(records[1].Normal, Is.EqualTo(-slanted.ToVector3()));
            Assert.That(records[1].Dist, Is.EqualTo(-1234.5f));
            Assert.That(records[0].Type, Is.EqualTo(BspIntegrityChecker.PlaneType(records[0].Normal)));

            // An axial pair starts facing the positive axis
            Assert.That(records[2], Is.EqualTo(new DPlane(new System.Numerics.Vector3(0, 1, 0), -4321.5f, 1)));
            Assert.That(records[3], Is.EqualTo(new DPlane(new System.Numerics.Vector3(0, -1, 0), 4321.5f, 1)));
        }
    }

    [Test]
    public void RejectsMorePlanesThanTheFormatAllows()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        var snapshot = GeometrySnapshot.Load(bsp);
        var table = new PlaneTable(snapshot);
        int room = snapshot.Format.Limits.Planes - snapshot.Planes.Count;

        // Distinct planes, half a unit apart
        for (int i = 0; i < room / 2; i++)
            _ = table.Find(new PlaneD(X, 0.5 + i));

        Assert.Throws<InvalidOperationException>(() => table.Find(new PlaneD(X, 0.5 + (room / 2))));
    }

    /// <summary>
    /// Every test trigger built against the map without triggers, as the job will, against vbsp's trees: the
    /// same nodes and leaves, with node planes of the same value and facing, and leaves with the same contents
    /// and brushes. Planes the world already has are shared with it.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void BuildsLikeVbspAgainstTheMapWithoutTriggers(TriggerMakerMap map)
    {
        using BspFile without = TestAssets.LoadMap(map.Without);
        using BspFile with = TestAssets.LoadMap(map.With);
        var vbsp = GeometrySnapshot.Load(with);
        var table = new PlaneTable(GeometrySnapshot.Load(without));
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        int nodes = 0;
        int sharedNodes = 0;

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            int model = 3 + e;
            BrushEntityGeometry geometry = BrushBuilder.Build(entities[e], vbsp.Format.MaxCoord, table.Index);
            List<uint> vbspBrushes = VbspTrees.Brushes(vbsp, model);
            SubmodelTree tree = SubmodelTreeBuilder.Build(
                [.. geometry.Brushes.Select((b, i) => new TreeBrush(b, vbsp.Brushes[(int)vbspBrushes[i]].Contents))],
                table.Index,
                vbsp.Format.MaxCoord
            );

            List<TreeElement> ours = VbspTrees.Elements(tree);
            List<object> theirs = VbspElements(vbsp, model);
            if (ours.Count != theirs.Count)
            {
                problems.Add($"{name}: {ours.Count} nodes and leaves, vbsp has {theirs.Count}");
                continue;
            }

            for (int i = 0; i < ours.Count; i++)
            {
                switch ((ours[i], theirs[i]))
                {
                    case (TreeNode node, DPlane plane):
                        nodes++;
                        if (node.PlaneNum < table.FirstNew)
                            sharedNodes++;

                        double normalError = (node.Plane.Normal - Vec3d.FromVector3(plane.Normal)).Length();
                        double distError = Math.Abs(node.Plane.Dist - plane.Dist);
                        if (normalError > 1e-4 || distError > 1e-3)
                            problems.Add(
                                $"{name} element {i}: node plane {node.Plane}, vbsp's is {plane.Normal} {plane.Dist}"
                            );
                        break;
                    case (TreeLeaf leaf, (int contents, List<int> brushes)):
                        if (leaf.Contents != contents || !leaf.Brushes.SequenceEqual(brushes))
                            problems.Add($"{name} element {i}: leaf differs from vbsp's");
                        break;
                    default:
                        problems.Add($"{name} element {i}: a node where vbsp has a leaf, or the other way round");
                        break;
                }
            }
        }

        TestContext.Out.WriteLine(
            $"{map.Game}: {nodes} nodes, {sharedNodes} on planes the map already had, {table.NewCount} planes added"
        );
        using (Assert.EnterMultipleScope())
        {
            Assert.That(problems, Is.Empty);
            Assert.That(sharedNodes, Is.Positive);
        }
    }

    // vbsp's model tree in write order: node planes, and leaves as (contents, brush indices in the model)
    private static List<object> VbspElements(GeometrySnapshot s, int model)
    {
        List<uint> brushes = VbspTrees.Brushes(s, model);
        List<object> elements = [];
        void Walk(int index)
        {
            DNode node = s.Nodes[index];
            elements.Add(s.Planes[node.PlaneNum]);
            foreach (int child in (int[])[node.Child0, node.Child1])
            {
                if (child >= 0)
                {
                    Walk(child);
                    continue;
                }

                DLeaf leaf = s.Leafs[-(child + 1)];
                List<int> leafBrushes =
                [
                    .. Enumerable
                        .Range(0, (int)leaf.NumLeafBrushes)
                        .Select(i => brushes.IndexOf(s.LeafBrushes[(int)(leaf.FirstLeafBrush + i)])),
                ];
                elements.Add((leaf.Contents, leafBrushes));
            }
        }

        Walk(s.Models[model].HeadNode);
        return elements;
    }
}
