namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps.BspLumps;

/// <summary>
/// Checks the invariants the engine relies on in the brush model lumps: indices in range, lumps that run
/// parallel to faces and leaves matching in length, plane pairs, and every model's tree and face ranges.
///
/// Holds for most vbsp-compiled maps, apart from one rule: vbsp often gives a face a different plane from its
/// node's. Callers adding to a map can limit that rule to the faces they added.
/// </summary>
public static class BspIntegrityChecker
{
    /// <summary>Stop collecting errors after this many.</summary>
    public const int MaxErrors = 100;

    /// <summary>Check a loaded BSP.</summary>
    /// <param name="bsp">The map</param>
    /// <param name="firstNewFace">Faces from this one on must have exactly their node's plane</param>
    /// <returns>Problems found, empty if none</returns>
    /// <exception cref="UnsupportedBspFormatException">The BSP or one of its lump versions isn't supported</exception>
    public static IReadOnlyList<string> Check(BspFile bsp, int firstNewFace = 0)
    {
        GeometrySnapshot snapshot;
        try
        {
            snapshot = GeometrySnapshot.Load(bsp);
        }
        catch (BspPreconditionException ex)
        {
            return ex.Errors;
        }

        return Check(snapshot, bsp.GetLump<TexInfoLump>()?.Data.Count ?? 0, firstNewFace);
    }

    /// <summary>Check a snapshot, e.g. after appending brush entities to it.</summary>
    /// <param name="snapshot">Lumps to check</param>
    /// <param name="texInfoCount">Number of texinfos in the map, including any about to be added</param>
    /// <param name="firstNewFace">Faces from this one on must have exactly their node's plane</param>
    /// <returns>Problems found, empty if none</returns>
    public static IReadOnlyList<string> Check(GeometrySnapshot snapshot, int texInfoCount, int firstNewFace = 0)
    {
        var errors = new Errors();

        CheckParallelCounts(snapshot, errors.List);

        if (snapshot.Leafs.Count == 0 || snapshot.Leafs[0].Contents != 0x1)
            errors.Add($"{snapshot.Leafs.Name}: leaf 0 must be the solid leaf");

        CheckPlanes(snapshot, errors);
        CheckEdges(snapshot, errors);
        CheckFaces(snapshot, snapshot.Faces, texInfoCount, errors);
        if (snapshot.FacesHdr is not null)
            CheckHdrFaces(snapshot, snapshot.FacesHdr, errors);
        // Original faces keep vbsp's texinfo indices from before it removed unused texinfos, so they can point
        // past the end of the lump. Only tools read them.
        if (snapshot.OriginalFaces is not null)
            CheckFaces(snapshot, snapshot.OriginalFaces, texInfoCount: null, errors);
        CheckFaceParallels(snapshot, errors);
        CheckBrushes(snapshot, texInfoCount, errors);
        CheckLeafs(snapshot, errors);
        CheckTrees(snapshot, firstNewFace, errors);

        return errors.Result();
    }

    /// <summary>
    /// The lumps the engine indexes by face or leaf number must have one entry per face or leaf, and
    /// VERTNORMALINDICES one per face vertex.
    /// </summary>
    internal static void CheckParallelCounts(GeometrySnapshot s, List<string> errors)
    {
        CheckCount(errors, s.FacesHdr, s.Faces);
        CheckCount(errors, s.FaceBrushList, s.Faces);
        CheckCount(errors, s.FaceIds, s.Faces);
        CheckCount(errors, s.FaceMacroTextureInfo, s.Faces);
        CheckCount(errors, s.LeafAmbientIndex, s.Leafs);
        CheckCount(errors, s.LeafAmbientIndexHdr, s.Leafs);
        CheckCount(errors, s.LeafMinDistToWater, s.Leafs);

        if (s.VertNormalIndices is not null)
        {
            long faceVertices = 0;
            for (int i = 0; i < s.Faces.Count; i++)
                faceVertices += s.Faces[i].NumEdges;

            if (s.VertNormalIndices.Count != faceVertices)
            {
                errors.Add(
                    $"{s.VertNormalIndices.Name} has {s.VertNormalIndices.Count} entries, but the faces have "
                        + $"{faceVertices} vertices"
                );
            }

            if (s.VertNormals is null)
            {
                errors.Add(
                    $"{s.VertNormalIndices.Name} has entries but "
                        + $"{BrushEntityLumps.Name(BspLumpType.Vertnormals)} is empty"
                );
            }
        }
        else if (s.VertNormals is not null)
        {
            errors.Add(
                $"{s.VertNormals.Name} has entries but {BrushEntityLumps.Name(BspLumpType.Vertnormalindices)} is empty"
            );
        }
    }

    private static void CheckCount<T, TParent>(List<string> errors, LumpArray<T>? lump, LumpArray<TParent> parent)
    {
        if (lump is not null && lump.Count != parent.Count)
            errors.Add($"{lump.Name} has {lump.Count} entries but {parent.Name} has {parent.Count}, they must match");
    }

    // Planes come in pairs facing opposite ways, with the type matching the normal
    private static void CheckPlanes(GeometrySnapshot s, Errors errors)
    {
        LumpArray<DPlane> planes = s.Planes;
        if (planes.Count % 2 != 0)
            errors.Add($"{planes.Name} has an odd number of planes ({planes.Count}), they must come in pairs");

        for (int i = 0; i + 1 < planes.Count; i += 2)
        {
            DPlane front = planes[i];
            DPlane back = planes[i + 1];

            if (back.Normal != -front.Normal || back.Dist != -front.Dist || back.Type != front.Type)
                errors.Add($"{planes.Name}[{i}] and [{i + 1}] aren't an opposite pair");

            if (front.Type != PlaneType(front.Normal))
                errors.Add($"{planes.Name}[{i}] has type {front.Type}, expected {PlaneType(front.Normal)}");
        }
    }

    /// <summary>0-2 for a normal along X/Y/Z, 3-5 for one mostly along X/Y/Z.</summary>
    public static int PlaneType(System.Numerics.Vector3 normal)
    {
        if (normal.X is 1 or -1)
            return 0;
        if (normal.Y is 1 or -1)
            return 1;
        if (normal.Z is 1 or -1)
            return 2;

        float x = Math.Abs(normal.X);
        float y = Math.Abs(normal.Y);
        float z = Math.Abs(normal.Z);
        if (x >= y && x >= z)
            return 3;
        return y >= z ? 4 : 5;
    }

    private static void CheckEdges(GeometrySnapshot s, Errors errors)
    {
        for (int i = 0; i < s.Edges.Count; i++)
        {
            DEdge edge = s.Edges[i];
            if (edge.V0 >= s.Vertexes.Count || edge.V1 >= s.Vertexes.Count)
                errors.Add($"{s.Edges.Name}[{i}] points past the end of {s.Vertexes.Name} ({s.Vertexes.Count})");
        }

        for (int i = 0; i < s.Surfedges.Count; i++)
        {
            int surfedge = s.Surfedges[i];
            if (surfedge == int.MinValue || Math.Abs(surfedge) >= s.Edges.Count)
                errors.Add(
                    $"{s.Surfedges.Name}[{i}] = {surfedge} points past the end of {s.Edges.Name} ({s.Edges.Count})"
                );
        }
    }

    private static void CheckFaces(GeometrySnapshot s, LumpArray<DFace> faces, int? texInfoCount, Errors errors)
    {
        int originalFaceCount = s.OriginalFaces?.Count ?? 0;

        for (int i = 0; i < faces.Count; i++)
        {
            DFace face = faces[i];
            string name = $"{faces.Name}[{i}]";

            if (face.PlaneNum >= s.Planes.Count)
                errors.Add($"{name}: plane {face.PlaneNum} points past the end of {s.Planes.Name}");
            if (face.Side != (face.PlaneNum & 1))
                errors.Add($"{name}: side {face.Side} doesn't match plane {face.PlaneNum}");
            if (face.NumEdges < 3)
                errors.Add($"{name} has {face.NumEdges} edges");
            if (face.FirstEdge < 0 || (long)face.FirstEdge + face.NumEdges > s.Surfedges.Count)
                errors.Add($"{name}: edges {face.FirstEdge}+{face.NumEdges} point past the end of {s.Surfedges.Name}");
            if (texInfoCount is not null && (face.TexInfo < 0 || face.TexInfo >= texInfoCount))
                errors.Add($"{name}: texinfo {face.TexInfo} out of range ({texInfoCount} texinfos)");
            if (face.OrigFace < -1 || face.OrigFace >= originalFaceCount)
                errors.Add($"{name}: original face {face.OrigFace} out of range ({originalFaceCount})");
        }
    }

    // HDR faces are the LDR faces with their own lighting
    private static void CheckHdrFaces(GeometrySnapshot s, LumpArray<DFace> hdr, Errors errors)
    {
        int count = Math.Min(hdr.Count, s.Faces.Count);
        for (int i = 0; i < count; i++)
        {
            DFace ldrFace = s.Faces[i];
            DFace hdrFace = hdr[i];
            if (
                hdrFace.PlaneNum != ldrFace.PlaneNum
                || hdrFace.FirstEdge != ldrFace.FirstEdge
                || hdrFace.NumEdges != ldrFace.NumEdges
                || hdrFace.TexInfo != ldrFace.TexInfo
            )
            {
                errors.Add($"{hdr.Name}[{i}] has different geometry from {s.Faces.Name}[{i}]");
            }
        }
    }

    private static void CheckFaceParallels(GeometrySnapshot s, Errors errors)
    {
        if (s.VertNormalIndices is not null && s.VertNormals is not null)
        {
            for (int i = 0; i < s.VertNormalIndices.Count; i++)
            {
                if (s.VertNormalIndices[i] >= s.VertNormals.Count)
                    errors.Add($"{s.VertNormalIndices.Name}[{i}] points past the end of {s.VertNormals.Name}");
            }
        }

        // With one brush, start is the brush index itself, or all bits set for none. More brushes are a range of
        // LUMP_FACEBRUSHES.
        if (s.FaceBrushList is not null)
        {
            uint none = s.Format.FaceBrushListVersion == 0 ? ushort.MaxValue : uint.MaxValue;
            for (int i = 0; i < s.FaceBrushList.Count; i++)
            {
                DFaceBrushList entry = s.FaceBrushList[i];
                if (entry.Count == 1 && entry.Start != none && entry.Start >= s.Brushes.Count)
                {
                    errors.Add(
                        $"{s.FaceBrushList.Name}[{i}]: brush {entry.Start} points past the end of {s.Brushes.Name}"
                    );
                }
                else if (entry.Count > 1 && s.FaceBrushes is { } faceBrushes)
                {
                    if ((long)entry.Start + entry.Count > faceBrushes.Count)
                    {
                        errors.Add(
                            $"{s.FaceBrushList.Name}[{i}]: brushes {entry.Start}+{entry.Count} run past the end of "
                                + faceBrushes.Name
                        );
                    }
                    else
                    {
                        for (uint k = entry.Start; k < entry.Start + entry.Count; k++)
                        {
                            if (faceBrushes[(int)k] >= s.Brushes.Count)
                                errors.Add($"{faceBrushes.Name}[{k}] points past the end of {s.Brushes.Name}");
                        }
                    }
                }
            }
        }
    }

    private static void CheckBrushes(GeometrySnapshot s, int texInfoCount, Errors errors)
    {
        for (int i = 0; i < s.Brushes.Count; i++)
        {
            DBrush brush = s.Brushes[i];
            if (
                brush.NumSides < 1
                || brush.FirstSide < 0
                || (long)brush.FirstSide + brush.NumSides > s.BrushSides.Count
            )
                errors.Add($"{s.Brushes.Name}[{i}]: sides {brush.FirstSide}+{brush.NumSides} out of range");
        }

        for (int i = 0; i < s.BrushSides.Count; i++)
        {
            DBrushSide side = s.BrushSides[i];
            if (side.PlaneNum >= s.Planes.Count)
                errors.Add($"{s.BrushSides.Name}[{i}]: plane {side.PlaneNum} points past the end of {s.Planes.Name}");
            if (side.TexInfo < -1 || side.TexInfo >= texInfoCount)
                errors.Add($"{s.BrushSides.Name}[{i}]: texinfo {side.TexInfo} out of range ({texInfoCount} texinfos)");
            if (side.Bevel > 1)
                errors.Add($"{s.BrushSides.Name}[{i}]: bevel is {side.Bevel}");
        }

        for (int i = 0; i < s.LeafBrushes.Count; i++)
        {
            if (s.LeafBrushes[i] >= s.Brushes.Count)
                errors.Add($"{s.LeafBrushes.Name}[{i}] points past the end of {s.Brushes.Name}");
        }
    }

    private static void CheckLeafs(GeometrySnapshot s, Errors errors)
    {
        for (int i = 0; i < s.Leafs.Count; i++)
        {
            DLeaf leaf = s.Leafs[i];
            if ((long)leaf.FirstLeafBrush + leaf.NumLeafBrushes > s.LeafBrushes.Count)
            {
                errors.Add(
                    $"{s.Leafs.Name}[{i}]: brushes {leaf.FirstLeafBrush}+{leaf.NumLeafBrushes} point past the end "
                        + $"of {s.LeafBrushes.Name}"
                );
            }
        }
    }

    // Each model's nodes form a tree of their own. Node faces lie inside the model's face range; for submodels they
    // cover it exactly (the world also has faces that aren't on any node).
    //
    // New faces must have their node's plane. Existing ones may not: when no brush side has the node's exact plane,
    // vbsp takes the closest side (FindPortalSide), and the face gets that side's plane.
    private static void CheckTrees(GeometrySnapshot s, int firstNewFace, Errors errors)
    {
        LumpArray<DNode> nodes = s.Nodes;
        bool[] visited = new bool[nodes.Count];
        bool[] onNode = new bool[s.Faces.Count];

        for (int m = 0; m < s.Models.Count; m++)
        {
            DModel model = s.Models[m];
            string name = $"{s.Models.Name}[{m}]";

            if (model.FirstFace < 0 || (long)model.FirstFace + model.NumFaces > s.Faces.Count)
                errors.Add($"{name}: faces {model.FirstFace}+{model.NumFaces} point past the end of {s.Faces.Name}");
            if (model.HeadNode < 0 || model.HeadNode >= nodes.Count)
            {
                errors.Add($"{name}: head node {model.HeadNode} must be a node");
                continue;
            }

            Stack<int> stack = new([model.HeadNode]);
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                if (visited[n])
                {
                    errors.Add($"{nodes.Name}[{n}] is reached twice (from {name})");
                    continue;
                }

                visited[n] = true;
                DNode node = nodes[n];
                string nodeName = $"{nodes.Name}[{n}]";

                if (node.PlaneNum < 0 || node.PlaneNum >= s.Planes.Count || node.PlaneNum % 2 != 0)
                    errors.Add($"{nodeName}: plane {node.PlaneNum} must be an even plane index");
                if (node.Mins.X > node.Maxs.X || node.Mins.Y > node.Maxs.Y || node.Mins.Z > node.Maxs.Z)
                    errors.Add($"{nodeName}: mins are above maxs");

                if (
                    node.FirstFace < model.FirstFace
                    || (long)node.FirstFace + node.NumFaces > model.FirstFace + (long)model.NumFaces
                    || (long)node.FirstFace + node.NumFaces > s.Faces.Count
                )
                {
                    errors.Add($"{nodeName}: faces {node.FirstFace}+{node.NumFaces} are outside {name}'s faces");
                }
                else
                {
                    for (uint f = node.FirstFace; f < node.FirstFace + node.NumFaces; f++)
                    {
                        if (onNode[f])
                            errors.Add($"{s.Faces.Name}[{f}] is on more than one node");
                        onNode[f] = true;

                        DFace face = s.Faces[(int)f];
                        if (f >= firstNewFace && (face.PlaneNum & ~1u) != node.PlaneNum)
                            errors.Add($"{s.Faces.Name}[{f}] is on {nodeName} but not on its plane");
                        if (face.OnNode != 1)
                            errors.Add($"{s.Faces.Name}[{f}] is on {nodeName} but isn't marked as on a node");
                    }
                }

                foreach (int child in (int[])[node.Child0, node.Child1])
                {
                    if (child >= 0 && child < nodes.Count)
                        stack.Push(child);
                    else if (child >= nodes.Count || -(child + 1) >= s.Leafs.Count)
                        errors.Add($"{nodeName}: child {child} out of range");
                }
            }

            if (m == 0 || model.FirstFace < 0 || (long)model.FirstFace + model.NumFaces > s.Faces.Count)
                continue;

            for (int f = model.FirstFace; f < model.FirstFace + model.NumFaces; f++)
            {
                if (!onNode[f])
                    errors.Add($"{s.Faces.Name}[{f}] belongs to {name} but isn't on any of its nodes");
            }
        }
    }

    private sealed class Errors
    {
        private int _dropped;

        public List<string> List { get; } = [];

        public void Add(string error)
        {
            if (List.Count < MaxErrors)
                List.Add(error);
            else
                _dropped++;
        }

        public List<string> Result()
        {
            if (List.Count > MaxErrors)
            {
                _dropped += List.Count - MaxErrors;
                List.RemoveRange(MaxErrors, List.Count - MaxErrors);
            }

            if (_dropped > 0)
                List.Add($"... and {_dropped} more");

            return List;
        }
    }
}
