namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using Lumper.Lib.Bsp.Enum;

/// <summary>
/// The most records each lump can hold after appending, for one BSP layout.
///
/// Each limit is the lower of the engine's limit and the largest index the narrowest field pointing into the
/// lump can hold, e.g. a v0 brushside stores its plane as a u16, so a map with v0 brushsides can have at most
/// 65536 planes.
/// </summary>
public sealed record BspLimits
{
    private const int U16Count = ushort.MaxValue + 1;
    private const int S16Count = short.MaxValue + 1;

    public required int Planes { get; init; }
    public required int Vertexes { get; init; }
    public required int Edges { get; init; }
    public required int Surfedges { get; init; }
    public required int Faces { get; init; }
    public required int Nodes { get; init; }
    public required int Leafs { get; init; }
    public required int LeafBrushes { get; init; }
    public required int Brushes { get; init; }
    public required int BrushSides { get; init; }
    public required int Models { get; init; }
    public required int Texinfo { get; init; }
    public required int Texdata { get; init; }
    public required int VertNormals { get; init; }
    public required int VertNormalIndices { get; init; }

    /// <summary>
    /// Momentum's engine applies these to every BSP version it loads, so the Valve limits don't apply.
    /// </summary>
    private static readonly BspLimits Engine = new()
    {
        Planes = 1048576,
        Vertexes = 1048576,
        Edges = 4096000,
        Surfedges = 8192000 - 1,
        Faces = 1048576,
        Nodes = 1048576,
        Leafs = 1048576,
        LeafBrushes = 1048576,
        Brushes = 131072,
        BrushSides = 131072 * 10,

        // Brush models go through the model precache, which holds 4096 models, props included
        Models = 4096,

        Texinfo = int.MaxValue,
        Texdata = 16384,
        VertNormals = 1048576,
        VertNormalIndices = 1048576,
    };

    public static BspLimits For(BspFormat format)
    {
        bool narrowFaces = format.FaceVersion == 1; // u16 planenum, short texinfo
        bool narrowBrushSides = format.BrushSideLayout != BrushSideLayout.Version1; // u16 planenum, short texinfo

        return Engine with
        {
            Planes = Cap(Engine.Planes, narrowFaces || narrowBrushSides, U16Count),
            Vertexes = Cap(Engine.Vertexes, format.EdgeVersion == 0, U16Count), // u16 v[2]

            // u16 firstface and firstleafbrush. One less than fits, since a node without faces or a leaf without
            // brushes at the end of the map has the lump's count there.
            Faces = Cap(Engine.Faces, format.NodeVersion == 0, U16Count - 1),
            LeafBrushes = Cap(Engine.LeafBrushes, format.LeafVersion < 2, U16Count - 1),

            Brushes = Cap(
                Engine.Brushes,
                format.LeafBrushVersion == 0 // u16 brush index
                    || (format.Has(BrushEntityLumps.FaceBrushList) && format.FaceBrushListVersion == 0), // u16 start
                U16Count
            ),
            Texinfo = Cap(Engine.Texinfo, narrowFaces || narrowBrushSides, S16Count),
            VertNormals = Cap(
                Engine.VertNormals,
                format.Has(BspLumpType.Vertnormalindices) && format.VertNormalIndexVersion == 0, // u16
                U16Count
            ),
        };
    }

    private static int Cap(int limit, bool narrow, int fieldCount)
    {
        return narrow ? Math.Min(limit, fieldCount) : limit;
    }
}
