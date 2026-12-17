namespace Lumper.Lib.Bsp.Lumps;

using System;
using System.Buffers;
using System.IO;
using System.Security.Cryptography;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Newtonsoft.Json;

// Needed in the LumpReader/LumpWriter where we don't have the lump type
public interface IUnmanagedLump : IFileBackedLump
{
    public long UncompressedLength { get; set; }
}

/// <summary>
/// Stores a buffer of some lump data we're not parsing for writing out on save
/// </summary>
public class UnmanagedLump<T>(BspFile parent) : Lump<T>(parent), IUnmanagedLump
    where T : Enum
{
    [JsonIgnore]
    public Stream DataStream { get; set; } = null!;

    public long UncompressedLength { get; set; }

    public long DataStreamOffset { get; set; }

    public long DataStreamLength { get; set; }

    public byte[] HashSha1 { get; private set; } = null!;

    public override void Read(BinaryReader reader, long length, IoHandler? handler = null)
    {
        long originalOffset = reader.BaseStream.Position;
        DataStreamLength = length;

        byte[] buffer = new byte[length];
        reader.BaseStream.ReadExactly(buffer, 0, (int)length);
        HashSha1 = SHA1.HashData(buffer);

        if (Parent.FileStream is not null)
        {
            DataStream = Parent.FileStream;
            DataStreamOffset = originalOffset;
            return;
        }

        DataStream = new MemoryStream(buffer);
        DataStreamOffset = 0;
    }

    public override void Write(Stream stream, IoHandler? handler = null, DesiredCompression? compression = null)
    {
        DataStream.Seek(DataStreamOffset, SeekOrigin.Begin);

        byte[] buffer = ArrayPool<byte>.Shared.Rent(80 * 1024);
        try
        {
            int read;
            int remaining = (int)DataStreamLength;
            while ((read = DataStream.Read(buffer, 0, int.Min(buffer.Length, remaining))) > 0)
            {
                stream.Write(buffer, 0, read);
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Read the lump's bytes from its data stream, decompressing them if the lump is compressed.
    /// </summary>
    public byte[] ReadDecompressed()
    {
        if (Empty)
            return [];

        _ = DataStream.Seek(DataStreamOffset, SeekOrigin.Begin);

        if (!IsCompressed)
        {
            byte[] data = new byte[DataStreamLength];
            DataStream.ReadExactly(data);
            return data;
        }

        using MemoryStream decompressed = Lzma.Decompress(DataStream);
        if (decompressed.Length != UncompressedLength)
        {
            throw new InvalidDataException(
                $"Lump {Type} decompressed to {decompressed.Length} bytes, header says {UncompressedLength}"
            );
        }

        return decompressed.ToArray();
    }

    public override bool Empty => DataStreamLength == 0;
}
