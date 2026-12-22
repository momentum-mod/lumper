namespace Lumper.Test.BrushEntities;

using System.Numerics;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;

[TestFixture]
public class BspIntegrityCheckerTests
{
    // In the compiled Trigger Maker maps, tm_01_box_basic is model 3; its head node is 97 in TF2/CS:GO
    private const int Model = 3;
    private const int HeadNode = 97;

    private static IEnumerable<string> AllMaps()
    {
        return TestAssets.AllMaps();
    }

    [TestCaseSource(nameof(AllMaps))]
    public void UntouchedMapsPass(string path)
    {
        using BspFile bsp = TestAssets.LoadMap(path);

        Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
    }

    [Test]
    public void OddNodePlane()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Nodes, c => c.Nodes, HeadNode, n => n with { PlaneNum = n.PlaneNum + 1 }),
            $"LUMP_NODES[{HeadNode}]: plane 97 must be an even plane index"
        );
    }

    [Test]
    public void NodeChildOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Nodes, c => c.Nodes, HeadNode, n => n with { Child1 = -100000 }),
            $"LUMP_NODES[{HeadNode}]: child -100000 out of range"
        );
    }

    [Test]
    public void NodeSharedBetweenModels()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Nodes, c => c.Nodes, HeadNode, n => n with { Child0 = 0 }),
            "LUMP_NODES[0] is reached twice (from LUMP_MODELS[3])"
        );
    }

    [Test]
    public void HeadNodeIsLeaf()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Models, c => c.Models, Model, m => m with { HeadNode = -1 }),
            "LUMP_MODELS[3]: head node -1 must be a node"
        );
    }

    [Test]
    public void ModelFaceNotOnNode()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Models, c => c.Models, Model, m => m with { NumFaces = m.NumFaces + 1 }),
            "LUMP_FACES[318] belongs to LUMP_MODELS[3] but isn't on any of its nodes"
        );
    }

    [Test]
    public void NodeFaceOnWrongPlane()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Faces, c => c.Faces, 312, f => f with { PlaneNum = 0, Side = 0 }),
            $"LUMP_FACES[312] is on LUMP_NODES[{HeadNode}] but not on its plane"
        );
    }

    [TestCase(312, true)]
    [TestCase(313, false)]
    public void NodeFaceOnWrongPlaneIsOnlyAnErrorOnNewFaces(int firstNewFace, bool isError)
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].With);
        Edit(bsp, BspLumpType.Faces, c => c.Faces, 312, f => f with { PlaneNum = 0, Side = 0 });

        string error = $"LUMP_FACES[312] is on LUMP_NODES[{HeadNode}] but not on its plane";
        Assert.That(BspIntegrityChecker.Check(bsp, firstNewFace), isError ? Has.Member(error) : Is.Empty);
    }

    [Test]
    public void NodeFaceNotMarkedOnNode()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Faces, c => c.Faces, 312, f => f with { OnNode = 0 }),
            $"LUMP_FACES[312] is on LUMP_NODES[{HeadNode}] but isn't marked as on a node"
        );
    }

    [Test]
    public void FaceSideMismatch()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Faces, c => c.Faces, 312, f => f with { Side = 0 }),
            "LUMP_FACES[312]: side 0 doesn't match plane 97"
        );
    }

    [Test]
    public void FaceEdgesOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Faces, c => c.Faces, 0, f => f with { FirstEdge = 100000 }),
            "LUMP_FACES[0]: edges 100000+4 point past the end of LUMP_SURFEDGES"
        );
    }

    [Test]
    public void EdgeOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Edges, c => c.Edges, 1, e => e with { V0 = 60000 }),
            "LUMP_EDGES[1] points past the end of LUMP_VERTEXES (683)"
        );
    }

    [Test]
    public void SurfedgeOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Surfedges, c => c.Surfedges, 0, _ => -5000),
            "LUMP_SURFEDGES[0] = -5000 points past the end of LUMP_EDGES (1570)"
        );
    }

    [Test]
    public void PlanesNotAPair()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Planes, c => c.Planes, 1, p => p with { Dist = p.Dist + 1 }),
            "LUMP_PLANES[0] and [1] aren't an opposite pair"
        );
    }

    [Test]
    public void PlaneTypeWrong()
    {
        AssertError(
            0,
            bsp =>
            {
                Edit(bsp, BspLumpType.Planes, c => c.Planes, 0, p => p with { Type = 4 });
                Edit(bsp, BspLumpType.Planes, c => c.Planes, 1, p => p with { Type = 4 });
            },
            "LUMP_PLANES[0] has type 4, expected 2"
        );
    }

    [Test]
    public void LeafBrushOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Leafbrushes, c => c.LeafBrushes, 0, _ => 60000),
            "LUMP_LEAFBRUSHES[0] points past the end of LUMP_BRUSHES"
        );
    }

    [Test]
    public void BadBevel()
    {
        AssertError(
            1,
            bsp => Edit(bsp, BspLumpType.Brushsides, c => c.BrushSides, 0, b => b with { Bevel = 2 }),
            "LUMP_BRUSHSIDES[0]: bevel is 2"
        );
    }

    [Test]
    public void HdrFaceGeometryDiffers()
    {
        AssertError(
            2,
            bsp => Edit(bsp, BspLumpType.FacesHdr, c => c.Faces, 5, f => f with { NumEdges = f.NumEdges + 1 }),
            "LUMP_FACES_HDR[5] has different geometry from LUMP_FACES[5]"
        );
    }

    [Test]
    public void FaceBrushOutOfRange()
    {
        AssertError(
            1,
            bsp =>
                Edit(bsp, BrushEntityLumps.FaceBrushList, c => c.FaceBrushList, 0, _ => new DFaceBrushList(1, 60000)),
            "LUMP_FACEBRUSHLIST[0]: brush 60000 points past the end of LUMP_BRUSHES"
        );
    }

    [Test]
    public void VertNormalIndexOutOfRange()
    {
        AssertError(
            0,
            bsp => Edit(bsp, BspLumpType.Vertnormalindices, c => c.VertNormalIndices, 0, _ => 60000),
            "LUMP_VERTNORMALINDICES[0] points past the end of LUMP_VERTNORMALS"
        );
    }

    [Test]
    public void ReportsPreconditionFailures()
    {
        AssertError(
            0,
            bsp => bsp.MaterializeLump(BspLumpType.Leafs).Data[0] = 0,
            "LUMP_LEAFS: leaf 0 must be the solid leaf"
        );
    }

    [Test]
    public void ChecksAppendedRecords()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        var snapshot = GeometrySnapshot.Load(bsp);
        int texInfoCount = bsp.GetLump<TexInfoLump>()!.Data.Count;

        _ = snapshot.Models.Add(new DModel(Vector3.Zero, Vector3.One, Vector3.Zero, snapshot.Nodes.Count, 0, 0));

        Assert.That(
            BspIntegrityChecker.Check(snapshot, texInfoCount),
            Has.Member($"LUMP_MODELS[{snapshot.Models.Count - 1}]: head node {snapshot.Nodes.Count} must be a node")
        );
    }

    [Test]
    public void CapsErrorCount()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);

        // Every face's texinfo is out of range
        IReadOnlyList<string> errors = BspIntegrityChecker.Check(GeometrySnapshot.Load(bsp), texInfoCount: 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors, Has.Count.EqualTo(BspIntegrityChecker.MaxErrors + 1));
            Assert.That(errors[^1], Does.Match(@"^\.\.\. and \d+ more$"));
        }
    }

    [TestCase(1, 0, 0, 0)]
    [TestCase(0, -1, 0, 1)]
    [TestCase(0, 0, 1, 2)]
    [TestCase(0.8f, 0.6f, 0, 3)]
    [TestCase(0.6f, -0.8f, 0, 4)]
    [TestCase(0.6f, 0, -0.8f, 5)]
    [TestCase(0.6f, 0.6f, 0.52915f, 3)]
    public void PlaneType(float x, float y, float z, int expected)
    {
        Assert.That(BspIntegrityChecker.PlaneType(new Vector3(x, y, z)), Is.EqualTo(expected));
    }

    private static void AssertError(int mapIndex, Action<BspFile> doctor, string expectedError)
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[mapIndex].With);
        doctor(bsp);

        Assert.That(BspIntegrityChecker.Check(bsp), Has.Member(expectedError));
    }

    // Decode one record of a lump, change it, and write it back
    private static void Edit<T>(
        BspFile bsp,
        BspLumpType type,
        Func<RecordCodecs, RecordCodec<T>> codec,
        int index,
        Func<T, T> change
    )
    {
        RecordCodec<T> recordCodec = codec(new RecordCodecs(BspFormat.From(bsp)));
        RawLump<BspLumpType> lump = bsp.MaterializeLump(type);
        Span<byte> record = lump.Data.AsSpan(index * recordCodec.Size, recordCodec.Size);

        recordCodec.Write(record, change(recordCodec.Read(record)));
    }
}
