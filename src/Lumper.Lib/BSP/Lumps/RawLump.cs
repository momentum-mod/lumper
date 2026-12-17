namespace Lumper.Lib.Bsp.Lumps;

using System;
using System.IO;
using System.Security.Cryptography;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Newtonsoft.Json;

/// <summary>
/// A lump held in memory as raw, decompressed bytes, for code that edits lump data Lumper doesn't otherwise parse.
/// Created from an <see cref="UnmanagedLump{T}"/> by <see cref="BspFile.MaterializeLump"/>.
/// Unlike an unmanaged lump, this is a managed lump, so the writer compresses it according to the save setting.
/// Compressed and Uncompressed apply as usual, Unchanged keeps the state it was loaded with.
/// </summary>
public sealed class RawLump<T>(BspFile parent) : ManagedLump<T>(parent)
    where T : Enum
{
    /// <summary>The lump's decompressed bytes.</summary>
    [JsonIgnore]
    public byte[] Data { get; set; } = [];

    public int Length => Data.Length;

    public byte[] HashSha1 => SHA1.HashData(Data);

    public override void Read(BinaryReader reader, long length, IoHandler? handler = null)
    {
        Data = reader.ReadBytes((int)length);

        if (Data.Length != length)
            throw new EndOfStreamException($"Expected {length} bytes for lump {Type}, got {Data.Length}");
    }

    public override void Write(Stream stream, IoHandler? handler = null, DesiredCompression? compression = null)
    {
        stream.Write(Data);
    }

    public override bool Empty => Data.Length == 0;
}
