namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;

[TestFixture]
public class BspFormatTests
{
    // Expected layouts, read off the lump headers of each map
    private static readonly TestCaseData[] ExpectedLayouts =
    [
        Layout("maps/csgo/lumpertest_csgo.bsp", 21, BrushSideLayout.Version0, hdr: true, faceBrushList: true),
        Layout("maps/css/lumpertest_css_compressed.bsp", 20, BrushSideLayout.Version0ShortBevel, hdr: true),
        Layout("maps/css/lumpertest_css_nocompress.bsp", 20, BrushSideLayout.Version0ShortBevel, hdr: true),
        Layout("maps/mom/lumpertest_mom.bsp", 21, BrushSideLayout.Version0, hdr: true, faceBrushList: true),
        Layout("maps/tf2/lumpertest_tf2_compressed.bsp", 20, BrushSideLayout.Version0ShortBevel, hdr: true),
        Layout("maps/tf2/lumpertest_tf2_nocompress.bsp", 20, BrushSideLayout.Version0ShortBevel, hdr: true),
        Layout("maps/trigger_maker/csgo/tm_test_csgo.bsp", 21, BrushSideLayout.Version0, faceBrushList: true),
        Layout("maps/trigger_maker/csgo/tm_test_csgo_triggers.bsp", 21, BrushSideLayout.Version0, faceBrushList: true),
        Layout("maps/trigger_maker/tf2/tm_test_tf2.bsp", 20, BrushSideLayout.Version0ShortBevel),
        Layout("maps/trigger_maker/tf2/tm_test_tf2_triggers.bsp", 20, BrushSideLayout.Version0ShortBevel),
        Layout("maps/trigger_maker/mom/tm_test_mmod.bsp", 25, BrushSideLayout.Version1, hdr: true, faceBrushList: true),
        Layout(
            "maps/trigger_maker/mom/tm_test_mmod_triggers.bsp",
            25,
            BrushSideLayout.Version1,
            hdr: true,
            faceBrushList: true
        ),
    ];

    private static TestCaseData Layout(
        string path,
        int bspVersion,
        BrushSideLayout brushSides,
        bool hdr = false,
        bool faceBrushList = false
    )
    {
        return new TestCaseData(path, bspVersion, brushSides, hdr, faceBrushList).SetArgDisplayNames(path);
    }

    [Test]
    public void EveryDevassetsMapHasAnExpectedLayout()
    {
        Assert.That(
            ExpectedLayouts.Select(t => (string)t.Arguments[0]!),
            Is.EquivalentTo(TestAssets.AllMaps()),
            "add new devassets maps to ExpectedLayouts"
        );
    }

    [TestCaseSource(nameof(ExpectedLayouts))]
    public void ReadsLayout(string path, int bspVersion, BrushSideLayout brushSides, bool hdr, bool faceBrushList)
    {
        using BspFile bsp = TestAssets.LoadMap(path);
        var format = BspFormat.From(bsp);

        // All v25 maps use the Strata lump versions, all older ones the Valve ones
        bool strata = bspVersion == 25;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(format.BspVersion, Is.EqualTo(bspVersion));
            Assert.That(format.BrushSideLayout, Is.EqualTo(brushSides));
            Assert.That(format.Has(BspLumpType.FacesHdr), Is.EqualTo(hdr), "FACES_HDR present");
            Assert.That(format.Has(BrushEntityLumps.FaceBrushList), Is.EqualTo(faceBrushList), "FACEBRUSHLIST present");

            Assert.That(format.EdgeSize, Is.EqualTo(strata ? 8 : 4), "edge");
            Assert.That(format.FaceSize, Is.EqualTo(strata ? 72 : 56), "face");
            Assert.That(format.NodeSize, Is.EqualTo(strata ? 48 : 32), "node");
            Assert.That(format.LeafSize, Is.EqualTo(strata ? 56 : 32), "leaf");
            Assert.That(format.LeafBrushSize, Is.EqualTo(strata ? 4 : 2), "leafbrush");
            Assert.That(format.BrushSideSize, Is.EqualTo(strata ? 16 : 8), "brushside");
            Assert.That(format.VertNormalIndexSize, Is.EqualTo(strata ? 4 : 2), "vertnormalindex");
            Assert.That(format.FaceBrushListSize, Is.EqualTo(strata ? 8 : 4), "facebrushlist");
            Assert.That(format.LeafAmbientIndexSize, Is.EqualTo(strata ? 8 : 4), "leaf ambient index");
            Assert.That(format.FaceIdSize, Is.EqualTo(strata ? 0 : 2), "face id");
            Assert.That(format.Has(BspLumpType.FaceMacroTextureInfo), Is.EqualTo(!strata), "macro texinfo present");
            Assert.That(format.MaxCoord, Is.EqualTo(strata ? 65536 : 16384));
        }
    }

    [Test]
    public void ValveLimits()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        BspLimits limits = BspFormat.From(bsp).Limits;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limits.Planes, Is.EqualTo(65536));
            Assert.That(limits.Vertexes, Is.EqualTo(65536));
            Assert.That(limits.Faces, Is.EqualTo(65535));
            Assert.That(limits.LeafBrushes, Is.EqualTo(65535));
            Assert.That(limits.Brushes, Is.EqualTo(65536));
            Assert.That(limits.Texinfo, Is.EqualTo(32768));
            Assert.That(limits.VertNormals, Is.EqualTo(65536));
            Assert.That(limits.Models, Is.EqualTo(4096));
        }
    }

    [Test]
    public void StrataLimits()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        BspLimits limits = BspFormat.From(bsp).Limits;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limits.Planes, Is.EqualTo(1048576));
            Assert.That(limits.Vertexes, Is.EqualTo(1048576));
            Assert.That(limits.Faces, Is.EqualTo(1048576));
            Assert.That(limits.LeafBrushes, Is.EqualTo(1048576));
            Assert.That(limits.Brushes, Is.EqualTo(131072));
            Assert.That(limits.Texinfo, Is.EqualTo(int.MaxValue));
            Assert.That(limits.VertNormals, Is.EqualTo(1048576));
            Assert.That(limits.Models, Is.EqualTo(4096));
        }
    }

    [Test]
    public void NarrowFieldsCapLimits()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        bsp.GetLump(BspLumpType.Leafbrushes).Version = 0;
        bsp.GetLump(BspLumpType.Edges).Version = 0;

        BspLimits limits = BspFormat.From(bsp).Limits;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(limits.Brushes, Is.EqualTo(65536));
            Assert.That(limits.Vertexes, Is.EqualTo(65536));
            Assert.That(limits.Planes, Is.EqualTo(1048576));
        }
    }

    [Test]
    public void RejectsUnsupportedBspVersion()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        bsp.Version = 23;

        UnsupportedBspFormatException ex = Assert.Throws<UnsupportedBspFormatException>(() => BspFormat.From(bsp));
        Assert.That(ex.Errors.Single(), Is.EqualTo("BSP version 23 is not supported"));
    }

    private static readonly string[] NodesAndFacesErrors =
    [
        "LUMP_NODES version 2 is not supported",
        "LUMP_FACES version 0 is not supported",
    ];

    [Test]
    public void RejectsUnsupportedLumpVersions()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        bsp.GetLump(BspLumpType.Nodes).Version = 2;
        bsp.GetLump(BspLumpType.Faces).Version = 0;

        UnsupportedBspFormatException ex = Assert.Throws<UnsupportedBspFormatException>(() => BspFormat.From(bsp));
        Assert.That(ex.Errors, Is.EquivalentTo(NodesAndFacesErrors));
    }

    [Test]
    public void IgnoresVersionOfEmptyOptionalLump()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        bsp.GetLump(BspLumpType.FacesHdr).Version = 7;

        Assert.That(BspFormat.From(bsp).Has(BspLumpType.FacesHdr), Is.False);
    }

    [Test]
    public void RejectsEmptyRequiredLump()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        bsp.MaterializeLump(BspLumpType.Brushes).Data = [];

        UnsupportedBspFormatException ex = Assert.Throws<UnsupportedBspFormatException>(() => BspFormat.From(bsp));
        Assert.That(ex.Errors.Single(), Is.EqualTo("LUMP_BRUSHES is empty"));
    }

    [Test]
    public void RejectsHdrFacesVersionMismatch()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        bsp.GetLump(BspLumpType.FacesHdr).Version = 1;

        UnsupportedBspFormatException ex = Assert.Throws<UnsupportedBspFormatException>(() => BspFormat.From(bsp));
        Assert.That(ex.Errors.Single(), Is.EqualTo("LUMP_FACES_HDR version 1 doesn't match LUMP_FACES version 2"));
    }

    [Test]
    public void RejectsFaceIdsOfOddSize()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        bsp.MaterializeLump(BspLumpType.Faceids).Data = new byte[5];

        UnsupportedBspFormatException ex = Assert.Throws<UnsupportedBspFormatException>(() => BspFormat.From(bsp));
        Assert.That(ex.Errors.Single(), Does.StartWith("LUMP_FACEIDS is 5 bytes for 312 faces"));
    }

    [Test]
    public void LumpLengthReadsUnmanagedAndRawLumps()
    {
        using BspFile bsp = TestAssets.LoadMap("maps/tf2/lumpertest_tf2_compressed.bsp");

        long compressed = BspFormat.LumpLength(bsp.GetLump(BspLumpType.Planes));
        long raw = BspFormat.LumpLength(bsp.MaterializeLump(BspLumpType.Planes));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(compressed, Is.EqualTo(3520));
            Assert.That(raw, Is.EqualTo(3520));
            _ = Assert.Throws<InvalidOperationException>(() => BspFormat.LumpLength(bsp.GetLump(BspLumpType.Entities)));
        }
    }
}
