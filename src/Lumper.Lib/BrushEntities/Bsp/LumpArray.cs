namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.IO;

/// <summary>
/// A lump's records as a growable byte buffer, read and appended through a <see cref="RecordCodec{T}"/>.
/// </summary>
public sealed class LumpArray<T>
{
    private byte[] _data;

    /// <param name="name">Lump name, for messages</param>
    /// <param name="codec">Layout of the records</param>
    /// <param name="data">Decompressed lump bytes. Taken over by the array, not copied.</param>
    /// <exception cref="InvalidDataException">The data isn't a whole number of records</exception>
    public LumpArray(string name, RecordCodec<T> codec, byte[] data)
    {
        if (data.Length % codec.Size != 0)
        {
            throw new InvalidDataException(
                $"{name} is {data.Length} bytes, which isn't a multiple of its {codec.Size}-byte records"
            );
        }

        Name = name;
        Codec = codec;
        _data = data;
        ByteLength = data.Length;
    }

    public string Name { get; }

    public RecordCodec<T> Codec { get; }

    public int Count => ByteLength / Codec.Size;

    public int ByteLength { get; private set; }

    public ReadOnlySpan<byte> Bytes => _data.AsSpan(0, ByteLength);

    public T this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return Codec.Read(_data.AsSpan(index * Codec.Size));
        }
    }

    /// <summary>Append a record.</summary>
    /// <returns>Its index</returns>
    /// <exception cref="RecordOverflowException">A field doesn't fit in this layout. Nothing is appended.</exception>
    public int Add(in T record)
    {
        EnsureCapacity(ByteLength + Codec.Size);
        Codec.Write(_data.AsSpan(ByteLength), record);
        ByteLength += Codec.Size;
        return Count - 1;
    }

    public byte[] ToArray()
    {
        return Bytes.ToArray();
    }

    private void EnsureCapacity(int capacity)
    {
        if (capacity <= _data.Length)
            return;

        Array.Resize(ref _data, Math.Max(capacity, _data.Length * 2));
    }
}
