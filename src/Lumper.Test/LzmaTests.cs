namespace Lumper.Test;

using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps;

[TestFixture]
public class LzmaTests
{
    // Same map compiled twice, with and without lump compression
    private static readonly object[] CompressedPairs =
    [
        new object[] { "maps/tf2/lumpertest_tf2_compressed.bsp", "maps/tf2/lumpertest_tf2_nocompress.bsp" },
        new object[] { "maps/css/lumpertest_css_compressed.bsp", "maps/css/lumpertest_css_nocompress.bsp" },
    ];

    [TestCaseSource(nameof(CompressedPairs))]
    public void DecompressedLumpsMatchUncompressedMap(string compressedPath, string uncompressedPath)
    {
        using BspFile compressed = TestAssets.LoadMap(compressedPath);
        using BspFile uncompressed = TestAssets.LoadMap(uncompressedPath);

        int compared = 0;
        using (Assert.EnterMultipleScope())
        {
            foreach ((BspLumpType type, Lump<BspLumpType> lump) in compressed.Lumps)
            {
                if (
                    lump is not UnmanagedLump<BspLumpType> { IsCompressed: true } compressedLump
                    || uncompressed.Lumps[type] is not UnmanagedLump<BspLumpType> uncompressedLump
                )
                {
                    continue;
                }

                _ = compressedLump.DataStream.Seek(compressedLump.DataStreamOffset, SeekOrigin.Begin);
                using MemoryStream decompressed = Lzma.Decompress(compressedLump.DataStream);

                Assert.That(decompressed.Length, Is.EqualTo(compressedLump.UncompressedLength), $"{type} length");
                Assert.That(decompressed.ToArray(), Is.EqualTo(ReadRaw(uncompressedLump)), $"{type} content");
                compared++;
            }
        }

        Assert.That(compared, Is.GreaterThan(10));
    }

    [Test]
    public void ThrowsOnMissingMagic()
    {
        using var stream = new MemoryStream(new byte[32]);
        _ = Assert.Throws<InvalidDataException>(() => Lzma.Decompress(stream));
    }

    private static byte[] ReadRaw(UnmanagedLump<BspLumpType> lump)
    {
        byte[] data = new byte[lump.DataStreamLength];
        _ = lump.DataStream.Seek(lump.DataStreamOffset, SeekOrigin.Begin);
        lump.DataStream.ReadExactly(data);
        return data;
    }
}
