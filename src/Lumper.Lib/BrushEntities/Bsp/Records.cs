namespace Lumper.Lib.BrushEntities.Bsp;

using System.Numerics;

// Version-neutral BSP records. Each field uses the widest type any lump version stores it as.
// The codecs inRecordCodecs narrow them on write and throw if a value doesn't fit.

/// <summary><c>dplane_t</c></summary>
public record struct DPlane(Vector3 Normal, float Dist, int Type);

/// <summary><c>dedge_t</c>: two vertex indices.</summary>
public record struct DEdge(uint V0, uint V1);

/// <summary><c>dbrush_t</c></summary>
public record struct DBrush(int FirstSide, int NumSides, int Contents);

/// <summary><c>dbrushside_t</c>. <see cref="Thin"/> isn't stored by <see cref="BrushSideLayout.Version0ShortBevel"/>.</summary>
public record struct DBrushSide(uint PlaneNum, int TexInfo, int DispInfo, byte Bevel, byte Thin);

/// <summary><c>dmodel_t</c></summary>
public record struct DModel(Vector3 Mins, Vector3 Maxs, Vector3 Origin, int HeadNode, int FirstFace, int NumFaces);

/// <summary><c>dfacebrushlist_t</c>. If <see cref="Count"/> is 1, <see cref="Start"/> is the brush index itself.</summary>
public record struct DFaceBrushList(uint Count, uint Start);

/// <summary><c>dleafambientindex_t</c></summary>
public record struct DLeafAmbientIndex(uint SampleCount, uint FirstSample);

/// <summary>
/// <c>dnode_t</c>. Children are node indices, or <c>-(leaf + 1)</c> for leaves. Bounds are floats in v1 and
/// shorts in v0; writing a v0 node needs whole numbers in the short range.
/// </summary>
public record struct DNode
{
    public int PlaneNum { get; set; }
    public int Child0 { get; set; }
    public int Child1 { get; set; }
    public Vector3 Mins { get; set; }
    public Vector3 Maxs { get; set; }
    public uint FirstFace { get; set; }
    public uint NumFaces { get; set; }
    public short Area { get; set; }
}

/// <summary>
/// <c>dleaf_t</c>. <see cref="Area"/> and <see cref="Flags"/> share a bitfield: 9 and 7 bits in v0/v1, 17 and
/// 15 bits in v2. Bounds are shorts in v0/v1 and floats in v2.
/// </summary>
public record struct DLeaf
{
    public int Contents { get; set; }
    public int Cluster { get; set; }
    public int Area { get; set; }
    public int Flags { get; set; }
    public Vector3 Mins { get; set; }
    public Vector3 Maxs { get; set; }
    public uint FirstLeafFace { get; set; }
    public uint NumLeafFaces { get; set; }
    public uint FirstLeafBrush { get; set; }
    public uint NumLeafBrushes { get; set; }
    public int LeafWaterDataId { get; set; }

    /// <summary>The 24-byte ambient light cube stored in v0 leaves, as raw bytes.</summary>
    public CompressedLightCube AmbientLighting { get; set; }
}

/// <summary>Raw bytes of a <c>CompressedLightCube</c> (6 × <c>ColorRGBExp32</c>).</summary>
public record struct CompressedLightCube(ulong Bytes0To7, ulong Bytes8To15, ulong Bytes16To23);

/// <summary>
/// <c>dface_t</c>, also used for FACES_HDR and ORIGINALFACES.
/// </summary>
public record struct DFace
{
    /// <summary>No light styles: all four style bytes 255.</summary>
    public const uint NoStyles = 0xFFFFFFFF;

    public uint PlaneNum { get; set; }
    public byte Side { get; set; }
    public byte OnNode { get; set; }
    public int FirstEdge { get; set; }
    public int NumEdges { get; set; }
    public int TexInfo { get; set; }
    public int DispInfo { get; set; }
    public int SurfaceFogVolumeId { get; set; }

    /// <summary>The four light style bytes, little-endian.</summary>
    public uint Styles { get; set; }

    public int LightOfs { get; set; }
    public float Area { get; set; }
    public int LightmapTextureMinsX { get; set; }
    public int LightmapTextureMinsY { get; set; }
    public int LightmapTextureSizeX { get; set; }
    public int LightmapTextureSizeY { get; set; }
    public int OrigFace { get; set; }
    public uint NumPrims { get; set; }

    /// <summary>
    /// v1 stores this inverted in the top bit of the primitive count (set = shadows disabled), v2 in bit 0 of
    /// its bitfield (set = enabled).
    /// </summary>
    public bool DynamicShadowsEnabled { get; set; }

    public uint FirstPrimId { get; set; }
    public uint SmoothingGroups { get; set; }
}
