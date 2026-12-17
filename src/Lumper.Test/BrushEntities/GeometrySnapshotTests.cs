namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;

[TestFixture]
public class GeometrySnapshotTests
{
    private static IEnumerable<string> AllMaps()
    {
        return TestAssets.AllMaps();
    }

    [TestCaseSource(nameof(AllMaps))]
    public void LoadsEveryMap(string path)
    {
        using BspFile bsp = TestAssets.LoadMap(path);
        var snapshot = GeometrySnapshot.Load(bsp);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.Planes.Count, Is.EqualTo(LumpLength(bsp, BspLumpType.Planes) / BspFormat.PlaneSize));
            Assert.That(
                snapshot.Faces.Count,
                Is.EqualTo(LumpLength(bsp, BspLumpType.Faces) / snapshot.Format.FaceSize)
            );
            Assert.That(
                snapshot.Leafs.Count,
                Is.EqualTo(LumpLength(bsp, BspLumpType.Leafs) / snapshot.Format.LeafSize)
            );
            Assert.That(snapshot.Models.Count, Is.GreaterThan(1));
            Assert.That(snapshot.FacesHdr is not null, Is.EqualTo(snapshot.Format.Has(BspLumpType.FacesHdr)));
            Assert.That(snapshot.FaceIds is not null, Is.EqualTo(snapshot.Format.FaceIdSize > 0));
            Assert.That(snapshot.OriginalFaces, Is.Not.Null);
            Assert.That(snapshot.VertNormalIndices, Is.Not.Null);
        }
    }

    [Test]
    public void AppendingDoesNotChangeTheBsp()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        Lump<BspLumpType> planesLump = bsp.GetLump(BspLumpType.Planes);
        long planesLength = LumpLength(bsp, BspLumpType.Planes);

        var snapshot = GeometrySnapshot.Load(bsp);
        _ = snapshot.Planes.Add(new DPlane());
        _ = snapshot.Planes.Add(new DPlane());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bsp.GetLump(BspLumpType.Planes), Is.SameAs(planesLump));
            Assert.That(LumpLength(bsp, BspLumpType.Planes), Is.EqualTo(planesLength));
        }
    }

    [Test]
    public void ReadsMaterializedLumps()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        RawLump<BspLumpType> planes = bsp.MaterializeLump(BspLumpType.Planes);

        var snapshot = GeometrySnapshot.Load(bsp);
        _ = snapshot.Planes.Add(new DPlane());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(snapshot.Planes.Count, Is.EqualTo((planes.Length / BspFormat.PlaneSize) + 1));
            Assert.That(snapshot.Planes.Bytes[..planes.Length].ToArray(), Is.EqualTo(planes.Data));
        }
    }

    [Test]
    public void RejectsPartialRecords()
    {
        AssertRejected(
            0,
            bsp => Resize(bsp, BspLumpType.Nodes, 1),
            "LUMP_NODES is 3105 bytes, which isn't a multiple of its 32-byte records"
        );
    }

    [Test]
    public void RejectsOddPlaneCount()
    {
        AssertRejected(
            0,
            bsp => Resize(bsp, BspLumpType.Planes, -BspFormat.PlaneSize),
            "LUMP_PLANES has an odd number of planes (169), they must come in pairs"
        );
    }

    [Test]
    public void RejectsNonSolidLeafZero()
    {
        AssertRejected(
            0,
            bsp => bsp.MaterializeLump(BspLumpType.Leafs).Data[0] = 0,
            "LUMP_LEAFS: leaf 0 must be the solid leaf"
        );
    }

    [Test]
    public void RejectsHdrFaceCountMismatch()
    {
        AssertRejected(
            2,
            bsp => Resize(bsp, BspLumpType.FacesHdr, -72),
            "LUMP_FACES_HDR has 53 entries but LUMP_FACES has 54, they must match"
        );
    }

    [Test]
    public void RejectsPerFaceLumpMismatch()
    {
        AssertRejected(
            0,
            bsp => Resize(bsp, BspLumpType.FaceMacroTextureInfo, -2),
            "LUMP_FACE_MACRO_TEXTURE_INFO has 311 entries but LUMP_FACES has 312, they must match"
        );
    }

    [Test]
    public void RejectsPerLeafLumpMismatch()
    {
        AssertRejected(
            1,
            bsp => Resize(bsp, BspLumpType.Leafmindisttowater, 2),
            "LUMP_LEAFMINDISTTOWATER has 102 entries but LUMP_LEAFS has 101, they must match"
        );
    }

    [Test]
    public void RejectsVertNormalIndexMismatch()
    {
        AssertRejected(
            2,
            bsp => Resize(bsp, BspLumpType.Vertnormalindices, -4),
            "LUMP_VERTNORMALINDICES has 219 entries, but the faces have 220 vertices"
        );
    }

    [Test]
    public void RejectsAmbientLightingWithoutIndex()
    {
        AssertRejected(
            0,
            bsp => bsp.MaterializeLump(BspLumpType.LeafAmbientIndex).Data = [],
            "LUMP_LEAFAMBIENTLIGHTING has data but no leaf ambient index, which isn't supported"
        );
    }

    [Test]
    public void ReportsEveryFailedCheck()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        Resize(bsp, BspLumpType.Planes, -BspFormat.PlaneSize);
        Resize(bsp, BspLumpType.FaceMacroTextureInfo, -2);

        BspPreconditionException ex = Assert.Throws<BspPreconditionException>(() => GeometrySnapshot.Load(bsp));
        Assert.That(ex.Errors, Has.Count.EqualTo(2));
    }

    private static void AssertRejected(int mapIndex, Action<BspFile> doctor, string expectedError)
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[mapIndex].Without);
        doctor(bsp);

        BspPreconditionException ex = Assert.Throws<BspPreconditionException>(() => GeometrySnapshot.Load(bsp));
        Assert.That(ex.Errors, Has.Member(expectedError));
    }

    // Grow (zero-filled) or shrink a lump by some bytes
    private static void Resize(BspFile bsp, BspLumpType type, int bytes)
    {
        RawLump<BspLumpType> lump = bsp.MaterializeLump(type);
        byte[] data = lump.Data;
        Array.Resize(ref data, data.Length + bytes);
        lump.Data = data;
    }

    private static long LumpLength(BspFile bsp, BspLumpType type)
    {
        return BspFormat.LumpLength(bsp.GetLump(type));
    }
}
