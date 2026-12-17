namespace Lumper.Test;

using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;

[TestFixture]
public class RawLumpTests
{
    private string _tempDir = null!;

    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"lumper-test-{Guid.NewGuid():N}");
        _ = Directory.CreateDirectory(_tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_tempDir, recursive: true);
    }

    private static IEnumerable<TestCaseData> MapsAndCompressions()
    {
        foreach (string map in TestAssets.AllMaps())
        {
            foreach (
                DesiredCompression compression in new[]
                {
                    DesiredCompression.Unchanged,
                    DesiredCompression.Compressed,
                    DesiredCompression.Uncompressed,
                }
            )
            {
                yield return new TestCaseData(map, compression);
            }
        }
    }

    private static IEnumerable<string> AllMaps()
    {
        return TestAssets.AllMaps();
    }

    [TestCaseSource(nameof(MapsAndCompressions))]
    public void MaterializedLumpsSurviveSave(string path, DesiredCompression compression)
    {
        string outPath = Path.Combine(_tempDir, "out.bsp");

        Dictionary<BspLumpType, byte[]> originalData;
        Dictionary<BspLumpType, bool> originalCompression;
        Dictionary<BspLumpType, int> originalVersions;

        using (BspFile bsp = TestAssets.LoadMap(path))
        {
            List<BspLumpType> order = [.. bsp.Lumps.Keys];
            List<UnmanagedLump<BspLumpType>> unmanaged = [.. bsp.Lumps.Values.OfType<UnmanagedLump<BspLumpType>>()];

            originalData = unmanaged.ToDictionary(l => l.Type, l => l.ReadDecompressed());
            originalCompression = unmanaged.ToDictionary(l => l.Type, l => l.IsCompressed);
            originalVersions = unmanaged.ToDictionary(l => l.Type, l => l.Version);

            foreach (BspLumpType type in originalData.Keys)
                _ = bsp.MaterializeLump(type);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bsp.Lumps.Keys, Is.EqualTo(order), "lump order");
                foreach (BspLumpType type in originalData.Keys)
                {
                    var raw = (RawLump<BspLumpType>)bsp.GetLump(type);
                    Assert.That(raw.Data, Is.EqualTo(originalData[type]), $"{type} data");
                    Assert.That(raw.IsCompressed, Is.EqualTo(originalCompression[type]), $"{type} compression");
                    Assert.That(raw.Version, Is.EqualTo(originalVersions[type]), $"{type} version");
                }
            }

            bsp.SaveToFile(
                outPath,
                new BspFile.SaveToFileOptions
                {
                    Compression = compression,
                    MakeBackup = false,
                    RenameMapFiles = false,
                }
            );

            // Saving updates the compression state of the lumps in memory to what was written
            using (Assert.EnterMultipleScope())
            {
                foreach (BspLumpType type in originalData.Keys)
                {
                    Assert.That(
                        bsp.GetLump(type).IsCompressed,
                        Is.EqualTo(ExpectedCompression(compression, originalCompression[type], originalData[type])),
                        $"{type} in-memory compression after save"
                    );
                }
            }
        }

        using BspFile reloaded = TestAssets.LoadMap(outPath);
        using (Assert.EnterMultipleScope())
        {
            foreach (BspLumpType type in originalData.Keys)
            {
                var lump = (UnmanagedLump<BspLumpType>)reloaded.GetLump(type);
                Assert.That(lump.ReadDecompressed(), Is.EqualTo(originalData[type]), $"{type} data");
                Assert.That(lump.Version, Is.EqualTo(originalVersions[type]), $"{type} version");
                Assert.That(
                    lump.IsCompressed,
                    Is.EqualTo(ExpectedCompression(compression, originalCompression[type], originalData[type])),
                    $"{type} compression"
                );
            }
        }
    }

    // A map with no compressed lumps saved unchanged must come out byte-identical whether or not its lumps
    // were materialized.
    [TestCaseSource(nameof(AllMaps))]
    public void MaterializingDoesNotChangeUncompressedSave(string path)
    {
        using BspFile baseline = TestAssets.LoadMap(path);
        if (baseline.Lumps.Values.Any(l => l is not PakfileLump and not GameLump && l.IsCompressed))
            Assert.Ignore("Map has compressed lumps, recompressing them changes the bytes");

        using BspFile materialized = TestAssets.LoadMap(path);
        foreach (
            BspLumpType type in materialized
                .Lumps.Values.OfType<UnmanagedLump<BspLumpType>>()
                .Select(l => l.Type)
                .ToList()
        )
            _ = materialized.MaterializeLump(type);

        Assert.That(SaveToBytes(materialized), Is.EqualTo(SaveToBytes(baseline)));
    }

    [Test]
    public void MaterializeReturnsExistingRawLump()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);

        RawLump<BspLumpType> first = bsp.MaterializeLump(BspLumpType.Planes);
        RawLump<BspLumpType> second = bsp.MaterializeLump(BspLumpType.Planes);

        Assert.That(second, Is.SameAs(first));
    }

    [Test]
    public void MaterializeEmptyLump()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        BspLumpType emptyType = bsp.Lumps.Values.OfType<UnmanagedLump<BspLumpType>>().First(l => l.Empty).Type;

        RawLump<BspLumpType> raw = bsp.MaterializeLump(emptyType);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(raw.Data, Is.Empty);
            Assert.That(raw.Empty, Is.True);
        }
    }

    [Test]
    public void MaterializeManagedLumpThrows()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);

        _ = Assert.Throws<InvalidOperationException>(() => bsp.MaterializeLump(BspLumpType.Entities));
    }

    // Empty lumps are always written uncompressed
    private static bool ExpectedCompression(DesiredCompression compression, bool wasCompressed, byte[] data)
    {
        return data.Length > 0
            && compression switch
            {
                DesiredCompression.Compressed => true,
                DesiredCompression.Uncompressed => false,
                _ => wasCompressed,
            };
    }

    private static byte[] SaveToBytes(BspFile bsp)
    {
        using var stream = new MemoryStream();
        Assert.That(bsp.SaveToStream(null!, stream, DesiredCompression.Unchanged), Is.True);
        return stream.ToArray();
    }
}
