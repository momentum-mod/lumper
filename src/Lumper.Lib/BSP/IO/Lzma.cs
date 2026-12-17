namespace Lumper.Lib.Bsp.IO;

using System.IO;
using SharpCompress.Compressors.LZMA;

/// <summary>
/// Source engine LZMA lump compression.
///
/// A compressed lump starts with a 17-byte header:
/// 1. "LZMA" string,
/// 2. Uncompressed size (u32),
/// 3. Compressed size (u32),
/// 4. LZMA properties (5 bytes)
/// </summary>
public static class Lzma
{
    public const string Magic = "LZMA";

    /// <summary>
    /// Decompress the lump that starts at the stream's current position.
    /// Leaves the input stream positioned somewhere after the lump header.
    /// </summary>
    /// <returns>A new stream holding the decompressed bytes, positioned at the start.</returns>
    public static MemoryStream Decompress(Stream input)
    {
        using var reader = new BinaryReader(input, BspFile.Encoding, leaveOpen: true);

        if (BspFile.Encoding.GetString(reader.ReadBytes(Magic.Length)) != Magic)
            throw new InvalidDataException("Failed to decompress: Lump doesn't look like it was LZMA compressed");

        uint actualSize = reader.ReadUInt32();
        uint lzmaSize = reader.ReadUInt32();
        byte[] properties = reader.ReadBytes(5);

        MemoryStream decompressedStream = new();
        var lzmaStream = LzmaStream.Create(properties, input, lzmaSize, actualSize);
        lzmaStream.CopyTo(decompressedStream);
        decompressedStream.Flush();
        _ = decompressedStream.Seek(0, SeekOrigin.Begin);

        return decompressedStream;
    }
}
