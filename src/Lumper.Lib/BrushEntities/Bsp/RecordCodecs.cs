namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Buffers.Binary;
using System.Numerics;

/// <summary>
/// Codecs for every record the brush entity code reads or appends, in the layouts of one BSP.
/// </summary>
public sealed class RecordCodecs(BspFormat format)
{
    public BspFormat Format { get; } = format;

    public RecordCodec<DPlane> Planes { get; } = Plane;
    public RecordCodec<Vector3> Vertexes { get; } = Vector;
    public RecordCodec<Vector3> VertNormals { get; } = Vector;
    public RecordCodec<int> Surfedges { get; } = Surfedge;
    public RecordCodec<DBrush> Brushes { get; } = Brush;
    public RecordCodec<DModel> Models { get; } = Model;
    public RecordCodec<ushort> LeafMinDistToWater { get; } = UShort;
    public RecordCodec<short> FaceMacroTextureInfo { get; } = Short;
    public RecordCodec<DEdge> Edges { get; } = format.EdgeVersion == 0 ? EdgeV0 : EdgeV1;
    public RecordCodec<DFace> Faces { get; } = format.FaceVersion == 1 ? FaceV1 : FaceV2;
    public RecordCodec<DNode> Nodes { get; } = format.NodeVersion == 0 ? NodeV0 : NodeV1;
    public RecordCodec<DLeaf> Leafs { get; } =
        format.LeafVersion switch
        {
            0 => LeafV0,
            1 => LeafV1,
            _ => LeafV2,
        };
    public RecordCodec<DBrushSide> BrushSides { get; } =
        format.BrushSideLayout switch
        {
            BrushSideLayout.Version0ShortBevel => BrushSideV0ShortBevel,
            BrushSideLayout.Version0 => BrushSideV0,
            _ => BrushSideV1,
        };
    public RecordCodec<uint> LeafBrushes { get; } = Index(format.LeafBrushSize, "leafbrush");
    public RecordCodec<uint> VertNormalIndices { get; } = Index(format.VertNormalIndexSize, "vertnormalindex");
    public RecordCodec<uint> FaceBrushes { get; } = Index(format.FaceBrushesSize, "facebrush");
    public RecordCodec<uint> FaceIds { get; } = Index(format.FaceIdSize == 0 ? 2 : format.FaceIdSize, "faceid");
    public RecordCodec<DFaceBrushList> FaceBrushList { get; } =
        format.FaceBrushListVersion == 0 ? FaceBrushListV0 : FaceBrushListV1;
    public RecordCodec<DLeafAmbientIndex> LeafAmbientIndex { get; } =
        format.LeafAmbientIndexVersion == 0 ? LeafAmbientIndexV0 : LeafAmbientIndexV1;
    public RecordCodec<DLeafAmbientIndex> LeafAmbientIndexHdr { get; } =
        format.LeafAmbientIndexHdrVersion == 0 ? LeafAmbientIndexV0 : LeafAmbientIndexV1;

    private static readonly RecordCodec<DPlane> Plane = new(
        BspFormat.PlaneSize,
        s => new DPlane(ReadVector(s), ReadF32(s[12..]), ReadI32(s[16..])),
        (Span<byte> d, in DPlane v) =>
        {
            WriteVector(d, v.Normal);
            WriteF32(d[12..], v.Dist);
            WriteI32(d[16..], v.Type);
        }
    );

    private static readonly RecordCodec<Vector3> Vector = new(
        BspFormat.VertexSize,
        ReadVector,
        (Span<byte> d, in Vector3 v) => WriteVector(d, v)
    );

    private static readonly RecordCodec<int> Surfedge = new(
        BspFormat.SurfedgeSize,
        ReadI32,
        (Span<byte> d, in int v) => WriteI32(d, v)
    );

    private static readonly RecordCodec<ushort> UShort = new(
        2,
        BinaryPrimitives.ReadUInt16LittleEndian,
        (Span<byte> d, in ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(d, v)
    );

    private static readonly RecordCodec<short> Short = new(
        2,
        BinaryPrimitives.ReadInt16LittleEndian,
        (Span<byte> d, in short v) => BinaryPrimitives.WriteInt16LittleEndian(d, v)
    );

    private static readonly RecordCodec<DBrush> Brush = new(
        BspFormat.BrushSize,
        s => new DBrush(ReadI32(s), ReadI32(s[4..]), ReadI32(s[8..])),
        (Span<byte> d, in DBrush v) =>
        {
            WriteI32(d, v.FirstSide);
            WriteI32(d[4..], v.NumSides);
            WriteI32(d[8..], v.Contents);
        }
    );

    private static readonly RecordCodec<DModel> Model = new(
        BspFormat.ModelSize,
        s => new DModel(
            ReadVector(s),
            ReadVector(s[12..]),
            ReadVector(s[24..]),
            ReadI32(s[36..]),
            ReadI32(s[40..]),
            ReadI32(s[44..])
        ),
        (Span<byte> d, in DModel v) =>
        {
            WriteVector(d, v.Mins);
            WriteVector(d[12..], v.Maxs);
            WriteVector(d[24..], v.Origin);
            WriteI32(d[36..], v.HeadNode);
            WriteI32(d[40..], v.FirstFace);
            WriteI32(d[44..], v.NumFaces);
        }
    );

    private static readonly RecordCodec<DEdge> EdgeV0 = new(
        4,
        s => new DEdge(ReadU16(s), ReadU16(s[2..])),
        (Span<byte> d, in DEdge v) =>
        {
            WriteU16(d, v.V0, "edge.v[0]");
            WriteU16(d[2..], v.V1, "edge.v[1]");
        }
    );

    private static readonly RecordCodec<DEdge> EdgeV1 = new(
        8,
        s => new DEdge(ReadU32(s), ReadU32(s[4..])),
        (Span<byte> d, in DEdge v) =>
        {
            WriteU32(d, v.V0);
            WriteU32(d[4..], v.V1);
        }
    );

    // planenum u16, side u8, onNode u8, firstedge i32, numedges i16, texinfo i16, dispinfo i16, fog i16,
    // styles u8[4], lightofs i32, area f32, lightmap mins i32[2], lightmap size i32[2], origFace i32,
    // numPrims u16 (top bit set = shadows disabled), firstPrimID u16, smoothingGroups u32
    private static readonly RecordCodec<DFace> FaceV1 = new(
        56,
        s =>
        {
            ushort numPrims = ReadU16(s[48..]);
            return new DFace
            {
                PlaneNum = ReadU16(s),
                Side = s[2],
                OnNode = s[3],
                FirstEdge = ReadI32(s[4..]),
                NumEdges = ReadI16(s[8..]),
                TexInfo = ReadI16(s[10..]),
                DispInfo = ReadI16(s[12..]),
                SurfaceFogVolumeId = ReadI16(s[14..]),
                Styles = ReadU32(s[16..]),
                LightOfs = ReadI32(s[20..]),
                Area = ReadF32(s[24..]),
                LightmapTextureMinsX = ReadI32(s[28..]),
                LightmapTextureMinsY = ReadI32(s[32..]),
                LightmapTextureSizeX = ReadI32(s[36..]),
                LightmapTextureSizeY = ReadI32(s[40..]),
                OrigFace = ReadI32(s[44..]),
                NumPrims = numPrims & 0x7FFFu,
                DynamicShadowsEnabled = (numPrims & 0x8000) == 0,
                FirstPrimId = ReadU16(s[50..]),
                SmoothingGroups = ReadU32(s[52..]),
            };
        },
        (Span<byte> d, in DFace v) =>
        {
            WriteU16(d, v.PlaneNum, "face.planenum");
            d[2] = v.Side;
            d[3] = v.OnNode;
            WriteI32(d[4..], v.FirstEdge);
            WriteI16(d[8..], v.NumEdges, "face.numedges");
            WriteI16(d[10..], v.TexInfo, "face.texinfo");
            WriteI16(d[12..], v.DispInfo, "face.dispinfo");
            WriteI16(d[14..], v.SurfaceFogVolumeId, "face.surfaceFogVolumeID");
            WriteU32(d[16..], v.Styles);
            WriteI32(d[20..], v.LightOfs);
            WriteF32(d[24..], v.Area);
            WriteI32(d[28..], v.LightmapTextureMinsX);
            WriteI32(d[32..], v.LightmapTextureMinsY);
            WriteI32(d[36..], v.LightmapTextureSizeX);
            WriteI32(d[40..], v.LightmapTextureSizeY);
            WriteI32(d[44..], v.OrigFace);
            if (v.NumPrims > 0x7FFF)
                throw new RecordOverflowException("face.numPrims", v.NumPrims, "15 bits");
            WriteU16(d[48..], v.NumPrims | (v.DynamicShadowsEnabled ? 0u : 0x8000u), "face.numPrims");
            WriteU16(d[50..], v.FirstPrimId, "face.firstPrimID");
            WriteU32(d[52..], v.SmoothingGroups);
        }
    );

    // planenum u32, side u8, onNode u8, 2 padding, firstedge i32, numedges i32, texinfo i32, dispinfo i32,
    // fog i32, styles u8[4], lightofs i32, area f32, lightmap mins i32[2], lightmap size i32[2], origFace i32,
    // bitfield u32 (bit 0 = shadows enabled, bits 1-31 = numPrims), firstPrimID u32, smoothingGroups u32
    private static readonly RecordCodec<DFace> FaceV2 = new(
        72,
        s =>
        {
            uint bits = ReadU32(s[60..]);
            return new DFace
            {
                PlaneNum = ReadU32(s),
                Side = s[4],
                OnNode = s[5],
                FirstEdge = ReadI32(s[8..]),
                NumEdges = ReadI32(s[12..]),
                TexInfo = ReadI32(s[16..]),
                DispInfo = ReadI32(s[20..]),
                SurfaceFogVolumeId = ReadI32(s[24..]),
                Styles = ReadU32(s[28..]),
                LightOfs = ReadI32(s[32..]),
                Area = ReadF32(s[36..]),
                LightmapTextureMinsX = ReadI32(s[40..]),
                LightmapTextureMinsY = ReadI32(s[44..]),
                LightmapTextureSizeX = ReadI32(s[48..]),
                LightmapTextureSizeY = ReadI32(s[52..]),
                OrigFace = ReadI32(s[56..]),
                NumPrims = bits >> 1,
                DynamicShadowsEnabled = (bits & 1) != 0,
                FirstPrimId = ReadU32(s[64..]),
                SmoothingGroups = ReadU32(s[68..]),
            };
        },
        (Span<byte> d, in DFace v) =>
        {
            WriteU32(d, v.PlaneNum);
            d[4] = v.Side;
            d[5] = v.OnNode;
            WriteI32(d[8..], v.FirstEdge);
            WriteI32(d[12..], v.NumEdges);
            WriteI32(d[16..], v.TexInfo);
            WriteI32(d[20..], v.DispInfo);
            WriteI32(d[24..], v.SurfaceFogVolumeId);
            WriteU32(d[28..], v.Styles);
            WriteI32(d[32..], v.LightOfs);
            WriteF32(d[36..], v.Area);
            WriteI32(d[40..], v.LightmapTextureMinsX);
            WriteI32(d[44..], v.LightmapTextureMinsY);
            WriteI32(d[48..], v.LightmapTextureSizeX);
            WriteI32(d[52..], v.LightmapTextureSizeY);
            WriteI32(d[56..], v.OrigFace);
            if (v.NumPrims > 0x7FFFFFFF)
                throw new RecordOverflowException("face.numPrims", v.NumPrims, "31 bits");
            WriteU32(d[60..], (v.NumPrims << 1) | (v.DynamicShadowsEnabled ? 1u : 0u));
            WriteU32(d[64..], v.FirstPrimId);
            WriteU32(d[68..], v.SmoothingGroups);
        }
    );

    // planenum i32, children i32[2], mins i16[3], maxs i16[3], firstface u16, numfaces u16, area i16, 2 padding
    private static readonly RecordCodec<DNode> NodeV0 = new(
        32,
        s => new DNode
        {
            PlaneNum = ReadI32(s),
            Child0 = ReadI32(s[4..]),
            Child1 = ReadI32(s[8..]),
            Mins = ReadShortVector(s[12..]),
            Maxs = ReadShortVector(s[18..]),
            FirstFace = ReadU16(s[24..]),
            NumFaces = ReadU16(s[26..]),
            Area = ReadI16(s[28..]),
        },
        (Span<byte> d, in DNode v) =>
        {
            WriteI32(d, v.PlaneNum);
            WriteI32(d[4..], v.Child0);
            WriteI32(d[8..], v.Child1);
            WriteShortVector(d[12..], v.Mins, "node.mins");
            WriteShortVector(d[18..], v.Maxs, "node.maxs");
            WriteU16(d[24..], v.FirstFace, "node.firstface");
            WriteU16(d[26..], v.NumFaces, "node.numfaces");
            BinaryPrimitives.WriteInt16LittleEndian(d[28..], v.Area);
        }
    );

    // planenum i32, children i32[2], mins f32[3], maxs f32[3], firstface u32, numfaces u32, area i16, 2 padding
    private static readonly RecordCodec<DNode> NodeV1 = new(
        48,
        s => new DNode
        {
            PlaneNum = ReadI32(s),
            Child0 = ReadI32(s[4..]),
            Child1 = ReadI32(s[8..]),
            Mins = ReadVector(s[12..]),
            Maxs = ReadVector(s[24..]),
            FirstFace = ReadU32(s[36..]),
            NumFaces = ReadU32(s[40..]),
            Area = ReadI16(s[44..]),
        },
        (Span<byte> d, in DNode v) =>
        {
            WriteI32(d, v.PlaneNum);
            WriteI32(d[4..], v.Child0);
            WriteI32(d[8..], v.Child1);
            WriteVector(d[12..], v.Mins);
            WriteVector(d[24..], v.Maxs);
            WriteU32(d[36..], v.FirstFace);
            WriteU32(d[40..], v.NumFaces);
            BinaryPrimitives.WriteInt16LittleEndian(d[44..], v.Area);
        }
    );

    // contents i32, cluster i16, area:9 flags:7 (u16, area in the low bits), mins i16[3], maxs i16[3],
    // firstleafface u16, numleaffaces u16, firstleafbrush u16, numleafbrushes u16, leafWaterDataID i16,
    // then in v0 only a 24-byte CompressedLightCube, then 2 padding
    private static DLeaf ReadLeafV0V1(ReadOnlySpan<byte> s, bool ambient)
    {
        ushort bits = ReadU16(s[6..]);
        return new DLeaf
        {
            Contents = ReadI32(s),
            Cluster = ReadI16(s[4..]),
            Area = bits & 0x1FF,
            Flags = bits >> 9,
            Mins = ReadShortVector(s[8..]),
            Maxs = ReadShortVector(s[14..]),
            FirstLeafFace = ReadU16(s[20..]),
            NumLeafFaces = ReadU16(s[22..]),
            FirstLeafBrush = ReadU16(s[24..]),
            NumLeafBrushes = ReadU16(s[26..]),
            LeafWaterDataId = ReadI16(s[28..]),
            AmbientLighting = ambient
                ? new CompressedLightCube(ReadU64(s[30..]), ReadU64(s[38..]), ReadU64(s[46..]))
                : default,
        };
    }

    private static void WriteLeafV0V1(Span<byte> d, in DLeaf v, bool ambient)
    {
        WriteI32(d, v.Contents);
        WriteI16(d[4..], v.Cluster, "leaf.cluster");
        WriteBits(d[6..], v.Area, 9, v.Flags, 7);
        WriteShortVector(d[8..], v.Mins, "leaf.mins");
        WriteShortVector(d[14..], v.Maxs, "leaf.maxs");
        WriteU16(d[20..], v.FirstLeafFace, "leaf.firstleafface");
        WriteU16(d[22..], v.NumLeafFaces, "leaf.numleaffaces");
        WriteU16(d[24..], v.FirstLeafBrush, "leaf.firstleafbrush");
        WriteU16(d[26..], v.NumLeafBrushes, "leaf.numleafbrushes");
        WriteI16(d[28..], v.LeafWaterDataId, "leaf.leafWaterDataID");
        if (ambient)
        {
            WriteU64(d[30..], v.AmbientLighting.Bytes0To7);
            WriteU64(d[38..], v.AmbientLighting.Bytes8To15);
            WriteU64(d[46..], v.AmbientLighting.Bytes16To23);
        }
    }

    private static readonly RecordCodec<DLeaf> LeafV0 = new(
        56,
        s => ReadLeafV0V1(s, ambient: true),
        (Span<byte> d, in DLeaf v) => WriteLeafV0V1(d, v, ambient: true)
    );

    private static readonly RecordCodec<DLeaf> LeafV1 = new(
        32,
        s => ReadLeafV0V1(s, ambient: false),
        (Span<byte> d, in DLeaf v) => WriteLeafV0V1(d, v, ambient: false)
    );

    // contents i32, cluster i32, area:17 flags:15 (u32, area in the low bits), mins f32[3], maxs f32[3],
    // firstleafface u32, numleaffaces u32, firstleafbrush u32, numleafbrushes u32, leafWaterDataID i32
    private static readonly RecordCodec<DLeaf> LeafV2 = new(
        56,
        s =>
        {
            uint bits = ReadU32(s[8..]);
            return new DLeaf
            {
                Contents = ReadI32(s),
                Cluster = ReadI32(s[4..]),
                Area = (int)(bits & 0x1FFFF),
                Flags = (int)(bits >> 17),
                Mins = ReadVector(s[12..]),
                Maxs = ReadVector(s[24..]),
                FirstLeafFace = ReadU32(s[36..]),
                NumLeafFaces = ReadU32(s[40..]),
                FirstLeafBrush = ReadU32(s[44..]),
                NumLeafBrushes = ReadU32(s[48..]),
                LeafWaterDataId = ReadI32(s[52..]),
            };
        },
        (Span<byte> d, in DLeaf v) =>
        {
            WriteI32(d, v.Contents);
            WriteI32(d[4..], v.Cluster);
            WriteBits(d[8..], v.Area, 17, v.Flags, 15);
            WriteVector(d[12..], v.Mins);
            WriteVector(d[24..], v.Maxs);
            WriteU32(d[36..], v.FirstLeafFace);
            WriteU32(d[40..], v.NumLeafFaces);
            WriteU32(d[44..], v.FirstLeafBrush);
            WriteU32(d[48..], v.NumLeafBrushes);
            WriteI32(d[52..], v.LeafWaterDataId);
        }
    );

    // planenum u16, texinfo i16, dispinfo i16, bevel i16
    private static readonly RecordCodec<DBrushSide> BrushSideV0ShortBevel = new(
        8,
        s => new DBrushSide(ReadU16(s), ReadI16(s[2..]), ReadI16(s[4..]), (byte)ReadI16(s[6..]), 0),
        (Span<byte> d, in DBrushSide v) =>
        {
            WriteU16(d, v.PlaneNum, "brushside.planenum");
            WriteI16(d[2..], v.TexInfo, "brushside.texinfo");
            WriteI16(d[4..], v.DispInfo, "brushside.dispinfo");
            BinaryPrimitives.WriteInt16LittleEndian(d[6..], v.Bevel);
        }
    );

    // planenum u16, texinfo i16, dispinfo i16, bevel u8, thin u8
    private static readonly RecordCodec<DBrushSide> BrushSideV0 = new(
        8,
        s => new DBrushSide(ReadU16(s), ReadI16(s[2..]), ReadI16(s[4..]), s[6], s[7]),
        (Span<byte> d, in DBrushSide v) =>
        {
            WriteU16(d, v.PlaneNum, "brushside.planenum");
            WriteI16(d[2..], v.TexInfo, "brushside.texinfo");
            WriteI16(d[4..], v.DispInfo, "brushside.dispinfo");
            d[6] = v.Bevel;
            d[7] = v.Thin;
        }
    );

    // planenum u32, texinfo i32, dispinfo i32, bevel u8, thin u8, 2 padding
    private static readonly RecordCodec<DBrushSide> BrushSideV1 = new(
        16,
        s => new DBrushSide(ReadU32(s), ReadI32(s[4..]), ReadI32(s[8..]), s[12], s[13]),
        (Span<byte> d, in DBrushSide v) =>
        {
            WriteU32(d, v.PlaneNum);
            WriteI32(d[4..], v.TexInfo);
            WriteI32(d[8..], v.DispInfo);
            d[12] = v.Bevel;
            d[13] = v.Thin;
        }
    );

    private static readonly RecordCodec<DFaceBrushList> FaceBrushListV0 = new(
        4,
        s => new DFaceBrushList(ReadU16(s), ReadU16(s[2..])),
        (Span<byte> d, in DFaceBrushList v) =>
        {
            WriteU16(d, v.Count, "facebrushlist.count");
            WriteU16(d[2..], v.Start, "facebrushlist.start");
        }
    );

    private static readonly RecordCodec<DFaceBrushList> FaceBrushListV1 = new(
        8,
        s => new DFaceBrushList(ReadU32(s), ReadU32(s[4..])),
        (Span<byte> d, in DFaceBrushList v) =>
        {
            WriteU32(d, v.Count);
            WriteU32(d[4..], v.Start);
        }
    );

    private static readonly RecordCodec<DLeafAmbientIndex> LeafAmbientIndexV0 = new(
        4,
        s => new DLeafAmbientIndex(ReadU16(s), ReadU16(s[2..])),
        (Span<byte> d, in DLeafAmbientIndex v) =>
        {
            WriteU16(d, v.SampleCount, "leafambientindex.ambientSampleCount");
            WriteU16(d[2..], v.FirstSample, "leafambientindex.firstAmbientSample");
        }
    );

    private static readonly RecordCodec<DLeafAmbientIndex> LeafAmbientIndexV1 = new(
        8,
        s => new DLeafAmbientIndex(ReadU32(s), ReadU32(s[4..])),
        (Span<byte> d, in DLeafAmbientIndex v) =>
        {
            WriteU32(d, v.SampleCount);
            WriteU32(d[4..], v.FirstSample);
        }
    );

    /// <summary>An unsigned index stored as a u16 or u32.</summary>
    private static RecordCodec<uint> Index(int size, string name)
    {
        return size == 2
            ? new RecordCodec<uint>(2, s => ReadU16(s), (Span<byte> d, in uint v) => WriteU16(d, v, name))
            : new RecordCodec<uint>(4, ReadU32, (Span<byte> d, in uint v) => WriteU32(d, v));
    }

    private static ushort ReadU16(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(s);
    }

    private static short ReadI16(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(s);
    }

    private static uint ReadU32(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(s);
    }

    private static int ReadI32(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(s);
    }

    private static ulong ReadU64(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(s);
    }

    private static float ReadF32(ReadOnlySpan<byte> s)
    {
        return BinaryPrimitives.ReadSingleLittleEndian(s);
    }

    private static Vector3 ReadVector(ReadOnlySpan<byte> s)
    {
        return new Vector3(ReadF32(s), ReadF32(s[4..]), ReadF32(s[8..]));
    }

    private static Vector3 ReadShortVector(ReadOnlySpan<byte> s)
    {
        return new Vector3(ReadI16(s), ReadI16(s[2..]), ReadI16(s[4..]));
    }

    private static void WriteU16(Span<byte> d, uint value, string field)
    {
        if (value > ushort.MaxValue)
            throw new RecordOverflowException(field, value, "u16");

        BinaryPrimitives.WriteUInt16LittleEndian(d, (ushort)value);
    }

    private static void WriteI16(Span<byte> d, int value, string field)
    {
        if (value is < short.MinValue or > short.MaxValue)
            throw new RecordOverflowException(field, value, "short");

        BinaryPrimitives.WriteInt16LittleEndian(d, (short)value);
    }

    private static void WriteU32(Span<byte> d, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(d, value);
    }

    private static void WriteI32(Span<byte> d, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(d, value);
    }

    private static void WriteU64(Span<byte> d, ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(d, value);
    }

    private static void WriteF32(Span<byte> d, float value)
    {
        BinaryPrimitives.WriteSingleLittleEndian(d, value);
    }

    private static void WriteVector(Span<byte> d, Vector3 v)
    {
        WriteF32(d, v.X);
        WriteF32(d[4..], v.Y);
        WriteF32(d[8..], v.Z);
    }

    /// <summary>Bounds stored as shorts: the values must already be whole numbers in range.</summary>
    private static void WriteShortVector(Span<byte> d, Vector3 v, string field)
    {
        WriteShortCoord(d, v.X, field + ".x");
        WriteShortCoord(d[2..], v.Y, field + ".y");
        WriteShortCoord(d[4..], v.Z, field + ".z");
    }

    private static void WriteShortCoord(Span<byte> d, float value, string field)
    {
        if (value != MathF.Truncate(value) || value is < short.MinValue or > short.MaxValue)
            throw new RecordOverflowException(field, value, "short");

        BinaryPrimitives.WriteInt16LittleEndian(d, (short)value);
    }

    /// <summary>Two bitfields packed into a u16 or u32, the first in the low bits.</summary>
    private static void WriteBits(Span<byte> d, int low, int lowBits, int high, int highBits)
    {
        if (low < 0 || low >= 1 << lowBits)
            throw new RecordOverflowException("leaf.area", low, $"{lowBits} bits");
        if (high < 0 || high >= 1 << highBits)
            throw new RecordOverflowException("leaf.flags", high, $"{highBits} bits");

        uint packed = (uint)low | ((uint)high << lowBits);
        if (lowBits + highBits == 16)
            BinaryPrimitives.WriteUInt16LittleEndian(d, (ushort)packed);
        else
            WriteU32(d, packed);
    }
}
