namespace Lumper.Lib.BrushEntities.Bsp;

using Lumper.Lib.Bsp.Enum;

/// <summary>
/// LUMP_* names of lumps, including the ones <see cref="BspLumpType"/> calls unused.
/// </summary>
public static class BrushEntityLumps
{
    /// <summary>LUMP_FACEBRUSHES (22): brush indices for faces made from more than one brush.</summary>
    public const BspLumpType FaceBrushes = BspLumpType.Unused0;

    /// <summary>LUMP_FACEBRUSHLIST (23): per face, the brushes it came from.</summary>
    public const BspLumpType FaceBrushList = BspLumpType.Unused1;

    /// <summary>LUMP_* name of a lump, e.g. LUMP_FACEBRUSHLIST, for messages.</summary>
    public static string Name(BspLumpType type)
    {
        return type switch
        {
            FaceBrushes => "LUMP_FACEBRUSHES",
            FaceBrushList => "LUMP_FACEBRUSHLIST",
            BspLumpType.FaceMacroTextureInfo => "LUMP_FACE_MACRO_TEXTURE_INFO",
            BspLumpType.LeafAmbientIndex => "LUMP_LEAF_AMBIENT_INDEX",
            BspLumpType.LeafAmbientIndexHdr => "LUMP_LEAF_AMBIENT_INDEX_HDR",
            BspLumpType.FacesHdr => "LUMP_FACES_HDR",
            _ => "LUMP_" + type.ToString().ToUpperInvariant(),
        };
    }
}
