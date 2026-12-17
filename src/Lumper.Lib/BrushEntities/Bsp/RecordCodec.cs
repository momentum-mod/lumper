namespace Lumper.Lib.BrushEntities.Bsp;

using System;

public delegate T ReadRecord<T>(ReadOnlySpan<byte> source);

public delegate void WriteRecord<T>(Span<byte> destination, in T value);

/// <summary>
/// Reads and writes one record type in one lump layout.
/// </summary>
public sealed class RecordCodec<T>(int size, ReadRecord<T> read, WriteRecord<T> write)
{
    /// <summary>Bytes per record.</summary>
    public int Size { get; } = size;

    public T Read(ReadOnlySpan<byte> source)
    {
        return read(source[..Size]);
    }

    /// <exception cref="RecordOverflowException">A field doesn't fit in this layout</exception>
    public void Write(Span<byte> destination, in T value)
    {
        Span<byte> record = destination[..Size];

        // Padding stays zero
        record.Clear();
        write(record, value);
    }
}

/// <summary>
/// A value doesn't fit in the field it's written to, e.g. a plane index over 65535 in a v0 brushside.
/// </summary>
public sealed class RecordOverflowException(string field, object value, string fieldType)
    : Exception($"{field} = {value} doesn't fit in {fieldType}")
{
    public string Field { get; } = field;
}
