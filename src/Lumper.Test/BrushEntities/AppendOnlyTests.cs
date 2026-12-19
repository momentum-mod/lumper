namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// The test triggers added to every map that doesn't already have them, then saved and loaded again (T7), and the
/// saved file compared lump by lump with the same map saved untouched (T8): adding brush entities only appends.
/// </summary>
[TestFixture]
public class AppendOnlyTests
{
    /// <summary>Environment variable with the path of a real, fully compressed map to test as well.</summary>
    public const string ExternalMapVariable = "LUMPER_TEST_EXTERNAL_MAP";

    private const int HeaderLumps = 64;

    // Lumps rewritten by every save, so compared through Lumper's model instead of as bytes
    private static readonly BspLumpType[] RewrittenLumps = [BspLumpType.GameLump, BspLumpType.Pakfile];

    // Lumps that may grow: the geometry the writer appends to, plus the entities, textures and their names
    private static readonly HashSet<BspLumpType> AppendedLumps =
    [
        BspLumpType.Entities,
        BspLumpType.Planes,
        BspLumpType.Texdata,
        BspLumpType.Vertexes,
        BspLumpType.Nodes,
        BspLumpType.Texinfo,
        BspLumpType.Faces,
        BspLumpType.Leafs,
        BspLumpType.Edges,
        BspLumpType.Surfedges,
        BspLumpType.Models,
        BspLumpType.Leafbrushes,
        BspLumpType.Brushes,
        BspLumpType.Brushsides,
        BspLumpType.Faceids,
        BspLumpType.Originalfaces,
        BrushEntityLumps.FaceBrushes,
        BrushEntityLumps.FaceBrushList,
        BspLumpType.Vertnormals,
        BspLumpType.Vertnormalindices,
        BspLumpType.Leafmindisttowater,
        BspLumpType.TexdataStringData,
        BspLumpType.TexdataStringTable,
        BspLumpType.FaceMacroTextureInfo,
        BspLumpType.LeafAmbientIndexHdr,
        BspLumpType.LeafAmbientIndex,
        BspLumpType.FacesHdr,
    ];

    private static IEnumerable<TestCaseData> Maps()
    {
        foreach (string path in TestAssets.AllMaps().Where(p => !p.Contains("_triggers", StringComparison.Ordinal)))
            yield return new TestCaseData(path).SetArgDisplayNames(path);

        yield return new TestCaseData("external")
            .SetArgDisplayNames($"${ExternalMapVariable}")
            .SetCategory("ExternalMap");
    }

    [TestCaseSource(nameof(Maps))]
    public void AddingOnlyAppends(string map)
    {
        string path = map == "external" ? External() : TestAssets.Path(map);
        byte[] original = File.ReadAllBytes(path);

        byte[] baseline = Save(Load(original), out _);
        byte[] result = Save(
            Load(original),
            out BrushEntityWriteResult? written,
            bsp => BrushEntityWriter.Write(bsp, TriggerConfigs.For(bsp.Version).Entities)
        );

        using BspFile baselineBsp = Load(baseline);
        using BspFile resultBsp = Load(result);
        List<string> problems = [];
        CompareLumps(baseline, result, problems);
        CompareEntities(baselineBsp, resultBsp, problems);
        ComparePakfile(baselineBsp, resultBsp, problems);
        CompareGameLump(baseline, result, problems);

        TestContext.Out.WriteLine(
            $"{map}: v{resultBsp.Version}, {written!.Entities.Count} entities added, "
                + $"{written.Entities.Sum(e => e.Faces)} faces, {written.NewPlanes} new planes"
        );
        using (Assert.EnterMultipleScope())
        {
            // T7: the saved result loads and passes the checker
            Assert.That(BspIntegrityChecker.Check(resultBsp), Is.Empty);
            Assert.That(
                GeometrySnapshot.Load(resultBsp).Models.Count,
                Is.EqualTo(GeometrySnapshot.Load(baselineBsp).Models.Count + written.Entities.Count)
            );

            // T8
            Assert.That(problems, Is.Empty);
        }
    }

    private static string External()
    {
        string? path = Environment.GetEnvironmentVariable(ExternalMapVariable);
        if (string.IsNullOrEmpty(path))
            Assert.Ignore($"Set {ExternalMapVariable} to a map's path to test it");

        return TestAssets.ExternalMap(path);
    }

    private static BspFile Load(byte[] bytes)
    {
        return BspFile.FromStream(new MemoryStream(bytes), null) ?? throw new AssertionException("Map didn't load");
    }

    private static byte[] Save(
        BspFile bsp,
        out BrushEntityWriteResult? written,
        Func<BspFile, BrushEntityWriteResult>? edit = null
    )
    {
        using (bsp)
        {
            written = edit?.Invoke(bsp);
            using var stream = new MemoryStream();
            Assert.That(
                bsp.SaveToStream(new IoHandler(new CancellationTokenSource()), stream, DesiredCompression.Unchanged),
                Is.True
            );
            return stream.ToArray();
        }
    }

    // Every lump, decompressed, from the saved files' headers
    private static void CompareLumps(byte[] baseline, byte[] result, List<string> problems)
    {
        for (int i = 0; i < HeaderLumps; i++)
        {
            var type = (BspLumpType)i;
            if (RewrittenLumps.Contains(type))
                continue;

            (byte[] before, int beforeVersion) = Lump(baseline, i);
            (byte[] after, int afterVersion) = Lump(result, i);
            string name = BrushEntityLumps.Name(type);

            if (afterVersion != beforeVersion)
                problems.Add($"{name}: version {afterVersion}, was {beforeVersion}");

            if (AppendedLumps.Contains(type))
            {
                // The entity lump ends in a null, after the entities
                ReadOnlySpan<byte> kept =
                    type == BspLumpType.Entities ? before.AsSpan(0, Math.Max(0, before.Length - 1)) : before;
                if (after.Length < kept.Length || !after.AsSpan(0, kept.Length).SequenceEqual(kept))
                    problems.Add(
                        $"{name}: the untouched map's {kept.Length} bytes aren't the start of the new {after.Length}"
                    );
            }
            else if (!after.AsSpan().SequenceEqual(before))
            {
                problems.Add($"{name} changed ({before.Length} bytes, now {after.Length}), but nothing is added to it");
            }
        }
    }

    private static (byte[] Data, int Version) Lump(byte[] file, int index)
    {
        int entry = 8 + (16 * index);
        int offset = BitConverter.ToInt32(file, entry);
        int length = BitConverter.ToInt32(file, entry + 4);
        int version = BitConverter.ToInt32(file, entry + 8);
        if (length == 0)
            return ([], version);

        byte[] data = file[offset..(offset + length)];
        if (length >= 4 && data.AsSpan(0, 4).SequenceEqual("LZMA"u8))
            return (Lzma.Decompress(new MemoryStream(data)).ToArray(), version);

        return (data, version);
    }

    private static void CompareEntities(BspFile baseline, BspFile result, List<string> problems)
    {
        List<string> before = [.. baseline.GetLump<EntityLump>()!.Data.Select(Describe)];
        List<string> after = [.. result.GetLump<EntityLump>()!.Data.Select(Describe)];
        if (after.Count < before.Count || !after.Take(before.Count).SequenceEqual(before))
            problems.Add("The map's entities aren't the first entities of the result, unchanged");

        if (after.Skip(before.Count).Any(e => !e.Contains(ExportEntity.TriggerMakerIdKey, StringComparison.Ordinal)))
            problems.Add("An added entity has no Trigger Maker id");
    }

    private static string Describe(Entity entity)
    {
        return string.Join("\n", entity.Properties.Select(p => $"{p.Key}={p.ValueString}"));
    }

    private static void ComparePakfile(BspFile baseline, BspFile result, List<string> problems)
    {
        static List<(string, string)> Entries(BspFile bsp) =>
            [
                .. bsp.GetLump<PakfileLump>()!
                    .Entries.Select(e =>
                        (e.Key, Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(e.GetData())))
                    ),
            ];

        if (!Entries(result).SequenceEqual(Entries(baseline)))
            problems.Add("The pakfile's entries changed");
    }

    // The game lump's directory holds file offsets, which move as lumps before it grow; everything else must match
    private static void CompareGameLump(byte[] baseline, byte[] result, List<string> problems)
    {
        static List<(int Id, ushort Flags, ushort Version, string Data)> Entries(byte[] file)
        {
            (byte[] lump, _) = Lump(file, (int)BspLumpType.GameLump);
            if (lump.Length == 0)
                return [];

            int count = BitConverter.ToInt32(lump, 0);
            List<(int, ushort, ushort, string)> entries = [];
            for (int i = 0; i < count; i++)
            {
                int entry = 4 + (16 * i);
                int offset = BitConverter.ToInt32(lump, entry + 8);
                int length = BitConverter.ToInt32(lump, entry + 12);
                string data = length > 0 ? Convert.ToHexString(file.AsSpan(offset, length)) : "";
                entries.Add(
                    (
                        BitConverter.ToInt32(lump, entry),
                        BitConverter.ToUInt16(lump, entry + 4),
                        BitConverter.ToUInt16(lump, entry + 6),
                        data
                    )
                );
            }

            return entries;
        }

        if (!Entries(result).SequenceEqual(Entries(baseline)))
            problems.Add("The game lump changed");
    }
}
