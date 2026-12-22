namespace Lumper.Lib.BrushEntities.Bsp;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// Adds brush entities to a map: their brushes, a BSP tree and faces per entity as a new model, and the entity
/// itself, the way vbsp would compile them.
///
/// Everything is staged on copies of the map's lumps first and checked with <see cref="BspIntegrityChecker"/>.
/// Only then are the copies swapped in and the texdata, texinfos and entities appended. Any failure before that
/// leaves the map as it was.
/// </summary>
public static class BrushEntityWriter
{
    private const int ContentsSolid = 0x1;
    private const int LeafFlagsSky = 0x1;

    // Vertices this close to a whole number become it, and vertices this close to each other are one
    private const float IntegralEpsilon = 0.01f;
    private const float PointEpsilon = 0.1f;

    /// <summary>Add brush entities to a map.</summary>
    /// <param name="bsp">The map</param>
    /// <param name="entities">The entities, added in order</param>
    /// <param name="dryRun">Stage and check everything, but leave the map unchanged</param>
    /// <param name="entityStaged">Called after each entity is staged or skipped, for progress</param>
    /// <exception cref="UnsupportedBspFormatException">The map's format isn't supported</exception>
    /// <exception cref="BspPreconditionException">The map's lumps are inconsistent</exception>
    /// <exception cref="BrushBuildException">An entity's solid isn't a valid convex brush</exception>
    /// <exception cref="BrushEntityWriteException">The result would break a limit or fail the integrity check</exception>
    public static BrushEntityWriteResult Write(
        BspFile bsp,
        IReadOnlyList<ExportEntity> entities,
        bool dryRun = false,
        Action? entityStaged = null
    )
    {
        var snapshot = GeometrySnapshot.Load(bsp);
        EntityLump entityLump =
            bsp.GetLump<EntityLump>() ?? throw new BrushEntityWriteException(["The map has no entity lump"]);
        var stage = new Stage(bsp, snapshot);

        List<string> warnings = [];
        List<(ExportEntity Entity, BrushEntityGeometry Geometry, SubmodelTree Tree, int Model)> built = [];
        foreach (ExportEntity entity in entities)
        {
            if (entity.Solids.Count == 0)
            {
                warnings.Add($"{entity.Describe()} has no solids, so it's a point entity; skipped");
                entityStaged?.Invoke();
                continue;
            }

            BrushEntityGeometry geometry = BrushBuilder.Build(entity, snapshot.Format.MaxCoord, stage.Planes.Index);
            SubmodelTree tree = stage.AddModel(geometry, out int model);
            built.Add((entity, geometry, tree, model));
            entityStaged?.Invoke();
        }

        // Sides without a face take an existing texinfo where they can, so they go after every face
        foreach ((_, BrushEntityGeometry geometry, SubmodelTree tree, _) in built)
            stage.AddBrushes(geometry, tree);

        stage.Finish();

        List<Entity> newEntities = [];
        char separator = OutputSeparator(entityLump, snapshot.Format.BspVersion);
        int hammerId = MaxHammerId(entityLump);
        foreach ((ExportEntity entity, BrushEntityGeometry geometry, _, int model) in built)
            newEntities.Add(MakeEntity(entity, geometry, model, ++hammerId, separator, entityLump.Version));

        var result = new BrushEntityWriteResult
        {
            Entities =
            [
                .. built.Select(b => new WrittenBrushEntity(
                    b.Entity,
                    b.Model,
                    b.Geometry.Brushes.Count,
                    b.Geometry.Brushes.Sum(br => br.Sides.Count),
                    b.Tree.Nodes.Count,
                    b.Tree.Leaves.Count,
                    b.Tree.Nodes.Sum(n => n.Faces.Count)
                )),
            ],
            Warnings = warnings,
            NewPlanes = stage.Planes.NewCount,
            NewTexInfos = stage.Textures.NewTexInfos.Count,
            NewTexData = stage.Textures.NewTexData.Count,
            Committed = !dryRun,
        };

        if (dryRun)
            return result;

        stage.Commit();
        foreach (Entity entity in newEntities)
            _ = entityLump.Data.Add(entity);

        return result;
    }

    // vbsp's vertex snapping: close to a whole number means that number (rounding half up, then towards zero)
    private static float SnapIntegral(double value)
    {
        float v = (float)value;
        int whole = (int)(v + 0.5f);
        return Math.Abs(v - whole) < IntegralEpsilon ? whole : v;
    }

    // The separator most of the map's outputs use; without any, ESC on maps new enough to use it
    private static char OutputSeparator(EntityLump lump, int bspVersion)
    {
        Dictionary<char, int> counts = [];
        foreach (Entity entity in lump.Data)
        {
            foreach (Entity.EntityProperty property in entity.Properties)
            {
                if (property is Entity.EntityProperty<EntityIo> io)
                    counts[io.Value.Separator] = counts.GetValueOrDefault(io.Value.Separator) + 1;
            }
        }

        if (counts.Count > 0)
            return counts.MaxBy(c => c.Value).Key;

        return lump.Version == 1 || bspVersion >= 21 ? ExportOutput.Esc : ',';
    }

    private static int MaxHammerId(EntityLump lump)
    {
        int max = 0;
        foreach (Entity entity in lump.Data)
        {
            foreach (Entity.EntityProperty property in entity.Properties)
            {
                if (
                    property.Key.Equals("hammerid", StringComparison.OrdinalIgnoreCase)
                    && int.TryParse(
                        property.ValueString,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out int id
                    )
                )
                {
                    max = Math.Max(max, id);
                }
            }
        }

        return max;
    }

    private static Entity MakeEntity(
        ExportEntity entity,
        BrushEntityGeometry geometry,
        int model,
        int hammerId,
        char separator,
        int entityLumpVersion
    )
    {
        List<KeyValuePair<string, string>> keyValues = [new("model", $"*{model}")];

        // A parsed export has the classname among its keyvalues; one built in code may not
        if (entity.Get("classname") is null)
            keyValues.Add(new("classname", entity.ClassName));
        keyValues.AddRange(entity.KeyValues);
        keyValues.Add(new("origin", FormatOrigin(geometry.Origin)));
        keyValues.Add(new("hammerid", hammerId.ToString(CultureInfo.InvariantCulture)));
        keyValues.Add(new(ExportEntity.TriggerMakerIdKey, entity.TriggerMakerId));
        foreach (ExportOutput output in entity.Outputs)
            keyValues.Add(new(output.Name, output.Format(separator)));

        return new Entity(keyValues) { EntityLumpVersion = entityLumpVersion };
    }

    // As Hammer writes it: %g for each coordinate
    private static string FormatOrigin(Vec3d origin)
    {
        static string Format(double value) => (value == 0 ? 0 : value).ToString("G6", CultureInfo.InvariantCulture);

        return $"{Format(origin.X)} {Format(origin.Y)} {Format(origin.Z)}";
    }

    /// <summary>The map's lumps being appended to, and the tables that go with them.</summary>
    private sealed class Stage
    {
        private readonly BspFile _bsp;
        private readonly GeometrySnapshot _s;
        private readonly BspLimits _limits;

        // Lump sizes when loaded, to tell which lumps changed
        private readonly Dictionary<BspLumpType, int> _loadedLengths = [];

        // Vertices added, by whole-unit cell; edges added, by their vertices, that a face could still share
        private readonly Dictionary<(int, int, int), List<int>> _vertexCells = [];
        private readonly Dictionary<(uint, uint), (int Edge, int Contents)> _openEdges = [];
        private readonly Dictionary<Vector3, int> _normals = [];
        private readonly int _firstNewFace;
        private int _nextBrush;

        public Stage(BspFile bsp, GeometrySnapshot snapshot)
        {
            _bsp = bsp;
            _s = snapshot;
            _limits = snapshot.Format.Limits;
            Planes = new PlaneTable(snapshot);
            Textures = new TextureTable(bsp, _limits);
            _firstNewFace = snapshot.Faces.Count;
            _nextBrush = snapshot.Brushes.Count;

            foreach ((BspLumpType type, int length) in Lumps())
                _loadedLengths[type] = length;

            if (snapshot.VertNormals is { } normals)
            {
                for (int i = 0; i < normals.Count; i++)
                    _ = _normals.TryAdd(normals[i], i);
            }

            // Edge 0 can't be used: a surfedge of -0 can't say which way the edge runs
            if (snapshot.Edges.Count == 0)
                _ = snapshot.Edges.Add(default);
        }

        public PlaneTable Planes { get; }

        public TextureTable Textures { get; }

        /// <summary>Stage an entity's tree, faces and model; its brushes come later.</summary>
        public SubmodelTree AddModel(BrushEntityGeometry geometry, out int model)
        {
            int firstBrush = _nextBrush;
            _nextBrush += geometry.Brushes.Count;

            // Faces only merge when their texinfos are equal, so the tree needs the sides' mappings to compare.
            // Number them here; the real texinfos come once it's known which sides make faces.
            Dictionary<string, int> mappings = [];
            List<TreeBrush> treeBrushes = [];
            foreach (ConvexBrush brush in geometry.Brushes)
            {
                List<TreeSide> sides = [];
                foreach (ConvexBrushSide side in brush.Sides)
                {
                    if (side.Side is not { } exportSide)
                    {
                        sides.Add(default);
                        continue;
                    }

                    SurfaceFlag flags = Textures.FlagsFor(exportSide);
                    string key = MappingKey(exportSide, WorldPlane(side, geometry.Origin), geometry.Origin, flags);
                    if (!mappings.TryGetValue(key, out int mapping))
                    {
                        mapping = mappings.Count;
                        mappings[key] = mapping;
                    }

                    sides.Add(
                        new TreeSide(mapping, flags.HasFlag(SurfaceFlag.Trans), flags.HasFlag(SurfaceFlag.Nodraw))
                    );
                }

                treeBrushes.Add(new TreeBrush(brush, Textures.ContentsFor(brush.Solid), sides));
            }

            SubmodelTree tree = SubmodelTreeBuilder.Build(treeBrushes, Planes.Index, _s.Format.MaxCoord);
            if (tree.Root is null)
                throw new BrushEntityWriteException([$"{geometry.Entity.Describe()}: its tree has no nodes"]);

            int firstNode = _s.Nodes.Count;
            int firstLeaf = _s.Leafs.Count;
            int firstFace = _s.Faces.Count;
            Dictionary<TreeNode, int> nodeIndices = [];
            for (int i = 0; i < tree.Nodes.Count; i++)
                nodeIndices[tree.Nodes[i]] = firstNode + i;
            Dictionary<TreeLeaf, int> leafIndices = [];
            for (int i = 0; i < tree.Leaves.Count; i++)
                leafIndices[tree.Leaves[i]] = firstLeaf + i;

            int Child(TreeElement element) =>
                element is TreeNode node ? nodeIndices[node] : -(leafIndices[(TreeLeaf)element] + 1);

            // Nodes and their faces in the tree's order, so every node's faces and the model's are one range
            foreach (TreeNode node in tree.Nodes)
            {
                int nodeFirstFace = _s.Faces.Count;
                foreach (TreeFace face in node.Faces)
                    AddFace(face, geometry, firstBrush);

                (Vector3 mins, Vector3 maxs) = Bounds(node, _s.Format.NodeVersion == 0);
                _ = _s.Nodes.Add(
                    new DNode
                    {
                        PlaneNum = node.PlaneNum,
                        Child0 = Child(node.Front),
                        Child1 = Child(node.Back),
                        Mins = mins,
                        Maxs = maxs,
                        FirstFace = (uint)nodeFirstFace,
                        NumFaces = (uint)node.Faces.Count,
                        Area = 0,
                    }
                );
            }

            foreach (TreeLeaf leaf in tree.Leaves)
                AddLeaf(leaf, firstBrush);

            model = _s.Models.Count;
            _ = _s.Models.Add(
                new DModel(
                    geometry.Mins.ToVector3(),
                    geometry.Maxs.ToVector3(),
                    Vector3.Zero,
                    firstNode,
                    firstFace,
                    _s.Faces.Count - firstFace
                )
            );

            return tree;
        }

        /// <summary>Stage an entity's brushes and sides, after every entity's faces.</summary>
        public void AddBrushes(BrushEntityGeometry geometry, SubmodelTree tree)
        {
            HashSet<ConvexBrushSide> withFaces = [.. tree.Nodes.SelectMany(n => n.Faces).Select(f => f.Side)];
            foreach (ConvexBrush brush in geometry.Brushes)
            {
                int firstSide = _s.BrushSides.Count;
                foreach (ConvexBrushSide side in brush.Sides)
                {
                    int texInfo = side.Side switch
                    {
                        // Bevels have no material
                        null => 0,
                        { } exportSide when withFaces.Contains(side) => Textures.TexInfoFor(
                            exportSide,
                            WorldPlane(side, geometry.Origin),
                            geometry.Origin
                        ),
                        { } exportSide => Textures.TexInfoForSideWithoutFace(
                            exportSide,
                            WorldPlane(side, geometry.Origin),
                            geometry.Origin
                        ),
                    };

                    _ = _s.BrushSides.Add(
                        new DBrushSide(
                            (uint)Planes.Find(side.Plane),
                            texInfo,
                            0,
                            side.IsBevel ? (byte)1 : (byte)0,
                            side.Thin ? (byte)1 : (byte)0
                        )
                    );
                }

                _ = _s.Brushes.Add(
                    new DBrush(firstSide, _s.BrushSides.Count - firstSide, Textures.ContentsFor(brush.Solid))
                );
            }
        }

        /// <summary>Append the new planes, then check limits and integrity.</summary>
        public void Finish()
        {
            Planes.CheckLimit();
            foreach (DPlane plane in Planes.NewRecords())
                _ = _s.Planes.Add(plane);

            List<string> errors = [];
            CheckLimit(errors, _s.Planes.Count, _limits.Planes, _s.Planes.Name);
            CheckLimit(errors, _s.Vertexes.Count, _limits.Vertexes, _s.Vertexes.Name);
            CheckLimit(errors, _s.Edges.Count, _limits.Edges, _s.Edges.Name);
            CheckLimit(errors, _s.Surfedges.Count, _limits.Surfedges, _s.Surfedges.Name);
            CheckLimit(errors, _s.Faces.Count, _limits.Faces, _s.Faces.Name);
            CheckLimit(errors, _s.Nodes.Count, _limits.Nodes, _s.Nodes.Name);
            CheckLimit(errors, _s.Leafs.Count, _limits.Leafs, _s.Leafs.Name);
            CheckLimit(errors, _s.LeafBrushes.Count, _limits.LeafBrushes, _s.LeafBrushes.Name);
            CheckLimit(errors, _s.Brushes.Count, _limits.Brushes, _s.Brushes.Name);
            CheckLimit(errors, _s.BrushSides.Count, _limits.BrushSides, _s.BrushSides.Name);
            CheckLimit(errors, _s.Models.Count, _limits.Models, _s.Models.Name);
            if (_s.VertNormals is { } normals)
                CheckLimit(errors, normals.Count, _limits.VertNormals, normals.Name);
            if (_s.VertNormalIndices is { } normalIndices)
                CheckLimit(errors, normalIndices.Count, _limits.VertNormalIndices, normalIndices.Name);
            if (errors.Count > 0)
                throw new BrushEntityWriteException(errors);

            int texInfoCount = Textures.FirstNewTexInfo + Textures.NewTexInfos.Count;
            IReadOnlyList<string> problems = BspIntegrityChecker.Check(_s, texInfoCount, _firstNewFace);
            if (problems.Count > 0)
                throw new BrushEntityWriteException(problems);
        }

        /// <summary>Swap the staged lumps into the map, and append the texdata and texinfos.</summary>
        public void Commit()
        {
            List<(BspLumpType Type, byte[] Data)> changed =
            [
                .. Lumps().Where(l => l.Length != _loadedLengths[l.Type]).Select(l => (l.Type, Data(l.Type))),
            ];

            // Making a lump editable doesn't change its contents, so a failure here leaves the map as it was
            List<RawLump<BspLumpType>> lumps = [.. changed.Select(c => _bsp.MaterializeLump(c.Type))];
            for (int i = 0; i < changed.Count; i++)
                lumps[i].Data = changed[i].Data;

            Textures.AppendTo(_bsp);
        }

        private static void CheckLimit(List<string> errors, int count, int limit, string name)
        {
            if (count > limit)
                errors.Add($"{name} would have {count} entries, more than the {limit} the map's format allows");
        }

        private static PlaneD WorldPlane(ConvexBrushSide side, Vec3d origin)
        {
            return new PlaneD(side.Plane.Normal, side.Plane.Dist + Vec3d.Dot(side.Plane.Normal, origin));
        }

        private static string MappingKey(ExportSide side, PlaneD worldPlane, Vec3d origin, SurfaceFlag flags)
        {
            TexInfo mapping = TextureTable.Mapping(side, worldPlane, origin);
            IEnumerable<int> bits = mapping
                .TextureVectors.Cast<float>()
                .Concat(mapping.LightmapVectors.Cast<float>())
                .Select(BitConverter.SingleToInt32Bits);
            return $"{side.Material.ToUpperInvariant()}|{(int)flags}|{string.Join(",", bits)}";
        }

        // Node bounds are shorts in v0, which vbsp fills by casting, truncating towards zero
        private static (Vector3 Mins, Vector3 Maxs) Bounds(TreeElement element, bool shorts)
        {
            var mins = element.Mins.ToVector3();
            var maxs = element.Maxs.ToVector3();
            if (!shorts)
                return (mins, maxs);

            static Vector3 Truncate(Vector3 v) => new(MathF.Truncate(v.X), MathF.Truncate(v.Y), MathF.Truncate(v.Z));

            return (Truncate(mins), Truncate(maxs));
        }

        private void AddLeaf(TreeLeaf leaf, int firstBrush)
        {
            // Leaf faces are left out: a submodel's faces are all on its nodes, and only world leaves are walked
            // for their faces
            int firstLeafBrush = _s.LeafBrushes.Count;
            foreach (int brush in leaf.Brushes)
                _ = _s.LeafBrushes.Add((uint)(firstBrush + brush));

            (Vector3 mins, Vector3 maxs) = Bounds(leaf, _s.Format.LeafVersion < 2);
            _ = _s.Leafs.Add(
                new DLeaf
                {
                    Contents = leaf.Contents,
                    Cluster = -1,
                    Area = 0,
                    Flags = (leaf.Contents & ContentsSolid) != 0 ? 0 : LeafFlagsSky,
                    Mins = mins,
                    Maxs = maxs,
                    FirstLeafFace = 0,
                    NumLeafFaces = 0,
                    FirstLeafBrush = (uint)firstLeafBrush,
                    NumLeafBrushes = (uint)leaf.Brushes.Count,
                    LeafWaterDataId = -1,
                }
            );

            // No ambient light samples: the engine finds lighting through world leaves only
            _ = _s.LeafAmbientIndex?.Add(new DLeafAmbientIndex(0, 0));
            _ = _s.LeafAmbientIndexHdr?.Add(new DLeafAmbientIndex(0, 0));
            _ = _s.LeafMinDistToWater?.Add(ushort.MaxValue);
        }

        private void AddFace(TreeFace treeFace, BrushEntityGeometry geometry, int firstBrush)
        {
            ExportSide side = treeFace.Side.Side!;
            int texInfo = Textures.TexInfoFor(side, WorldPlane(treeFace.Side, geometry.Origin), geometry.Origin);

            int firstEdge = _s.Surfedges.Count;
            int[] vertices = [.. treeFace.Winding.Points.Select(Vertex)];
            for (int i = 0; i < vertices.Length; i++)
                _ = _s.Surfedges.Add(
                    Edge((uint)vertices[i], (uint)vertices[(i + 1) % vertices.Length], treeFace.Contents)
                );

            var face = new DFace
            {
                PlaneNum = (uint)treeFace.PlaneNum,
                Side = (byte)(treeFace.PlaneNum & 1),
                OnNode = 1,
                FirstEdge = firstEdge,
                NumEdges = vertices.Length,
                TexInfo = texInfo,
                DispInfo = -1,
                SurfaceFogVolumeId = -1,
                Styles = DFace.NoStyles,
                LightOfs = -1,
                Area = (float)treeFace.Winding.Area(),
                OrigFace = -1,
                DynamicShadowsEnabled = true,
            };

            // Original faces are for tools; vbsp points each face at a copy of itself there
            if (_s.OriginalFaces is { } originalFaces)
                face.OrigFace = originalFaces.Add(face);

            _ = _s.Faces.Add(face);
            _ = _s.FacesHdr?.Add(face);

            if (_s.VertNormalIndices is { } normalIndices)
            {
                int normal = Normal(Planes.Index[treeFace.PlaneNum].Normal.ToVector3());
                for (int i = 0; i < vertices.Length; i++)
                    _ = normalIndices.Add((uint)normal);
            }

            if (_s.FaceBrushList is { } faceBrushList)
            {
                if (treeFace.Brushes.Count == 1)
                {
                    _ = faceBrushList.Add(new DFaceBrushList(1, (uint)(firstBrush + treeFace.Brushes[0])));
                }
                else
                {
                    _ = faceBrushList.Add(
                        new DFaceBrushList((uint)treeFace.Brushes.Count, (uint)_s.FaceBrushes!.Count)
                    );
                    foreach (int brush in treeFace.Brushes)
                        _ = _s.FaceBrushes.Add((uint)(firstBrush + brush));
                }
            }

            // Hammer's side id, cut to the lump's element size
            if (_s.FaceIds is { } faceIds)
            {
                uint mask = _s.Format.FaceIdSize >= 4 ? uint.MaxValue : (1u << (8 * _s.Format.FaceIdSize)) - 1;
                _ = faceIds.Add((uint)(side.Id ?? 0) & mask);
            }

            _ = _s.FaceMacroTextureInfo?.Add(-1);
        }

        private int Vertex(Vec3d point)
        {
            var v = new Vector3(SnapIntegral(point.X), SnapIntegral(point.Y), SnapIntegral(point.Z));
            var cell = ((int)MathF.Floor(v.X), (int)MathF.Floor(v.Y), (int)MathF.Floor(v.Z));

            // A match within the epsilon is at most one cell away
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    for (int z = -1; z <= 1; z++)
                    {
                        if (
                            !_vertexCells.TryGetValue(
                                (cell.Item1 + x, cell.Item2 + y, cell.Item3 + z),
                                out List<int>? found
                            )
                        )
                            continue;

                        foreach (int i in found)
                        {
                            Vector3 p = _s.Vertexes[i];
                            if (
                                MathF.Abs(p.X - v.X) < PointEpsilon
                                && MathF.Abs(p.Y - v.Y) < PointEpsilon
                                && MathF.Abs(p.Z - v.Z) < PointEpsilon
                            )
                            {
                                return i;
                            }
                        }
                    }
                }
            }

            int index = _s.Vertexes.Add(v);
            if (!_vertexCells.TryGetValue(cell, out List<int>? indices))
            {
                indices = [];
                _vertexCells[cell] = indices;
            }

            indices.Add(index);
            return index;
        }

        // A face shares an edge with the face that ran it the other way, if both have the same contents
        private int Edge(uint from, uint to, int contents)
        {
            if (_openEdges.TryGetValue((to, from), out (int Edge, int Contents) open) && open.Contents == contents)
            {
                _ = _openEdges.Remove((to, from));
                return -open.Edge;
            }

            int edge = _s.Edges.Add(new DEdge(from, to));
            _ = _openEdges.TryAdd((from, to), (edge, contents));
            return edge;
        }

        private int Normal(Vector3 normal)
        {
            if (_normals.TryGetValue(normal, out int index))
                return index;

            index = _s.VertNormals!.Add(normal);
            _normals[normal] = index;
            return index;
        }

        private byte[] Data(BspLumpType type)
        {
            return Array(type)!.ToArray();
        }

        private IEnumerable<(BspLumpType Type, int Length)> Lumps()
        {
            foreach (BspLumpType type in Types)
            {
                if (Array(type) is { } array)
                    yield return (type, array.ByteLength);
            }
        }

        private static readonly BspLumpType[] Types =
        [
            BspLumpType.Planes,
            BspLumpType.Vertexes,
            BspLumpType.Edges,
            BspLumpType.Surfedges,
            BspLumpType.Faces,
            BspLumpType.FacesHdr,
            BspLumpType.Originalfaces,
            BspLumpType.Nodes,
            BspLumpType.Leafs,
            BspLumpType.Leafbrushes,
            BspLumpType.Brushes,
            BspLumpType.Brushsides,
            BspLumpType.Models,
            BspLumpType.Vertnormals,
            BspLumpType.Vertnormalindices,
            BrushEntityLumps.FaceBrushList,
            BrushEntityLumps.FaceBrushes,
            BspLumpType.Faceids,
            BspLumpType.FaceMacroTextureInfo,
            BspLumpType.LeafAmbientIndex,
            BspLumpType.LeafAmbientIndexHdr,
            BspLumpType.Leafmindisttowater,
        ];

        private ILumpBytes? Array(BspLumpType type)
        {
            return type switch
            {
                BspLumpType.Planes => Wrap(_s.Planes),
                BspLumpType.Vertexes => Wrap(_s.Vertexes),
                BspLumpType.Edges => Wrap(_s.Edges),
                BspLumpType.Surfedges => Wrap(_s.Surfedges),
                BspLumpType.Faces => Wrap(_s.Faces),
                BspLumpType.FacesHdr => Wrap(_s.FacesHdr),
                BspLumpType.Originalfaces => Wrap(_s.OriginalFaces),
                BspLumpType.Nodes => Wrap(_s.Nodes),
                BspLumpType.Leafs => Wrap(_s.Leafs),
                BspLumpType.Leafbrushes => Wrap(_s.LeafBrushes),
                BspLumpType.Brushes => Wrap(_s.Brushes),
                BspLumpType.Brushsides => Wrap(_s.BrushSides),
                BspLumpType.Models => Wrap(_s.Models),
                BspLumpType.Vertnormals => Wrap(_s.VertNormals),
                BspLumpType.Vertnormalindices => Wrap(_s.VertNormalIndices),
                BrushEntityLumps.FaceBrushList => Wrap(_s.FaceBrushList),
                BrushEntityLumps.FaceBrushes => Wrap(_s.FaceBrushes),
                BspLumpType.Faceids => Wrap(_s.FaceIds),
                BspLumpType.FaceMacroTextureInfo => Wrap(_s.FaceMacroTextureInfo),
                BspLumpType.LeafAmbientIndex => Wrap(_s.LeafAmbientIndex),
                BspLumpType.LeafAmbientIndexHdr => Wrap(_s.LeafAmbientIndexHdr),
                BspLumpType.Leafmindisttowater => Wrap(_s.LeafMinDistToWater),
                _ => null,
            };
        }

        private static LumpBytes<T>? Wrap<T>(LumpArray<T>? array)
        {
            return array is null ? null : new LumpBytes<T>(array);
        }

        private interface ILumpBytes
        {
            public int ByteLength { get; }

            public byte[] ToArray();
        }

        private sealed class LumpBytes<T>(LumpArray<T> array) : ILumpBytes
        {
            public int ByteLength => array.ByteLength;

            public byte[] ToArray()
            {
                return array.ToArray();
            }
        }
    }
}

/// <summary>What <see cref="BrushEntityWriter.Write"/> added, or would add on a dry run.</summary>
public sealed class BrushEntityWriteResult
{
    public required IReadOnlyList<WrittenBrushEntity> Entities { get; init; }

    /// <summary>Entities skipped and other things worth telling the user.</summary>
    public required IReadOnlyList<string> Warnings { get; init; }

    public required int NewPlanes { get; init; }

    public required int NewTexInfos { get; init; }

    public required int NewTexData { get; init; }

    /// <summary>Whether the map was changed; false on a dry run.</summary>
    public required bool Committed { get; init; }
}

/// <param name="Model">The entity's model number, as in <c>"model" "*N"</c></param>
/// <param name="Sides">Brush sides, bevels included</param>
public sealed record WrittenBrushEntity(
    ExportEntity Entity,
    int Model,
    int Brushes,
    int Sides,
    int Nodes,
    int Leaves,
    int Faces
);

/// <summary>Adding the brush entities would break a limit of the map's format, or the map's integrity.</summary>
public sealed class BrushEntityWriteException(IReadOnlyList<string> errors)
    : Exception("Can't add the brush entities: " + string.Join("; ", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
