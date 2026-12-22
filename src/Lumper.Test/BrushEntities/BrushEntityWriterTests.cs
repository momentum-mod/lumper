namespace Lumper.Test.BrushEntities;

using System.Globalization;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class BrushEntityWriterTests
{
    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(Maps))]
    public void SingleBoxPassesTheIntegrityCheck(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        var before = GeometrySnapshot.Load(bsp);

        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, [Entity(null, Box(-32, -32, 0, 32, 32, 64))]);
        var after = GeometrySnapshot.Load(bsp);
        DModel model = after.Models[result.Entities[0].Model];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
            Assert.That(result.Committed, Is.True);
            Assert.That(result.Entities[0].Model, Is.EqualTo(before.Models.Count));
            Assert.That(after.Models.Count, Is.EqualTo(before.Models.Count + 1));

            // A box: 6 nodes with a face each, 1 brush of 6 sides, all on axial planes the map may already have
            Assert.That(
                result.Entities[0],
                Is.EqualTo(result.Entities[0] with { Brushes = 1, Sides = 6, Nodes = 6, Faces = 6 })
            );
            Assert.That(model.HeadNode, Is.EqualTo(before.Nodes.Count));
            Assert.That((model.FirstFace, model.NumFaces), Is.EqualTo((before.Faces.Count, 6)));

            // vbsp writes 0, not -1 as on faces
            Assert.That(
                Enumerable.Range(before.BrushSides.Count, 6).Select(i => after.BrushSides[i].DispInfo),
                Has.All.Zero
            );

            // Local to the bounds centre, which becomes the origin
            Assert.That(model.Mins, Is.EqualTo(new System.Numerics.Vector3(-32, -32, -32)));
            Assert.That(model.Maxs, Is.EqualTo(new System.Numerics.Vector3(32, 32, 32)));
            Assert.That(model.Origin, Is.EqualTo(System.Numerics.Vector3.Zero));

            // The world is untouched
            Assert.That(after.Models[0], Is.EqualTo(before.Models[0]));
            Assert.That(after.Leafs[0], Is.EqualTo(before.Leafs[0]));
        }
    }

    [TestCaseSource(nameof(Maps))]
    public void EveryTestTriggerPassesTheIntegrityCheck(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        var before = GeometrySnapshot.Load(bsp);

        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, entities);
        var after = GeometrySnapshot.Load(bsp);

        TestContext.Out.WriteLine(
            $"{map.Game}: {result.Entities.Count} entities, {result.Entities.Sum(e => e.Faces)} faces, "
                + $"{result.NewPlanes} new planes, {result.NewTexInfos} new texinfos, {result.NewTexData} new texdata"
        );
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
            Assert.That(
                result.Entities.Select(e => e.Model),
                Is.EqualTo(Enumerable.Range(before.Models.Count, entities.Count))
            );
            Assert.That(after.Brushes.Count - before.Brushes.Count, Is.EqualTo(result.Entities.Sum(e => e.Brushes)));
            Assert.That(after.Faces.Count - before.Faces.Count, Is.EqualTo(result.Entities.Sum(e => e.Faces)));

            // Nothing that was there moved
            Assert.That(Prefix(after.Planes, before.Planes), Is.True);
            Assert.That(Prefix(after.Faces, before.Faces), Is.True);
            Assert.That(Prefix(after.Nodes, before.Nodes), Is.True);
            Assert.That(Prefix(after.Leafs, before.Leafs), Is.True);
            Assert.That(Prefix(after.BrushSides, before.BrushSides), Is.True);
            Assert.That(Prefix(after.Models, before.Models), Is.True);
        }
    }

    [TestCaseSource(nameof(Maps))]
    public void SurvivesSavingAndLoading(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, TriggerConfigs.For(map).Entities);

        using var stream = new MemoryStream();
        Assert.That(
            bsp.SaveToStream(new IoHandler(new CancellationTokenSource()), stream, DesiredCompression.Unchanged),
            Is.True
        );
        stream.Position = 0;
        using BspFile reloaded = BspFile.FromStream(stream, null)!;
        var snapshot = GeometrySnapshot.Load(reloaded);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(reloaded), Is.Empty);
            Assert.That(snapshot.Models.Count, Is.EqualTo(result.Entities[^1].Model + 1));
            Assert.That(
                reloaded.GetLump<EntityLump>()!.Data.Count(e => Value(e, ExportEntity.TriggerMakerIdKey) is not null),
                Is.EqualTo(result.Entities.Count)
            );
            Assert.That(
                reloaded.GetLump<TexInfoLump>()!.Data,
                Has.Count.EqualTo(bsp.GetLump<TexInfoLump>()!.Data.Count)
            );
        }
    }

    [Test]
    public void WritesTheEntity()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        EntityLump lump = bsp.GetLump<EntityLump>()!;
        int maxHammerId = lump.Data.Max(e => int.TryParse(Value(e, "hammerid"), out int id) ? id : 0);

        ExportEntity first = Entity(new Vec3d(100, 200, 300.5), Box(68, 168, 268, 132, 232, 332));
        first.KeyValues.Add(new("wait", "1"));
        first.Outputs.Add(new ExportOutput("OnStartTouch", "!activator", "AddOutput", "gravity 0.5", 0, -1, ',', 9));
        first.Outputs.Add(new ExportOutput("OnStartTouch", "relay", "Trigger", "", 1.5f, 1, ',', 10));
        ExportEntity second = Entity(null, Box(0, 0, 0, 16, 16, 16));

        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, [first, second]);
        Entity written = lump.Data.Single(e =>
            Value(e, "hammerid") == (maxHammerId + 1).ToString(CultureInfo.InvariantCulture)
        );
        List<(string, string)> properties = [.. written.Properties.Select(p => (p.Key, p.ValueString))];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                properties,
                Is.EqualTo(
                    new (string, string)[]
                    {
                        ("model", $"*{result.Entities[0].Model}"),
                        ("classname", "trigger_multiple"),
                        ("targetname", "test"),
                        ("wait", "1"),
                        ("origin", "100 200 300.5"),
                        ("hammerid", (maxHammerId + 1).ToString(CultureInfo.InvariantCulture)),
                        ("_trigger_maker", "test"),
                        ("OnStartTouch", "!activator\u001bAddOutput\u001bgravity 0.5\u001b0\u001b-1"),
                        ("OnStartTouch", "relay\u001bTrigger\u001b\u001b1.5\u001b1"),
                    }
                )
            );

            // Outputs are real IO properties, and the next entity gets the next hammer id
            Assert.That(written.Properties.OfType<Entity.EntityProperty<EntityIo>>().Count(), Is.EqualTo(2));
            Assert.That(
                lump.Data.Count(e => Value(e, "hammerid") == (maxHammerId + 2).ToString(CultureInfo.InvariantCulture)),
                Is.EqualTo(1)
            );
        }
    }

    [Test]
    public void SkipsPointEntities()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        int entityCount = bsp.GetLump<EntityLump>()!.Data.Count;
        ExportEntity point = Entity(new Vec3d(0, 0, 0));

        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, [point, Entity(null, Box(0, 0, 0, 16, 16, 16))]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Entities, Has.Count.EqualTo(1));
            Assert.That(result.Warnings.Single(), Does.Contain("point entity"));
            Assert.That(bsp.GetLump<EntityLump>()!.Data, Has.Count.EqualTo(entityCount + 1));
        }
    }

    [Test]
    public void DryRunLeavesTheMapUnchanged()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[1].Without);
        var before = MapState.Of(bsp);

        BrushEntityWriteResult result = BrushEntityWriter.Write(
            bsp,
            TriggerConfigs.For(TestAssets.TriggerMakerMaps[1]).Entities,
            dryRun: true
        );

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.Committed, Is.False);
            Assert.That(result.Entities, Is.Not.Empty);
            Assert.That(result.NewPlanes, Is.Positive);
            before.AssertUnchanged(bsp);
        }
    }

    [Test]
    public void FailingEntityLeavesTheMapUnchanged()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        var before = MapState.Of(bsp);

        // The second solid is missing a side, after a valid entity was staged
        ExportSolid open = Box(0, 0, 0, 16, 16, 16);
        open.Sides.RemoveAt(0);
        ExportEntity[] entities =
        [
            Entity(null, Box(0, 0, 0, 16, 16, 16)),
            Entity(null, Box(32, 0, 0, 48, 16, 16), open),
        ];

        _ = Assert.Throws<BrushBuildException>(() => BrushEntityWriter.Write(bsp, entities));
        before.AssertUnchanged(bsp);
    }

    [Test]
    public void FailureAfterStagingLeavesTheMapUnchanged()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        var before = MapState.Of(bsp);

        // Geometry stages fine, then the output can't be written with the map's ESC separator
        ExportEntity entity = Entity(null, Box(0, 0, 0, 16, 16, 16));
        entity.Outputs.Add(new ExportOutput("OnTrigger", "a\u001bb", "Kill", "", 0, -1, ',', 9));

        _ = Assert.Throws<InvalidOperationException>(() => BrushEntityWriter.Write(bsp, [entity]));
        before.AssertUnchanged(bsp);
    }

    [Test]
    public void FacesMergedAcrossBrushesListThemAll()
    {
        // The CS:GO map has FACEBRUSHLIST; three boxes in a row make faces over all three brushes
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[1].Without);
        ExportEntity row = Entity(null, Box(0, 0, 0, 32, 64, 64), Box(32, 0, 0, 64, 64, 64), Box(64, 0, 0, 96, 64, 64));
        int brushCount = GeometrySnapshot.Load(bsp).Brushes.Count;

        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, [row]);
        var s = GeometrySnapshot.Load(bsp);
        DModel model = s.Models[result.Entities[0].Model];
        List<DFaceBrushList> lists =
        [
            .. Enumerable.Range(model.FirstFace, model.NumFaces).Select(i => s.FaceBrushList![i]),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
            Assert.That(lists.Count(l => l.Count == 3), Is.EqualTo(4));
            foreach (DFaceBrushList list in lists.Where(l => l.Count == 3))
            {
                IEnumerable<uint> brushes = Enumerable.Range((int)list.Start, 3).Select(i => s.FaceBrushes![i]);
                Assert.That(brushes.Order(), Is.EqualTo(Enumerable.Range(brushCount, 3).Select(i => (uint)i)));
            }
        }
    }

    [TestCaseSource(nameof(Maps))]
    public void SharesEdgesBetweenFaces(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        int edgeCount = GeometrySnapshot.Load(bsp).Edges.Count;
        BrushEntityWriteResult result = BrushEntityWriter.Write(bsp, [Entity(null, Box(0, 0, 0, 16, 16, 16))]);
        var s = GeometrySnapshot.Load(bsp);
        DModel model = s.Models[result.Entities[0].Model];
        List<int> surfedges =
        [
            .. Enumerable
                .Range(model.FirstFace, model.NumFaces)
                .SelectMany(i => Enumerable.Range(s.Faces[i].FirstEdge, s.Faces[i].NumEdges))
                .Select(i => s.Surfedges[i]),
        ];

        // A box's 12 edges are each used once each way
        using (Assert.EnterMultipleScope())
        {
            Assert.That(s.Edges.Count - edgeCount, Is.EqualTo(12));
            Assert.That(surfedges.Count(e => e > 0), Is.EqualTo(12));
            Assert.That(
                surfedges.Where(e => e < 0).Select(e => -e).Order(),
                Is.EqualTo(surfedges.Where(e => e > 0).Order())
            );
        }
    }

    private static bool Prefix<T>(LumpArray<T> after, LumpArray<T> before)
    {
        return after.Bytes[..before.ByteLength].SequenceEqual(before.Bytes);
    }

    private static string? Value(Entity entity, string key)
    {
        return entity.Properties.FirstOrDefault(p => p.Key == key)?.ValueString;
    }

    /// <summary>The map's lump objects and contents, to compare after a write that must not change it.</summary>
    private sealed record MapState(
        Dictionary<BspLumpType, Lump<BspLumpType>> Lumps,
        int Entities,
        int TexInfos,
        int TexData,
        byte[] Planes,
        byte[] Faces
    )
    {
        public static MapState Of(BspFile bsp)
        {
            var s = GeometrySnapshot.Load(bsp);
            return new MapState(
                new Dictionary<BspLumpType, Lump<BspLumpType>>(bsp.Lumps),
                bsp.GetLump<EntityLump>()!.Data.Count,
                bsp.GetLump<TexInfoLump>()!.Data.Count,
                bsp.GetLump<TexDataLump>()!.Data.Count,
                s.Planes.ToArray(),
                s.Faces.ToArray()
            );
        }

        public void AssertUnchanged(BspFile bsp)
        {
            MapState now = Of(bsp);
            using (Assert.EnterMultipleScope())
            {
                foreach ((BspLumpType type, Lump<BspLumpType> lump) in Lumps)
                    Assert.That(now.Lumps[type], Is.SameAs(lump), $"lump {type}");
                Assert.That(now.Entities, Is.EqualTo(Entities));
                Assert.That(now.TexInfos, Is.EqualTo(TexInfos));
                Assert.That(now.TexData, Is.EqualTo(TexData));
                Assert.That(now.Planes, Is.EqualTo(Planes));
                Assert.That(now.Faces, Is.EqualTo(Faces));
            }
        }
    }
}
