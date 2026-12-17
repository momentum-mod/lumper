namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using System.Linq;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using NLog;

/// <summary>
/// Layout of the brush-entity-related lumps of one BSP: record sizes and field widths, picked from the lump
/// versions in its header, plus the limits that apply when appending to them.
///
/// The layout follows the <em>lump</em> version, not the BSP version. The one exception is brushsides v0,
/// whose last field differs between BSP versions (see <see cref="BrushSideLayout"/>).
/// </summary>
public sealed class BspFormat
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public const int PlaneSize = 20;
    public const int VertexSize = 12;
    public const int SurfedgeSize = 4;
    public const int BrushSize = 12;
    public const int ModelSize = 48;
    public const int VertNormalSize = 12;
    public const int LeafMinDistToWaterSize = 2;
    public const int FaceMacroTextureInfoSize = 2;

    /// <summary>BSP versions the engine loads.</summary>
    public static IReadOnlyList<int> SupportedBspVersions { get; } = [19, 20, 21, 22, 25];

    // Lumps whose layout we need, the versions we know, and whether a map must have data in them.
    // Optional lumps that are empty are left alone.
    private static readonly (BspLumpType Type, bool Required, int[] Versions)[] KnownLumps =
    [
        (BspLumpType.Planes, true, [0]),
        (BspLumpType.Vertexes, true, [0]),
        (BspLumpType.Edges, true, [0, 1]),
        (BspLumpType.Surfedges, true, [0]),
        (BspLumpType.Faces, true, [1, 2]),
        (BspLumpType.FacesHdr, false, [1, 2]),
        (BspLumpType.Nodes, true, [0, 1]),
        (BspLumpType.Leafs, true, [0, 1, 2]),
        (BspLumpType.Leafbrushes, true, [0, 1]),
        (BspLumpType.Brushes, true, [0]),
        (BspLumpType.Brushsides, true, [0, 1]),
        (BspLumpType.Models, true, [0]),
        (BspLumpType.Vertnormals, false, [0]),
        (BspLumpType.Vertnormalindices, false, [0, 1]),
        (BrushEntityLumps.FaceBrushes, false, [0, 1]),
        (BrushEntityLumps.FaceBrushList, false, [0, 1]),
        (BspLumpType.LeafAmbientIndex, false, [0, 1]),
        (BspLumpType.LeafAmbientIndexHdr, false, [0, 1]),
        (BspLumpType.Leafmindisttowater, false, [0]),
        (BspLumpType.Faceids, false, [0]),
        (BspLumpType.FaceMacroTextureInfo, false, [0]),
    ];

    private BspFormat() { }

    public int BspVersion { get; private init; }

    public int EdgeVersion { get; private init; }
    public int FaceVersion { get; private init; }
    public int NodeVersion { get; private init; }
    public int LeafVersion { get; private init; }
    public int LeafBrushVersion { get; private init; }
    public BrushSideLayout BrushSideLayout { get; private init; }
    public int VertNormalIndexVersion { get; private init; }
    public int FaceBrushesVersion { get; private init; }
    public int FaceBrushListVersion { get; private init; }
    public int LeafAmbientIndexVersion { get; private init; }
    public int LeafAmbientIndexHdrVersion { get; private init; }

    /// <summary>
    /// The optional lumps (FACES_HDR, FACEIDS, VERTNORMALS, ...) that have data in this map. Empty optional
    /// lumps aren't appended to, and their versions are meaningless.
    /// </summary>
    public IReadOnlySet<BspLumpType> OptionalLumpsPresent { get; private init; } = new HashSet<BspLumpType>();

    public bool Has(BspLumpType type)
    {
        return OptionalLumpsPresent.Contains(type);
    }

    /// <summary>Bytes per face in LUMP_FACEIDS (2 in Valve maps, 4 in v25), or 0 if the lump is empty.</summary>
    public int FaceIdSize { get; private init; }

    /// <summary><c>dedge_t</c>: v0 <c>u16 v[2]</c>, v1 <c>u32 v[2]</c>.</summary>
    public int EdgeSize => EdgeVersion == 0 ? 4 : 8;

    /// <summary>
    /// <c>dface_t</c>, also used by FACES_HDR and ORIGINALFACES (which has no version of its own).
    /// </summary>
    public int FaceSize => FaceVersion == 1 ? 56 : 72;

    /// <summary><c>dnode_t</c>: v0 has short bounds and a u16 face range.</summary>
    public int NodeSize => NodeVersion == 0 ? 32 : 48;

    /// <summary><c>dleaf_t</c>: v0 is v1 plus a 24-byte ambient cube, v2 has float bounds and u32 ranges.</summary>
    public int LeafSize => LeafVersion == 1 ? 32 : 56;

    public int LeafBrushSize => LeafBrushVersion == 0 ? 2 : 4;

    public int BrushSideSize => BrushSideLayout == BrushSideLayout.Version1 ? 16 : 8;

    public int VertNormalIndexSize => VertNormalIndexVersion == 0 ? 2 : 4;

    public int FaceBrushesSize => FaceBrushesVersion == 0 ? 2 : 4;

    public int FaceBrushListSize => FaceBrushListVersion == 0 ? 4 : 8;

    public int LeafAmbientIndexSize => LeafAmbientIndexVersion == 0 ? 4 : 8;

    public int LeafAmbientIndexHdrSize => LeafAmbientIndexHdrVersion == 0 ? 4 : 8;

    /// <summary>
    /// Coordinates must stay within ±this. MAX_COORD_INTEGER is 65536 for v25; older maps keep 16384 (v0 nodes
    /// and leaves store bounds as shorts).
    /// </summary>
    public int MaxCoord => BspVersion == 25 ? 65536 : 16384;

    public BspLimits Limits { get; private set; } = null!;

    /// <summary>
    /// Work out the layout of a loaded BSP.
    /// </summary>
    /// <exception cref="UnsupportedBspFormatException">The BSP version or a lump version isn't supported</exception>
    public static BspFormat From(BspFile bsp)
    {
        List<string> errors = [];

        if (!SupportedBspVersions.Contains(bsp.Version))
            errors.Add($"BSP version {bsp.Version} is not supported");

        HashSet<BspLumpType> optionalLumpsPresent = [];
        foreach ((BspLumpType type, bool required, int[] versions) in KnownLumps)
        {
            Lump<BspLumpType> lump = bsp.GetLump(type);
            bool empty = LumpLength(lump) == 0;

            if (!empty && !required)
                _ = optionalLumpsPresent.Add(type);

            if (empty && required)
                errors.Add($"{BrushEntityLumps.Name(type)} is empty");
            else if (!empty && !versions.Contains(lump.Version))
                errors.Add($"{BrushEntityLumps.Name(type)} version {lump.Version} is not supported");
        }

        Lump<BspLumpType> faces = bsp.GetLump(BspLumpType.Faces);
        Lump<BspLumpType> facesHdr = bsp.GetLump(BspLumpType.FacesHdr);
        if (LumpLength(facesHdr) > 0 && facesHdr.Version != faces.Version)
        {
            errors.Add(
                $"{BrushEntityLumps.Name(BspLumpType.FacesHdr)} version {facesHdr.Version} doesn't match "
                    + $"{BrushEntityLumps.Name(BspLumpType.Faces)} version {faces.Version}"
            );
        }

        if (errors.Count > 0)
            throw new UnsupportedBspFormatException(errors);

        if (bsp.Version == 22)
            Logger.Warn("BSP version 22 is treated like version 21");

        var format = new BspFormat
        {
            BspVersion = bsp.Version,
            EdgeVersion = bsp.GetLump(BspLumpType.Edges).Version,
            FaceVersion = faces.Version,
            NodeVersion = bsp.GetLump(BspLumpType.Nodes).Version,
            LeafVersion = bsp.GetLump(BspLumpType.Leafs).Version,
            LeafBrushVersion = bsp.GetLump(BspLumpType.Leafbrushes).Version,
            BrushSideLayout = bsp.GetLump(BspLumpType.Brushsides).Version switch
            {
                0 when bsp.Version < 21 => BrushSideLayout.Version0ShortBevel,
                0 => BrushSideLayout.Version0,
                _ => BrushSideLayout.Version1,
            },
            VertNormalIndexVersion = bsp.GetLump(BspLumpType.Vertnormalindices).Version,
            FaceBrushesVersion = bsp.GetLump(BrushEntityLumps.FaceBrushes).Version,
            FaceBrushListVersion = bsp.GetLump(BrushEntityLumps.FaceBrushList).Version,
            LeafAmbientIndexVersion = bsp.GetLump(BspLumpType.LeafAmbientIndex).Version,
            LeafAmbientIndexHdrVersion = bsp.GetLump(BspLumpType.LeafAmbientIndexHdr).Version,
            FaceIdSize = GetFaceIdSize(bsp, faces),
            OptionalLumpsPresent = optionalLumpsPresent,
        };

        format.Limits = BspLimits.For(format);
        return format;
    }

    /// <summary>
    /// Decompressed length of an unmanaged or raw lump.
    /// </summary>
    public static long LumpLength(Lump<BspLumpType> lump)
    {
        return lump switch
        {
            UnmanagedLump<BspLumpType> { Empty: true } => 0,
            UnmanagedLump<BspLumpType> { IsCompressed: true } unmanaged => unmanaged.UncompressedLength,
            UnmanagedLump<BspLumpType> unmanaged => unmanaged.DataStreamLength,
            RawLump<BspLumpType> raw => raw.Length,
            _ => throw new InvalidOperationException(
                $"{BrushEntityLumps.Name(lump.Type)} is a {lump.GetType().Name}, expected a lump of raw data"
            ),
        };
    }

    private static int GetFaceIdSize(BspFile bsp, Lump<BspLumpType> faces)
    {
        long faceIdsLength = LumpLength(bsp.GetLump(BspLumpType.Faceids));
        if (faceIdsLength == 0)
            return 0;

        int faceSize = faces.Version == 1 ? 56 : 72;
        long faceCount = LumpLength(faces) / faceSize;
        long size = faceCount == 0 ? 0 : faceIdsLength / faceCount;

        if (size is not (2 or 4) || size * faceCount != faceIdsLength)
        {
            throw new UnsupportedBspFormatException(
                [
                    $"{BrushEntityLumps.Name(BspLumpType.Faceids)} is {faceIdsLength} bytes for {faceCount} faces, "
                        + "expected 2 or 4 bytes per face",
                ]
            );
        }

        return (int)size;
    }
}

/// <summary>
/// Layouts of <c>dbrushside_t</c>.
/// </summary>
public enum BrushSideLayout
{
    /// <summary>8 bytes, ends in <c>short bevel</c>. Lump v0 in BSP 19 and 20.</summary>
    Version0ShortBevel,

    /// <summary>8 bytes, ends in <c>u8 bevel, u8 thin</c>. Lump v0 in BSP 21 and later.</summary>
    Version0,

    /// <summary>16 bytes: <c>u32 planenum, i32 texinfo, i32 dispinfo, u8 bevel, u8 thin</c> + 2 padding.</summary>
    Version1,
}

public sealed class UnsupportedBspFormatException(IReadOnlyList<string> errors)
    : Exception("Unsupported BSP format: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
