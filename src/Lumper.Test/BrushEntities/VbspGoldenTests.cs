namespace Lumper.Test.BrushEntities;

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// The test triggers added to each map without them, saved and loaded again, against the same map compiled by vbsp
/// with them. Indices differ, so everything is compared by the values they refer to, one test per kind of data.
///
/// Differences that are fine are listed next to the check that allows them.
/// </summary>
[TestFixture]
public partial class VbspGoldenTests
{
    // Bounds and polygons of brushes that aren't axis-aligned go through different float math
    private const float BoundsTolerance = 0.05f;
    private const double PolygonTolerance = 0.01;
    private const float DistTolerance = 0.01f;
    private const float NormalTolerance = 0.00001f;

    private static readonly Dictionary<string, MapPair> Pairs = [];

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [OneTimeTearDown]
    public void DisposeMaps()
    {
        foreach (MapPair pair in Pairs.Values)
        {
            pair.Ours.Bsp.Dispose();
            pair.Vbsp.Bsp.Dispose();
        }

        Pairs.Clear();
    }

    /// <summary>
    /// Keyvalues and outputs in any order, keeping duplicates. <c>model</c> numbers the model, <c>hammerid</c> is
    /// newly assigned and only ours have a Trigger Maker id.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void EntitiesMatch(TriggerMakerMap map)
    {
        List<string> problems = [];
        foreach (Trigger t in Pair(map).Triggers)
        {
            List<string> ours = KeyValues(t.OurEntity);
            List<string> vbsp = KeyValues(t.VbspEntity);
            foreach (string kv in Except(ours, vbsp))
                problems.Add($"{t.Name}: only ours has {kv}");
            foreach (string kv in Except(vbsp, ours))
                problems.Add($"{t.Name}: only vbsp's has {kv}");
        }

        Assert.That(problems, Is.Empty);
    }

    [TestCaseSource(nameof(Maps))]
    public void ModelsMatch(TriggerMakerMap map)
    {
        MapPair pair = Pair(map);
        List<string> problems = [];
        foreach (Trigger t in pair.Triggers)
        {
            DModel ours = pair.Ours.Snapshot.Models[t.OurModel];
            DModel vbsp = pair.Vbsp.Snapshot.Models[t.VbspModel];
            Compare(problems, $"{t.Name} mins", ours.Mins, vbsp.Mins, t.Axial ? 0 : BoundsTolerance);
            Compare(problems, $"{t.Name} maxs", ours.Maxs, vbsp.Maxs, t.Axial ? 0 : BoundsTolerance);
            Compare(problems, $"{t.Name} origin", ours.Origin, vbsp.Origin);
            Compare(problems, $"{t.Name} faces", ours.NumFaces, vbsp.NumFaces);
        }

        Assert.That(problems, Is.Empty);
    }

    /// <summary>
    /// Brush contents, and the plane and texinfo of every side from the VMF. Bevels are left to the collision tests,
    /// as are the axial sides vbsp adds to some brushes without marking them as bevels.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void BrushesMatch(TriggerMakerMap map)
    {
        MapPair pair = Pair(map);
        List<string> problems = [];
        int sideCount = 0;
        int extra = 0;
        foreach (Trigger t in pair.Triggers)
        {
            List<uint> ourBrushes = VbspTrees.Brushes(pair.Ours.Snapshot, t.OurModel);
            List<uint> vbspBrushes = VbspTrees.Brushes(pair.Vbsp.Snapshot, t.VbspModel);
            Compare(problems, $"{t.Name} brushes", ourBrushes.Count, vbspBrushes.Count);
            foreach ((uint o, uint v, int b) in ourBrushes.Zip(vbspBrushes, Enumerable.Range(0, ourBrushes.Count)))
            {
                string where = $"{t.Name} brush {b}";
                DBrush ourBrush = pair.Ours.Snapshot.Brushes[(int)o];
                DBrush vbspBrush = pair.Vbsp.Snapshot.Brushes[(int)v];
                Compare(problems, $"{where} contents", ourBrush.Contents, vbspBrush.Contents);

                List<DBrushSide> vbspSides = Sides(pair.Vbsp.Snapshot, vbspBrush);
                foreach (DBrushSide side in Sides(pair.Ours.Snapshot, ourBrush))
                {
                    sideCount++;
                    DPlane plane = pair.Ours.Snapshot.Planes[(int)side.PlaneNum];
                    int match = vbspSides.FindIndex(s => SamePlane(plane, pair.Vbsp.Snapshot.Planes[(int)s.PlaneNum]));
                    if (match < 0)
                    {
                        problems.Add($"{where}: vbsp has no side on {plane}");
                        continue;
                    }

                    DBrushSide vbspSide = vbspSides[match];
                    vbspSides.RemoveAt(match);
                    CompareTexInfo(problems, $"{where} side {plane.Normal}", pair, side.TexInfo, vbspSide.TexInfo);
                    Compare(problems, $"{where} side {plane.Normal} dispinfo", side.DispInfo, vbspSide.DispInfo);

                    // vbsp marks two sides of the pyramid thin in v25, though none of their edges are short
                    if (t.Axial || side.Thin != 0)
                        Compare(problems, $"{where} side {plane.Normal} thin", side.Thin, vbspSide.Thin);
                }

                extra += vbspSides.Count;
                foreach (DPlane plane in vbspSides.Select(s => pair.Vbsp.Snapshot.Planes[(int)s.PlaneNum]))
                {
                    if (!IsNearlyAxial(plane.Normal))
                        problems.Add($"{where}: only vbsp's has a side on {plane}");
                }
            }
        }

        TestContext.Out.WriteLine($"{map.Game}: {sideCount} sides compared, vbsp has {extra} extra axial sides");
        Assert.That(problems, Is.Empty);
    }

    /// <summary>The same nodes in the same places, splitting on the same planes.</summary>
    [TestCaseSource(nameof(Maps))]
    public void NodesMatch(TriggerMakerMap map)
    {
        MapPair pair = Pair(map);
        List<string> problems = [];
        int count = 0;
        foreach (Trigger t in pair.Triggers)
        {
            WalkTrees(
                pair,
                t,
                problems,
                (where, ours, vbsp) =>
                {
                    count++;
                    DPlane ourPlane = pair.Ours.Snapshot.Planes[ours.PlaneNum];
                    DPlane vbspPlane = pair.Vbsp.Snapshot.Planes[vbsp.PlaneNum];
                    if (!SamePlane(ourPlane, vbspPlane))
                        problems.Add($"{where}: plane {ourPlane}, vbsp's is {vbspPlane}");

                    Compare(problems, $"{where} plane type", ourPlane.Type, vbspPlane.Type);
                    Compare(problems, $"{where} plane parity", ours.PlaneNum % 2, vbsp.PlaneNum % 2);
                    CompareTreeBounds(problems, where, pair, t, ours.Mins, ours.Maxs, vbsp.Mins, vbsp.Maxs);
                    Compare(problems, $"{where} area", ours.Area, vbsp.Area);
                    Compare(problems, $"{where} faces", ours.NumFaces, vbsp.NumFaces);
                },
                (_, _, _) => { }
            );
        }

        TestContext.Out.WriteLine($"{map.Game}: {count} nodes compared");
        Assert.That(problems, Is.Empty);
    }

    /// <summary>
    /// The same leaves, holding the same brushes. Leaf faces only matter for drawing the world, so ours have none.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void LeavesMatch(TriggerMakerMap map)
    {
        MapPair pair = Pair(map);
        List<string> problems = [];
        int count = 0;
        foreach (Trigger t in pair.Triggers)
        {
            List<uint> ourBrushes = VbspTrees.Brushes(pair.Ours.Snapshot, t.OurModel);
            List<uint> vbspBrushes = VbspTrees.Brushes(pair.Vbsp.Snapshot, t.VbspModel);
            WalkTrees(
                pair,
                t,
                problems,
                (_, _, _) => { },
                (where, ours, vbsp) =>
                {
                    count++;
                    Compare(problems, $"{where} contents", ours.Contents, vbsp.Contents);
                    Compare(problems, $"{where} cluster", ours.Cluster, vbsp.Cluster);
                    Compare(problems, $"{where} area", ours.Area, vbsp.Area);
                    Compare(problems, $"{where} flags", ours.Flags, vbsp.Flags);
                    Compare(problems, $"{where} water", ours.LeafWaterDataId, vbsp.LeafWaterDataId);
                    CompareTreeBounds(problems, where, pair, t, ours.Mins, ours.Maxs, vbsp.Mins, vbsp.Maxs);
                    Compare(
                        problems,
                        $"{where} brushes",
                        LeafBrushes(pair.Ours.Snapshot, ours, ourBrushes),
                        LeafBrushes(pair.Vbsp.Snapshot, vbsp, vbspBrushes)
                    );
                }
            );
        }

        TestContext.Out.WriteLine($"{map.Game}: {count} leaves compared");
        Assert.That(problems, Is.Empty);
    }

    /// <summary>
    /// The same faces on the same nodes, in FACES and FACES_HDR. Not compared: lighting (ours are unlit), the
    /// original face and smoothing groups. vbsp's extra vertices along straight edges, added where another face's
    /// corner meets them, are ignored.
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void FacesMatch(TriggerMakerMap map)
    {
        MapPair pair = Pair(map);
        List<string> problems = [];
        int count = 0;
        double worst = 0;
        foreach (bool hdr in (bool[])[false, true])
        {
            LumpArray<DFace>? ourFaces = hdr ? pair.Ours.Snapshot.FacesHdr : pair.Ours.Snapshot.Faces;
            LumpArray<DFace>? vbspFaces = hdr ? pair.Vbsp.Snapshot.FacesHdr : pair.Vbsp.Snapshot.Faces;
            if (ourFaces is null || vbspFaces is null)
            {
                Compare(problems, "FACES_HDR missing", ourFaces is null, vbspFaces is null);
                continue;
            }

            foreach (Trigger t in pair.Triggers)
            {
                WalkTrees(
                    pair,
                    t,
                    problems,
                    (node, ours, vbsp) =>
                    {
                        // A different number of faces is NodesMatch's to report
                        for (int f = 0; f < Math.Min(ours.NumFaces, vbsp.NumFaces); f++)
                        {
                            count++;
                            string where = $"{node} {(hdr ? "HDR face" : "face")} {f}";
                            DFace ourFace = ourFaces[(int)ours.FirstFace + f];
                            DFace vbspFace = vbspFaces[(int)vbsp.FirstFace + f];
                            CompareFace(problems, where, pair, ourFace, vbspFace);

                            double error = VbspTrees.PolygonError(
                                VbspTrees.Polygon(pair.Ours.Snapshot, ourFace),
                                VbspTrees.WithoutStraightCorners(VbspTrees.Polygon(pair.Vbsp.Snapshot, vbspFace))
                            );
                            worst = Math.Max(worst, error);
                            if (error > PolygonTolerance)
                                problems.Add($"{where}: polygon is {error:g3} units from vbsp's");
                        }
                    },
                    (_, _, _) => { }
                );
            }
        }

        TestContext.Out.WriteLine($"{map.Game}: {count} faces compared, largest point difference {worst:g2}");
        Assert.That(problems, Is.Empty);
    }

    private static void CompareFace(List<string> problems, string where, MapPair pair, DFace ours, DFace vbsp)
    {
        DPlane ourPlane = pair.Ours.Snapshot.Planes[(int)ours.PlaneNum];
        DPlane vbspPlane = pair.Vbsp.Snapshot.Planes[(int)vbsp.PlaneNum];
        if (!SamePlane(ourPlane, vbspPlane))
            problems.Add($"{where}: plane {ourPlane}, vbsp's is {vbspPlane}");

        CompareTexInfo(problems, where, pair, ours.TexInfo, vbsp.TexInfo);
        Compare(problems, $"{where} side", ours.Side, vbsp.Side);
        Compare(problems, $"{where} on node", ours.OnNode, vbsp.OnNode);
        Compare(problems, $"{where} dispinfo", ours.DispInfo, vbsp.DispInfo);
        Compare(problems, $"{where} fog volume", ours.SurfaceFogVolumeId, vbsp.SurfaceFogVolumeId);
        Compare(problems, $"{where} primitives", ours.NumPrims, vbsp.NumPrims);
        Compare(problems, $"{where} dynamic shadows", ours.DynamicShadowsEnabled, vbsp.DynamicShadowsEnabled);

        // vbsp's stored areas are up to 0.06% off the area of its own polygons
        if (Math.Abs(ours.Area - vbsp.Area) > vbsp.Area * 0.001f)
            problems.Add($"{where}: area {ours.Area}, vbsp's is {vbsp.Area}");
    }

    /// <summary>
    /// Texture and lightmap vectors bit for bit, flags and material. Ours are always unlit (<c>SURF_NOLIGHT</c>, no
    /// <c>SURF_BUMPLIGHT</c>), and vbsp's materials may be copies patched to use a cubemap.
    /// </summary>
    private static void CompareTexInfo(List<string> problems, string where, MapPair pair, int ourIndex, int vbspIndex)
    {
        TexInfo ours = pair.Ours.TexInfos[ourIndex];
        TexInfo vbsp = pair.Vbsp.TexInfos[vbspIndex];
        if (!ours.TextureVectors.Cast<float>().SequenceEqual(vbsp.TextureVectors.Cast<float>()))
            problems.Add($"{where}: texture vectors differ");
        if (!ours.LightmapVectors.Cast<float>().SequenceEqual(vbsp.LightmapVectors.Cast<float>()))
            problems.Add($"{where}: lightmap vectors differ");

        Compare(problems, $"{where} flags", ours.Flags, (vbsp.Flags | SurfaceFlag.Nolight) & ~SurfaceFlag.Bumplight);
        Compare(problems, $"{where} material", Material(ours), Material(vbsp));
    }

    private static string Material(TexInfo texInfo)
    {
        return CubemapPatchedMaterial().Replace(texInfo.TexData.TexName, "$1").ToUpperInvariant();
    }

    // Before v1, node and leaf bounds are stored as whole numbers, which can round either way
    private static void CompareTreeBounds(
        List<string> problems,
        string where,
        MapPair pair,
        Trigger trigger,
        Vector3 ourMins,
        Vector3 ourMaxs,
        Vector3 vbspMins,
        Vector3 vbspMaxs
    )
    {
        float tolerance =
            trigger.Axial ? 0
            : pair.Ours.Snapshot.Format.BspVersion < 25 ? 1
            : BoundsTolerance;
        Compare(problems, $"{where} mins", ourMins, vbspMins, tolerance);
        Compare(problems, $"{where} maxs", ourMaxs, vbspMaxs, tolerance);
    }

    /// <summary>Visit both trees' nodes and leaves together, front first, reporting where their shapes differ.</summary>
    private static void WalkTrees(
        MapPair pair,
        Trigger trigger,
        List<string> problems,
        Action<string, DNode, DNode> visitNode,
        Action<string, DLeaf, DLeaf> visitLeaf
    )
    {
        void Walk(string where, int ours, int vbsp)
        {
            if ((ours < 0) != (vbsp < 0))
            {
                problems.Add(
                    $"{where}: {(ours < 0 ? "a leaf" : "a node")}, vbsp has {(vbsp < 0 ? "a leaf" : "a node")}"
                );
                return;
            }

            if (ours < 0)
            {
                visitLeaf(where, pair.Ours.Snapshot.Leafs[-(ours + 1)], pair.Vbsp.Snapshot.Leafs[-(vbsp + 1)]);
                return;
            }

            DNode ourNode = pair.Ours.Snapshot.Nodes[ours];
            DNode vbspNode = pair.Vbsp.Snapshot.Nodes[vbsp];
            visitNode(where, ourNode, vbspNode);
            Walk(where + "F", ourNode.Child0, vbspNode.Child0);
            Walk(where + "B", ourNode.Child1, vbspNode.Child1);
        }

        // Where each element is: the front (F) and back (B) turns from the root
        Walk(
            $"{trigger.Name} root",
            pair.Ours.Snapshot.Models[trigger.OurModel].HeadNode,
            pair.Vbsp.Snapshot.Models[trigger.VbspModel].HeadNode
        );
    }

    private static string LeafBrushes(GeometrySnapshot s, DLeaf leaf, List<uint> modelBrushes)
    {
        return string.Join(
            " ",
            Enumerable
                .Range((int)leaf.FirstLeafBrush, (int)leaf.NumLeafBrushes)
                .Select(i => modelBrushes.IndexOf(s.LeafBrushes[i]))
        );
    }

    private static List<DBrushSide> Sides(GeometrySnapshot s, DBrush brush)
    {
        return
        [
            .. Enumerable.Range(brush.FirstSide, brush.NumSides).Select(i => s.BrushSides[i]).Where(i => i.Bevel == 0),
        ];
    }

    private static List<string> KeyValues(Entity entity)
    {
        return
        [
            .. entity
                .Properties.Where(p => p.Key is not ("model" or "hammerid" or ExportEntity.TriggerMakerIdKey))
                .Select(p => $"{p.Key} = {p.ValueString.Replace('\x1b', ',')}")
                .Order(StringComparer.Ordinal),
        ];
    }

    // Enumerable.Except drops duplicates
    private static List<string> Except(List<string> from, List<string> remove)
    {
        List<string> left = [.. from];
        foreach (string item in remove)
            _ = left.Remove(item);
        return left;
    }

    private static bool SamePlane(DPlane a, DPlane b)
    {
        var difference = Vector3.Abs(a.Normal - b.Normal);
        return Math.Max(difference.X, Math.Max(difference.Y, difference.Z)) < NormalTolerance
            && Math.Abs(a.Dist - b.Dist) < DistTolerance;
    }

    private static bool IsNearlyAxial(Vector3 normal)
    {
        var abs = Vector3.Abs(normal);
        return Math.Max(abs.X, Math.Max(abs.Y, abs.Z)) > 0.9999f;
    }

    private static void Compare<T>(List<string> problems, string what, T ours, T vbsp)
    {
        if (!EqualityComparer<T>.Default.Equals(ours, vbsp))
            problems.Add($"{what}: {ours}, vbsp's is {vbsp}");
    }

    private static void Compare(List<string> problems, string what, Vector3 ours, Vector3 vbsp, float tolerance)
    {
        var difference = Vector3.Abs(ours - vbsp);
        if (Math.Max(difference.X, Math.Max(difference.Y, difference.Z)) > tolerance)
            problems.Add($"{what}: {ours}, vbsp's is {vbsp}");
    }

    private static MapPair Pair(TriggerMakerMap map)
    {
        if (Pairs.TryGetValue(map.Game, out MapPair? pair))
            return pair;

        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        using var stream = new MemoryStream();
        using (BspFile bsp = TestAssets.LoadMap(map.Without))
        {
            _ = BrushEntityWriter.Write(bsp, entities);
            Assert.That(
                bsp.SaveToStream(new IoHandler(new CancellationTokenSource()), stream, DesiredCompression.Unchanged),
                Is.True
            );
        }

        var ours = new Map(
            BspFile.FromStream(new MemoryStream(stream.ToArray()), null)
                ?? throw new AssertionException("The result didn't load")
        );
        var vbsp = new Map(TestAssets.LoadMap(map.With));

        List<Trigger> triggers = [];
        foreach (ExportEntity entity in entities)
        {
            string name = entity.Get("targetname")!;
            Entity ourEntity = ours.Entity(name);
            Entity vbspEntity = vbsp.Entity(name);
            bool axial = BrushBuilder
                .Build(entity, ours.Snapshot.Format.MaxCoord)
                .Brushes.SelectMany(b => b.Sides)
                .Where(s => s.Side is not null)
                .All(s => PlaneIndex.IsAxial(s.Plane));
            triggers.Add(new Trigger(name, ourEntity, vbspEntity, Model(ourEntity), Model(vbspEntity), axial));
        }

        pair = new MapPair(ours, vbsp, triggers);
        Pairs.Add(map.Game, pair);
        return pair;
    }

    private static int Model(Entity entity)
    {
        return int.Parse(
            entity.Properties.Single(p => p.Key == "model").ValueString.TrimStart('*'),
            CultureInfo.InvariantCulture
        );
    }

    [GeneratedRegex(@"^maps/[^/]+/(.+?)(_-?\d+){3}$", RegexOptions.IgnoreCase)]
    private static partial Regex CubemapPatchedMaterial();

    private sealed record MapPair(Map Ours, Map Vbsp, List<Trigger> Triggers);

    /// <summary>A test trigger in both maps. <c>Axial</c> if every side of its brushes is.</summary>
    private sealed record Trigger(
        string Name,
        Entity OurEntity,
        Entity VbspEntity,
        int OurModel,
        int VbspModel,
        bool Axial
    );

    private sealed class Map(BspFile bsp)
    {
        public BspFile Bsp { get; } = bsp;

        public GeometrySnapshot Snapshot { get; } = GeometrySnapshot.Load(bsp);

        public List<TexInfo> TexInfos { get; } = bsp.GetLump<TexInfoLump>()!.Data;

        public Entity Entity(string targetname)
        {
            return Bsp.GetLump<EntityLump>()!
                .Data.Single(e => e.Properties.Any(p => p.Key == "targetname" && p.ValueString == targetname));
        }
    }
}
