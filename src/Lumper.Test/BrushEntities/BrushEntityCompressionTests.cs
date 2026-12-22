namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;

/// <summary>
/// The test triggers added to compressed and uncompressed maps, saved with every compression setting. The data is
/// always the same, and the lumps written to follow the setting: with Unchanged, they stay as they were.
/// </summary>
[TestFixture]
public class BrushEntityCompressionTests
{
    private static readonly string[] MapPaths =
    [
        TestAssets.TriggerMakerMaps[0].Without,
        TestAssets.TriggerMakerMaps[2].Without,
        TestAssets.Path("maps", "css", "lumpertest_css_compressed.bsp"),
        TestAssets.Path("maps", "tf2", "lumpertest_tf2_compressed.bsp"),
    ];

    private static IEnumerable<TestCaseData> Cases()
    {
        foreach (DesiredCompression compression in Enum.GetValues<DesiredCompression>())
        {
            foreach (string path in MapPaths)
            {
                yield return new TestCaseData(path, compression).SetArgDisplayNames(
                    Path.GetFileNameWithoutExtension(path),
                    compression.ToString()
                );
            }

            yield return new TestCaseData(null, compression)
                .SetArgDisplayNames($"${TestAssets.ExternalMapVariable}", compression.ToString())
                .SetCategory("ExternalMap");
        }
    }

    [TestCaseSource(nameof(Cases))]
    public void SavesWithTheChosenCompression(string? path, DesiredCompression compression)
    {
        using BspFile bsp = TestAssets.LoadMap(path ?? TestAssets.ExternalMap());
        var wasCompressed = bsp.Lumps.ToDictionary(l => l.Key, l => l.Value.IsCompressed);
        int firstNewFace = GeometrySnapshot.Load(bsp).Faces.Count;
        _ = BrushEntityWriter.Write(bsp, TriggerConfigs.For(bsp.Version).Entities);

        var edited = bsp.Lumps.Values.OfType<RawLump<BspLumpType>>().ToDictionary(l => l.Type, l => l.Data);
        int entities = bsp.GetLump<EntityLump>()!.Data.Count;
        int texInfos = bsp.GetLump<TexInfoLump>()!.Data.Count;

        using var stream = new MemoryStream();
        Assert.That(bsp.SaveToStream(new IoHandler(new CancellationTokenSource()), stream, compression), Is.True);
        stream.Position = 0;
        using BspFile reloaded = BspFile.FromStream(stream, null)!;

        TestContext.Out.WriteLine(
            $"{edited.Count} lumps edited, {edited.Keys.Count(t => wasCompressed[t])} of them compressed before and "
                + $"{edited.Keys.Count(t => reloaded.GetLump(t).IsCompressed)} after, {stream.Length} bytes"
        );
        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(reloaded, firstNewFace), Is.Empty);
            Assert.That(reloaded.GetLump<EntityLump>()!.Data, Has.Count.EqualTo(entities));
            Assert.That(reloaded.GetLump<TexInfoLump>()!.Data, Has.Count.EqualTo(texInfos));

            Assert.That(edited, Is.Not.Empty);
            foreach ((BspLumpType type, byte[] data) in edited)
            {
                var lump = (UnmanagedLump<BspLumpType>)reloaded.GetLump(type);
                Assert.That(lump.ReadDecompressed(), Is.EqualTo(data), $"{type} data");
            }

            // The other lumps written to: entities and textures
            foreach (
                BspLumpType type in edited.Keys.Concat([BspLumpType.Entities, BspLumpType.Texinfo, BspLumpType.Texdata])
            )
            {
                bool expected = compression switch
                {
                    DesiredCompression.Compressed => true,
                    DesiredCompression.Uncompressed => false,
                    _ => wasCompressed[type],
                };
                Assert.That(reloaded.GetLump(type).IsCompressed, Is.EqualTo(expected), $"{type} compression");
            }
        }
    }
}
