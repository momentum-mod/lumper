namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps.BspLumps;

/// <summary>
/// The test triggers added to a map one of whose lumps is nearly full: when they just fit, the result is valid. With
/// one record less room, nothing is written.
///
/// Run on the narrowest format (v20, mostly 16-bit indices) and the widest (v25).
/// </summary>
[TestFixture]
public class BrushEntityLimitTests
{
    /// <summary>A lump that can be filled up with harmless records.</summary>
    /// <param name="Type">The lump</param>
    /// <param name="Limit">Its limit in a format</param>
    /// <param name="Count">Its record count</param>
    /// <param name="Fill">Add this many records</param>
    private sealed record Limited(
        BspLumpType Type,
        Func<BspLimits, int> Limit,
        Func<BspFile, GeometrySnapshot, int> Count,
        Action<BspFile, GeometrySnapshot, int> Fill
    );

    private static readonly Limited[] Lumps =
    [
        new(BspLumpType.Planes, l => l.Planes, (_, s) => s.Planes.Count, (_, s, n) => AddPlanes(s, n)),
        new(BspLumpType.Vertexes, l => l.Vertexes, (_, s) => s.Vertexes.Count, (_, s, n) => Repeat(s.Vertexes, n)),
        new(BspLumpType.Edges, l => l.Edges, (_, s) => s.Edges.Count, (_, s, n) => Repeat(s.Edges, n)),
        new(BspLumpType.Surfedges, l => l.Surfedges, (_, s) => s.Surfedges.Count, (_, s, n) => Repeat(s.Surfedges, n)),
        new(BspLumpType.Faces, l => l.Faces, (_, s) => s.Faces.Count, (_, s, n) => AddFaces(s, n)),
        new(BspLumpType.Nodes, l => l.Nodes, (_, s) => s.Nodes.Count, (_, s, n) => Repeat(s.Nodes, n)),
        new(BspLumpType.Leafs, l => l.Leafs, (_, s) => s.Leafs.Count, (_, s, n) => AddLeafs(s, n)),
        new(
            BspLumpType.Leafbrushes,
            l => l.LeafBrushes,
            (_, s) => s.LeafBrushes.Count,
            (_, s, n) => Repeat(s.LeafBrushes, n)
        ),
        new(BspLumpType.Brushes, l => l.Brushes, (_, s) => s.Brushes.Count, (_, s, n) => Repeat(s.Brushes, n)),
        new(
            BspLumpType.Brushsides,
            l => l.BrushSides,
            (_, s) => s.BrushSides.Count,
            (_, s, n) => Repeat(s.BrushSides, n)
        ),
        new(BspLumpType.Models, l => l.Models, (_, s) => s.Models.Count, (_, s, n) => AddModels(s, n)),
        new(
            BspLumpType.Vertnormals,
            l => l.VertNormals,
            (_, s) => s.VertNormals!.Count,
            (_, s, n) => Repeat(s.VertNormals!, n)
        ),
        new(
            BspLumpType.Vertnormalindices,
            l => l.VertNormalIndices,
            (_, s) => s.VertNormalIndices!.Count,
            (_, s, n) => AddFaceVertices(s, n)
        ),
        new(
            BspLumpType.Texinfo,
            l => l.Texinfo,
            (bsp, _) => bsp.GetLump<TexInfoLump>()!.Data.Count,
            (bsp, _, n) => Repeat(bsp.GetLump<TexInfoLump>()!.Data, n)
        ),
        new(
            BspLumpType.Texdata,
            l => l.Texdata,
            (bsp, _) => bsp.GetLump<TexDataLump>()!.Data.Count,
            (bsp, _, n) => Repeat(bsp.GetLump<TexDataLump>()!.Data, n)
        ),
    ];

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (TriggerMakerMap map in TestAssets.TriggerMakerMaps.Where(m => m.BspVersion != 21))
        {
            BspLimits limits;
            using (BspFile bsp = TestAssets.LoadMap(map.Without))
                limits = BspFormat.From(bsp).Limits;

            // Vertex normal indices, one per corner of every face, run out before faces do unless those are limited to
            // 16 bits. v25 has no limit on texinfos.
            BspLumpType neverFull = map.BspVersion < 25 ? BspLumpType.Vertnormalindices : BspLumpType.Faces;
            foreach (Limited lump in Lumps.Where(l => l.Type != neverFull && l.Limit(limits) < int.MaxValue))
                yield return new TestCaseData(map, lump.Type).SetArgDisplayNames(map.Game, lump.Type.ToString());
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void FillsALumpToItsLimit(TriggerMakerMap map, BspLumpType type)
    {
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        using BspFile bsp = NearlyFull(map, type, entities, 0, out Limited lump, out int limit);

        _ = BrushEntityWriter.Write(bsp, entities);

        using var stream = new MemoryStream();
        Assert.That(
            bsp.SaveToStream(new IoHandler(new CancellationTokenSource()), stream, DesiredCompression.Unchanged),
            Is.True
        );
        stream.Position = 0;
        using BspFile reloaded = BspFile.FromStream(stream, null)!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(lump.Count(reloaded, GeometrySnapshot.Load(reloaded)), Is.EqualTo(limit));
            Assert.That(BspIntegrityChecker.Check(reloaded), Is.Empty);
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void OverALimitLeavesTheMapUnchanged(TriggerMakerMap map, BspLumpType type)
    {
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        using BspFile bsp = NearlyFull(map, type, entities, type == BspLumpType.Planes ? 2 : 1, out _, out int limit);
        var before = MapState.Of(bsp);

        Exception? error = Assert.Catch(() => BrushEntityWriter.Write(bsp, entities));

        TestContext.Out.WriteLine($"{error!.GetType().Name}: {error.Message}");
        before.AssertUnchanged(bsp);
        using (Assert.EnterMultipleScope())
        {
            // These are what the jobs report instead of crashing
            Assert.That(
                error,
                Is.InstanceOf<BrushEntityWriteException>()
                    .Or.InstanceOf<InvalidOperationException>()
                    .Or.InstanceOf<RecordOverflowException>()
            );
            if (error is not RecordOverflowException)
                Assert.That(error.Message, Does.Contain($"{limit}"));
        }
    }

    // A map with room for the entities in one lump, less a few records
    private static BspFile NearlyFull(
        TriggerMakerMap map,
        BspLumpType type,
        List<ExportEntity> entities,
        int missing,
        out Limited lump,
        out int limit
    )
    {
        lump = Lumps.Single(l => l.Type == type);
        int before;
        int needed;
        using (BspFile trial = TestAssets.LoadMap(map.Without))
        {
            var s = GeometrySnapshot.Load(trial);
            limit = lump.Limit(s.Format.Limits);
            before = lump.Count(trial, s);
            _ = BrushEntityWriter.Write(trial, entities);
            needed = lump.Count(trial, GeometrySnapshot.Load(trial)) - before;
        }

        Assert.That(needed, Is.Positive);
        BspFile bsp = TestAssets.LoadMap(map.Without);
        var filled = GeometrySnapshot.Load(bsp);
        lump.Fill(bsp, filled, limit - needed + missing - before);
        Replace(bsp, filled);
        Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty, "the filled map");
        return bsp;
    }

    private static void Replace(BspFile bsp, GeometrySnapshot s)
    {
        void Set<T>(BspLumpType type, LumpArray<T>? array)
        {
            if (array is not null && array.ByteLength != BspFormat.LumpLength(bsp.GetLump(type)))
                bsp.MaterializeLump(type).Data = array.ToArray();
        }

        Set(BspLumpType.Planes, s.Planes);
        Set(BspLumpType.Vertexes, s.Vertexes);
        Set(BspLumpType.Edges, s.Edges);
        Set(BspLumpType.Surfedges, s.Surfedges);
        Set(BspLumpType.Faces, s.Faces);
        Set(BspLumpType.FacesHdr, s.FacesHdr);
        Set(BrushEntityLumps.FaceBrushList, s.FaceBrushList);
        Set(BspLumpType.Faceids, s.FaceIds);
        Set(BspLumpType.FaceMacroTextureInfo, s.FaceMacroTextureInfo);
        Set(BspLumpType.Vertnormals, s.VertNormals);
        Set(BspLumpType.Vertnormalindices, s.VertNormalIndices);
        Set(BspLumpType.Nodes, s.Nodes);
        Set(BspLumpType.Leafs, s.Leafs);
        Set(BspLumpType.LeafAmbientIndex, s.LeafAmbientIndex);
        Set(BspLumpType.LeafAmbientIndexHdr, s.LeafAmbientIndexHdr);
        Set(BspLumpType.Leafmindisttowater, s.LeafMinDistToWater);
        Set(BspLumpType.Leafbrushes, s.LeafBrushes);
        Set(BspLumpType.Brushes, s.Brushes);
        Set(BspLumpType.Brushsides, s.BrushSides);
        Set(BspLumpType.Models, s.Models);
    }

    private static void Repeat<T>(LumpArray<T>? array, int count)
    {
        if (array is null)
            return;

        T last = array[^1];
        for (int i = 0; i < count; i++)
            _ = array.Add(last);
    }

    private static void Repeat<T>(List<T> list, int count)
    {
        list.AddRange(Enumerable.Repeat(list[^1], count));
    }

    private static void AddPlanes(GeometrySnapshot s, int count)
    {
        (DPlane front, DPlane back) = (s.Planes[^2], s.Planes[^1]);
        for (int i = 0; i < count; i += 2)
        {
            _ = s.Planes.Add(front);
            _ = s.Planes.Add(back);
        }
    }

    private static void AddFaces(GeometrySnapshot s, int count, int edges = 4)
    {
        DFace face = s.Faces[^1] with { FirstEdge = 0, NumEdges = edges };
        for (int i = 0; i < count; i++)
        {
            _ = s.Faces.Add(face);
            _ = s.FacesHdr?.Add(face);
        }

        Repeat(s.FaceBrushList, count);
        Repeat(s.FaceIds, count);
        Repeat(s.FaceMacroTextureInfo, count);
        Repeat(s.VertNormalIndices, count * edges);
    }

    // Triangles, then quads for the rest
    private static void AddFaceVertices(GeometrySnapshot s, int count)
    {
        int triangles = (4 - (count % 4)) % 4;
        AddFaces(s, triangles, 3);
        AddFaces(s, (count - (3 * triangles)) / 4, 4);
    }

    private static void AddLeafs(GeometrySnapshot s, int count)
    {
        Repeat(s.Leafs, count);
        Repeat(s.LeafAmbientIndex, count);
        Repeat(s.LeafAmbientIndexHdr, count);
        Repeat(s.LeafMinDistToWater, count);
    }

    // Each needs a node of its own
    private static void AddModels(GeometrySnapshot s, int count)
    {
        DModel model = s.Models[^1] with { NumFaces = 0 };
        DNode node = s.Nodes[model.HeadNode] with
        {
            Child0 = -1,
            Child1 = -1,
            FirstFace = (uint)model.FirstFace,
            NumFaces = 0,
        };
        for (int i = 0; i < count; i++)
            _ = s.Models.Add(model with { HeadNode = s.Nodes.Add(node) });
    }
}
