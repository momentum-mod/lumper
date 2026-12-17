namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;

[TestFixture]
public class RecordCodecTests
{
    private static IEnumerable<string> AllMaps()
    {
        return TestAssets.AllMaps();
    }

    // Decoding every record and encoding it again must give back the lump's exact bytes
    [TestCaseSource(nameof(AllMaps))]
    public void RoundTripsEveryRecord(string path)
    {
        using BspFile bsp = TestAssets.LoadMap(path);
        var format = BspFormat.From(bsp);
        var codecs = new RecordCodecs(format);

        using (Assert.EnterMultipleScope())
        {
            AssertRoundTrip(bsp, BspLumpType.Planes, codecs.Planes);
            AssertRoundTrip(bsp, BspLumpType.Vertexes, codecs.Vertexes);
            AssertRoundTrip(bsp, BspLumpType.Edges, codecs.Edges);
            AssertRoundTrip(bsp, BspLumpType.Surfedges, codecs.Surfedges);
            AssertRoundTrip(bsp, BspLumpType.Faces, codecs.Faces);
            AssertRoundTrip(bsp, BspLumpType.FacesHdr, codecs.Faces);
            AssertRoundTrip(bsp, BspLumpType.Originalfaces, codecs.Faces);
            AssertRoundTrip(bsp, BspLumpType.Nodes, codecs.Nodes);
            AssertRoundTrip(bsp, BspLumpType.Leafs, codecs.Leafs);
            AssertRoundTrip(bsp, BspLumpType.Leafbrushes, codecs.LeafBrushes);
            AssertRoundTrip(bsp, BspLumpType.Brushes, codecs.Brushes);
            AssertRoundTrip(bsp, BspLumpType.Brushsides, codecs.BrushSides);
            AssertRoundTrip(bsp, BspLumpType.Models, codecs.Models);
            AssertRoundTrip(bsp, BspLumpType.Vertnormals, codecs.VertNormals);
            AssertRoundTrip(bsp, BspLumpType.Vertnormalindices, codecs.VertNormalIndices);
            AssertRoundTrip(bsp, BrushEntityLumps.FaceBrushes, codecs.FaceBrushes);
            AssertRoundTrip(bsp, BrushEntityLumps.FaceBrushList, codecs.FaceBrushList);
            AssertRoundTrip(bsp, BspLumpType.LeafAmbientIndex, codecs.LeafAmbientIndex);
            AssertRoundTrip(bsp, BspLumpType.LeafAmbientIndexHdr, codecs.LeafAmbientIndexHdr);
            AssertRoundTrip(bsp, BspLumpType.Leafmindisttowater, codecs.LeafMinDistToWater);
            AssertRoundTrip(bsp, BspLumpType.FaceMacroTextureInfo, codecs.FaceMacroTextureInfo);
            if (format.FaceIdSize > 0)
                AssertRoundTrip(bsp, BspLumpType.Faceids, codecs.FaceIds);
        }
    }

    private static void AssertRoundTrip<T>(BspFile bsp, BspLumpType type, RecordCodec<T> codec)
    {
        byte[] original = ((UnmanagedLump<BspLumpType>)bsp.GetLump(type)).ReadDecompressed();
        string name = BrushEntityLumps.Name(type);

        var source = new LumpArray<T>(name, codec, [.. original]);
        var copy = new LumpArray<T>(name, codec, []);
        for (int i = 0; i < source.Count; i++)
            _ = copy.Add(source[i]);

        Assert.That(copy.ToArray(), Is.EqualTo(original), name);
    }

    // Values decoded from the vbsp-compiled maps by a separate script, for tm_01_box_basic (model *3): a 256-unit box centred on its origin
    public sealed record Reference(
        TriggerMakerMap Map,
        int HeadNode,
        int FirstFace,
        DNode Node,
        DPlane NodePlane,
        DFace Face,
        int LeafIndex,
        DLeaf Leaf,
        DBrush Brush,
        DBrushSide FirstSide,
        int FirstSurfedge,
        DEdge Edge,
        uint? FaceId
    )
    {
        public override string ToString()
        {
            return Map.Game;
        }
    }

    private static readonly Vector3 Min136 = new(-136);
    private static readonly Vector3 Max136 = new(136);

    private static IEnumerable<Reference> References()
    {
        // TF2 and CS:GO compile to the same records, except the brushside's last field
        foreach (TriggerMakerMap map in TestAssets.TriggerMakerMaps.Take(2))
        {
            yield return new Reference(
                map,
                HeadNode: 97,
                FirstFace: 312,
                Node: new DNode
                {
                    PlaneNum = 96,
                    Child0 = 98,
                    Child1 = -108,
                    Mins = Min136,
                    Maxs = Max136,
                    FirstFace = 312,
                    NumFaces = 1,
                },
                NodePlane: new DPlane(Vector3.UnitX, -128, 0),
                Face: new DFace
                {
                    PlaneNum = 97,
                    Side = 1,
                    OnNode = 1,
                    FirstEdge = 1480,
                    NumEdges = 4,
                    TexInfo = 20,
                    DispInfo = -1,
                    SurfaceFogVolumeId = -1,
                    Styles = DFace.NoStyles,
                    LightOfs = -1,
                    Area = 65536,
                    OrigFace = 32,
                    DynamicShadowsEnabled = true,
                },
                LeafIndex: 107,
                Leaf: new DLeaf
                {
                    Contents = 0,
                    Cluster = -1,
                    Flags = 1,
                    Mins = Min136,
                    Maxs = new Vector3(-128, 136, 136),
                    FirstLeafFace = 395,
                    NumLeafFaces = 1,
                    FirstLeafBrush = 85,
                    LeafWaterDataId = -1,
                },
                Brush: new DBrush(102, 6, 1),
                FirstSide: new DBrushSide(119, 23, 0, 0, 0),
                FirstSurfedge: 784,
                Edge: new DEdge(406, 407),
                FaceId: 181
            );
        }

        yield return new Reference(
            TestAssets.TriggerMakerMaps[2],
            HeadNode: 70,
            FirstFace: 54,
            Node: new DNode
            {
                PlaneNum = 118,
                Child0 = 71,
                Child1 = -81,
                Mins = Min136,
                Maxs = Max136,
                FirstFace = 54,
                NumFaces = 1,
            },
            NodePlane: new DPlane(Vector3.UnitX, -128, 0),
            Face: new DFace
            {
                PlaneNum = 119,
                Side = 1,
                OnNode = 1,
                FirstEdge = 376,
                NumEdges = 4,
                TexInfo = 20,
                DispInfo = -1,
                SurfaceFogVolumeId = -1,
                Styles = 0,
                LightOfs = 0,
                Area = 65536,
                OrigFace = 38,
                DynamicShadowsEnabled = true,
            },
            LeafIndex: 80,
            Leaf: new DLeaf
            {
                Contents = 0,
                Cluster = -1,
                Flags = 1,
                Mins = Min136,
                Maxs = new Vector3(-128, 136, 136),
                FirstLeafFace = 67,
                NumLeafFaces = 1,
                FirstLeafBrush = 39,
                LeafWaterDataId = -1,
            },
            Brush: new DBrush(138, 6, 1),
            FirstSide: new DBrushSide(141, 23, 0, 0, 0),
            FirstSurfedge: 245,
            Edge: new DEdge(121, 122),
            FaceId: null
        );
    }

    [TestCaseSource(nameof(References))]
    public void DecodesReferenceRecords(Reference expected)
    {
        using BspFile bsp = TestAssets.LoadMap(expected.Map.With);
        var codecs = new RecordCodecs(BspFormat.From(bsp));

        DModel model = Array(bsp, BspLumpType.Models, codecs.Models)[3];
        DNode node = Array(bsp, BspLumpType.Nodes, codecs.Nodes)[expected.HeadNode];
        DLeaf leaf = Array(bsp, BspLumpType.Leafs, codecs.Leafs)[expected.LeafIndex];
        uint brushIndex = Array(bsp, BspLumpType.Leafbrushes, codecs.LeafBrushes)[(int)leaf.FirstLeafBrush];
        DBrush brush = Array(bsp, BspLumpType.Brushes, codecs.Brushes)[(int)brushIndex];
        DFace face = Array(bsp, BspLumpType.Faces, codecs.Faces)[expected.FirstFace];
        int surfedge = Array(bsp, BspLumpType.Surfedges, codecs.Surfedges)[face.FirstEdge];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                model,
                Is.EqualTo(
                    new DModel(
                        new Vector3(-128),
                        new Vector3(128),
                        Vector3.Zero,
                        expected.HeadNode,
                        expected.FirstFace,
                        6
                    )
                )
            );
            Assert.That(node, Is.EqualTo(expected.Node));
            Assert.That(Array(bsp, BspLumpType.Planes, codecs.Planes)[node.PlaneNum], Is.EqualTo(expected.NodePlane));
            Assert.That(face, Is.EqualTo(expected.Face));
            Assert.That(node.Child1, Is.EqualTo(-(expected.LeafIndex + 1)));
            Assert.That(leaf, Is.EqualTo(expected.Leaf));
            Assert.That(brush, Is.EqualTo(expected.Brush));
            Assert.That(
                Array(bsp, BspLumpType.Brushsides, codecs.BrushSides)[brush.FirstSide],
                Is.EqualTo(expected.FirstSide)
            );
            Assert.That(surfedge, Is.EqualTo(expected.FirstSurfedge));
            Assert.That(Array(bsp, BspLumpType.Edges, codecs.Edges)[Math.Abs(surfedge)], Is.EqualTo(expected.Edge));
            if (expected.FaceId is { } faceId)
                Assert.That(Array(bsp, BspLumpType.Faceids, codecs.FaceIds)[expected.FirstFace], Is.EqualTo(faceId));
        }
    }

    private static LumpArray<T> Array<T>(BspFile bsp, BspLumpType type, RecordCodec<T> codec)
    {
        byte[] data = ((UnmanagedLump<BspLumpType>)bsp.GetLump(type)).ReadDecompressed();
        return new LumpArray<T>(BrushEntityLumps.Name(type), codec, data);
    }

    private static RecordCodecs CodecsFor(int mapIndex)
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[mapIndex].Without);
        return new RecordCodecs(BspFormat.From(bsp));
    }

    [Test]
    public void ShortBevelLayoutWritesBevelAsShort()
    {
        RecordCodecs tf2 = CodecsFor(0);
        RecordCodecs csgo = CodecsFor(1);
        byte[] shortBevel = new byte[8];
        byte[] byteBevel = new byte[8];

        tf2.BrushSides.Write(shortBevel, new DBrushSide(1, 2, -1, 1, 1));
        csgo.BrushSides.Write(byteBevel, new DBrushSide(1, 2, -1, 1, 1));

        using (Assert.EnterMultipleScope())
        {
            // Thin is lost in BSP 20
            Assert.That(shortBevel[6..], Is.EqualTo(new byte[] { 1, 0 }));
            Assert.That(byteBevel[6..], Is.EqualTo(new byte[] { 1, 1 }));
            Assert.That(tf2.BrushSides.Read(shortBevel), Is.EqualTo(new DBrushSide(1, 2, -1, 1, 0)));
        }
    }

    [Test]
    public void NarrowFieldsThrowOnOverflow()
    {
        RecordCodecs valve = CodecsFor(0);
        RecordCodecs strata = CodecsFor(2);
        byte[] buffer = new byte[128];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => valve.BrushSides.Write(buffer, new DBrushSide(70000, 0, 0, 0, 0)),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("brushside.planenum")
            );
            Assert.That(
                () => valve.Faces.Write(buffer, new DFace { TexInfo = 40000 }),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("face.texinfo")
            );
            Assert.That(
                () => valve.Nodes.Write(buffer, new DNode { Mins = new Vector3(0.5f, 0, 0) }),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("node.mins.x")
            );
            Assert.That(
                () => valve.Nodes.Write(buffer, new DNode { Maxs = new Vector3(0, 0, 40000) }),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("node.maxs.z")
            );
            Assert.That(
                () => valve.Leafs.Write(buffer, new DLeaf { Area = 512 }),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("leaf.area")
            );
            Assert.That(
                () => valve.Edges.Write(buffer, new DEdge(0, 65536)),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("edge.v[1]")
            );
            Assert.That(
                () => valve.LeafBrushes.Write(buffer, 65536),
                Throws.TypeOf<RecordOverflowException>().With.Property("Field").EqualTo("leafbrush")
            );

            // The same values fit in v25's wider fields
            Assert.That(() => strata.BrushSides.Write(buffer, new DBrushSide(70000, 0, 0, 0, 0)), Throws.Nothing);
            Assert.That(() => strata.Faces.Write(buffer, new DFace { TexInfo = 40000 }), Throws.Nothing);
            Assert.That(() => strata.Nodes.Write(buffer, new DNode { Mins = new Vector3(0.5f, 0, 0) }), Throws.Nothing);
            Assert.That(() => strata.Leafs.Write(buffer, new DLeaf { Area = 512 }), Throws.Nothing);
            Assert.That(() => strata.Edges.Write(buffer, new DEdge(0, 65536)), Throws.Nothing);
        }
    }

    [Test]
    public void FailedAddLeavesArrayUnchanged()
    {
        RecordCodecs valve = CodecsFor(0);
        var array = new LumpArray<DEdge>("LUMP_EDGES", valve.Edges, []);
        _ = array.Add(new DEdge(1, 2));

        _ = Assert.Throws<RecordOverflowException>(() => array.Add(new DEdge(1, 65536)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(array.Count, Is.EqualTo(1));
            Assert.That(array.ToArray(), Is.EqualTo(new byte[] { 1, 0, 2, 0 }));
        }
    }

    [Test]
    public void AddGrowsAndReturnsIndices()
    {
        RecordCodecs valve = CodecsFor(0);
        var array = new LumpArray<int>("LUMP_SURFEDGES", valve.Surfedges, [1, 0, 0, 0]);

        for (int i = 0; i < 1000; i++)
            Assert.That(array.Add(-i), Is.EqualTo(i + 1));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(array.Count, Is.EqualTo(1001));
            Assert.That(array.ByteLength, Is.EqualTo(4004));
            Assert.That(array[0], Is.EqualTo(1));
            Assert.That(array[1000], Is.EqualTo(-999));
            _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = array[1001]);
        }
    }

    [Test]
    public void RejectsPartialRecords()
    {
        RecordCodecs valve = CodecsFor(0);

        InvalidDataException ex = Assert.Throws<InvalidDataException>(
            () => _ = new LumpArray<DPlane>("LUMP_PLANES", valve.Planes, new byte[30])
        );
        Assert.That(ex.Message, Is.EqualTo("LUMP_PLANES is 30 bytes, which isn't a multiple of its 20-byte records"));
    }
}
