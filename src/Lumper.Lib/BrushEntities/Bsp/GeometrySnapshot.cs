namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;

/// <summary>
/// Decompressed copies of every lump adding brush entities appends to. Appending to the snapshot doesn't change
/// the <see cref="BspFile"/>; the changed lumps are written back only once everything has been added.
///
/// Optional lumps the map doesn't have (e.g. FACES_HDR in an LDR map) are null and stay empty.
/// </summary>
public sealed class GeometrySnapshot
{
    private const int ContentsSolid = 0x1;

    private GeometrySnapshot(BspFormat format, RecordCodecs codecs)
    {
        Format = format;
        Codecs = codecs;
    }

    public BspFormat Format { get; }

    public RecordCodecs Codecs { get; }

    public LumpArray<DPlane> Planes { get; private init; } = null!;
    public LumpArray<Vector3> Vertexes { get; private init; } = null!;
    public LumpArray<DEdge> Edges { get; private init; } = null!;
    public LumpArray<int> Surfedges { get; private init; } = null!;
    public LumpArray<DFace> Faces { get; private init; } = null!;
    public LumpArray<DNode> Nodes { get; private init; } = null!;
    public LumpArray<DLeaf> Leafs { get; private init; } = null!;
    public LumpArray<uint> LeafBrushes { get; private init; } = null!;
    public LumpArray<DBrush> Brushes { get; private init; } = null!;
    public LumpArray<DBrushSide> BrushSides { get; private init; } = null!;
    public LumpArray<DModel> Models { get; private init; } = null!;

    public LumpArray<DFace>? FacesHdr { get; private init; }
    public LumpArray<DFace>? OriginalFaces { get; private init; }
    public LumpArray<Vector3>? VertNormals { get; private init; }
    public LumpArray<uint>? VertNormalIndices { get; private init; }
    public LumpArray<DFaceBrushList>? FaceBrushList { get; private init; }
    public LumpArray<uint>? FaceIds { get; private init; }
    public LumpArray<short>? FaceMacroTextureInfo { get; private init; }
    public LumpArray<DLeafAmbientIndex>? LeafAmbientIndex { get; private init; }
    public LumpArray<DLeafAmbientIndex>? LeafAmbientIndexHdr { get; private init; }
    public LumpArray<ushort>? LeafMinDistToWater { get; private init; }

    /// <summary>
    /// Copy the lumps out of a BSP and check it's safe to append to.
    /// </summary>
    /// <exception cref="UnsupportedBspFormatException">The BSP or one of its lump versions isn't supported</exception>
    /// <exception cref="BspPreconditionException">The map's lumps are inconsistent in a way appending would break</exception>
    public static GeometrySnapshot Load(BspFile bsp)
    {
        var format = BspFormat.From(bsp);
        var codecs = new RecordCodecs(format);
        var loader = new Loader(bsp, format);

        var snapshot = new GeometrySnapshot(format, codecs)
        {
            Planes = loader.Required(BspLumpType.Planes, codecs.Planes),
            Vertexes = loader.Required(BspLumpType.Vertexes, codecs.Vertexes),
            Edges = loader.Required(BspLumpType.Edges, codecs.Edges),
            Surfedges = loader.Required(BspLumpType.Surfedges, codecs.Surfedges),
            Faces = loader.Required(BspLumpType.Faces, codecs.Faces),
            Nodes = loader.Required(BspLumpType.Nodes, codecs.Nodes),
            Leafs = loader.Required(BspLumpType.Leafs, codecs.Leafs),
            LeafBrushes = loader.Required(BspLumpType.Leafbrushes, codecs.LeafBrushes),
            Brushes = loader.Required(BspLumpType.Brushes, codecs.Brushes),
            BrushSides = loader.Required(BspLumpType.Brushsides, codecs.BrushSides),
            Models = loader.Required(BspLumpType.Models, codecs.Models),
            FacesHdr = loader.Optional(BspLumpType.FacesHdr, codecs.Faces),
            OriginalFaces = loader.Optional(BspLumpType.Originalfaces, codecs.Faces),
            VertNormals = loader.Optional(BspLumpType.Vertnormals, codecs.VertNormals),
            VertNormalIndices = loader.Optional(BspLumpType.Vertnormalindices, codecs.VertNormalIndices),
            FaceBrushList = loader.Optional(BrushEntityLumps.FaceBrushList, codecs.FaceBrushList),
            FaceIds = format.FaceIdSize > 0 ? loader.Optional(BspLumpType.Faceids, codecs.FaceIds) : null,
            FaceMacroTextureInfo = loader.Optional(BspLumpType.FaceMacroTextureInfo, codecs.FaceMacroTextureInfo),
            LeafAmbientIndex = loader.Optional(BspLumpType.LeafAmbientIndex, codecs.LeafAmbientIndex),
            LeafAmbientIndexHdr = loader.Optional(BspLumpType.LeafAmbientIndexHdr, codecs.LeafAmbientIndexHdr),
            LeafMinDistToWater = loader.Optional(BspLumpType.Leafmindisttowater, codecs.LeafMinDistToWater),
        };

        // Can't count records in a lump that isn't a whole number of them
        if (loader.Errors.Count > 0)
            throw new BspPreconditionException(loader.Errors);

        List<string> errors = snapshot.CheckPreconditions(bsp);
        if (errors.Count > 0)
            throw new BspPreconditionException(errors);

        return snapshot;
    }

    private List<string> CheckPreconditions(BspFile bsp)
    {
        List<string> errors = [];

        if (Planes.Count % 2 != 0)
            errors.Add($"{Planes.Name} has an odd number of planes ({Planes.Count}), they must come in pairs");

        if (Leafs.Count == 0 || Leafs[0].Contents != ContentsSolid)
            errors.Add($"{Leafs.Name}: leaf 0 must be the solid leaf");

        if (Models.Count == 0)
            errors.Add($"{Models.Name} is empty");

        // Lumps the engine indexes by face number
        CheckCount(errors, FacesHdr, Faces);
        CheckCount(errors, FaceBrushList, Faces);
        CheckCount(errors, FaceIds, Faces);
        CheckCount(errors, FaceMacroTextureInfo, Faces);

        // Lumps the engine indexes by leaf number
        CheckCount(errors, LeafAmbientIndex, Leafs);
        CheckCount(errors, LeafAmbientIndexHdr, Leafs);
        CheckCount(errors, LeafMinDistToWater, Leafs);

        // One vertex normal index per face vertex, in face order
        if (VertNormalIndices is not null)
        {
            long faceVertices = 0;
            for (int i = 0; i < Faces.Count; i++)
                faceVertices += Faces[i].NumEdges;

            if (VertNormalIndices.Count != faceVertices)
            {
                errors.Add(
                    $"{VertNormalIndices.Name} has {VertNormalIndices.Count} entries, but the faces have "
                        + $"{faceVertices} vertices"
                );
            }

            if (VertNormals is null)
                errors.Add(
                    $"{VertNormalIndices.Name} has entries but {BrushEntityLumps.Name(BspLumpType.Vertnormals)} is empty"
                );
        }
        else if (VertNormals is not null)
        {
            errors.Add(
                $"{VertNormals.Name} has entries but {BrushEntityLumps.Name(BspLumpType.Vertnormalindices)} is empty"
            );
        }

        // Leaves after v0 keep their ambient lighting in a separate lump, indexed per leaf. Without the index,
        // the lighting lump has one sample per leaf, which we don't support appending to.
        if (Format.LeafVersion > 0)
        {
            CheckAmbientLighting(errors, bsp, BspLumpType.LeafAmbientLighting, LeafAmbientIndex);
            CheckAmbientLighting(errors, bsp, BspLumpType.LeafAmbientLightingHdr, LeafAmbientIndexHdr);
        }

        return errors;
    }

    private static void CheckCount<T, TParent>(List<string> errors, LumpArray<T>? lump, LumpArray<TParent> parent)
    {
        if (lump is not null && lump.Count != parent.Count)
        {
            errors.Add($"{lump.Name} has {lump.Count} entries but {parent.Name} has {parent.Count}, they must match");
        }
    }

    private static void CheckAmbientLighting(
        List<string> errors,
        BspFile bsp,
        BspLumpType lightingType,
        LumpArray<DLeafAmbientIndex>? index
    )
    {
        if (index is null && BspFormat.LumpLength(bsp.GetLump(lightingType)) > 0)
        {
            errors.Add(
                $"{BrushEntityLumps.Name(lightingType)} has data but no leaf ambient index, which isn't supported"
            );
        }
    }

    /// <summary>Reads lumps, collecting errors instead of stopping at the first.</summary>
    private sealed class Loader(BspFile bsp, BspFormat format)
    {
        public List<string> Errors { get; } = [];

        public LumpArray<T> Required<T>(BspLumpType type, RecordCodec<T> codec)
        {
            return Load(type, codec) ?? new LumpArray<T>(BrushEntityLumps.Name(type), codec, []);
        }

        public LumpArray<T>? Optional<T>(BspLumpType type, RecordCodec<T> codec)
        {
            // ORIGINALFACES has no version of its own, so BspFormat doesn't track it
            bool present =
                type == BspLumpType.Originalfaces ? BspFormat.LumpLength(bsp.GetLump(type)) > 0 : format.Has(type);

            return present ? Load(type, codec) : null;
        }

        private LumpArray<T>? Load<T>(BspLumpType type, RecordCodec<T> codec)
        {
            try
            {
                return new LumpArray<T>(BrushEntityLumps.Name(type), codec, ReadLump(bsp.GetLump(type)));
            }
            catch (InvalidDataException ex)
            {
                Errors.Add(ex.Message);
                return null;
            }
        }

        private static byte[] ReadLump(Lump<BspLumpType> lump)
        {
            return lump switch
            {
                UnmanagedLump<BspLumpType> unmanaged => unmanaged.ReadDecompressed(),
                RawLump<BspLumpType> raw => [.. raw.Data],
                _ => throw new InvalidOperationException(
                    $"{BrushEntityLumps.Name(lump.Type)} is a {lump.GetType().Name}, expected a lump of raw data"
                ),
            };
        }
    }
}

/// <summary>
/// The map's lumps are inconsistent in a way that appending brush entities would break.
/// </summary>
public sealed class BspPreconditionException(IReadOnlyList<string> errors)
    : Exception("Can't add brush entities to this map: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
