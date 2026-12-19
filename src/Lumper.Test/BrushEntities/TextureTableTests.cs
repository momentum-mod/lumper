namespace Lumper.Test.BrushEntities;

using System.Globalization;
using System.Text;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;
using static Lumper.Test.BrushEntities.TestSolids;

[TestFixture]
public class TextureTableTests
{
    private static readonly float[] HalfReflectivity = [0.5f, 0.5f, 0.5f];

    private static readonly PlaneD Floor = new(new Vec3d(0, 0, 1), 0);

    private static readonly TextureAxis U = new(new Vec3d(1, 0, 0), 16, 0.25);
    private static readonly TextureAxis V = new(new Vec3d(0, -1, 0), -8, 0.5);

    private BspFile _bsp = null!;
    private TextureTable _table = null!;

    [SetUp]
    public void SetUp()
    {
        // TF2's map without triggers: it already uses TOOLS/TOOLSTRIGGER and TOOLS/TOOLSNODRAW
        _bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        _table = new TextureTable(_bsp, BspFormat.From(_bsp).Limits);
    }

    [TearDown]
    public void TearDown()
    {
        _bsp.Dispose();
    }

    [Test]
    public void ReusesTheMapsTexdataByName()
    {
        List<TexData> texData = _bsp.GetLump<TexDataLump>()!.Data;
        int trigger = texData.FindIndex(t => t.TexName == "TOOLS/TOOLSTRIGGER");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_table.TexDataFor("tools/ToolsTrigger"), Is.EqualTo(trigger));
            Assert.That(_table.NewTexData, Is.Empty);
        }
    }

    [Test]
    public void AddsNewTexdataOnce()
    {
        int first = _table.TexDataFor("custom/thing");
        int again = _table.TexDataFor("CUSTOM/THING");
        TexData added = _table.NewTexData.Single();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(_table.FirstNewTexData));
            Assert.That(again, Is.EqualTo(first));
            Assert.That(added.TexName, Is.EqualTo("custom/thing"));
            Assert.That(added.Reflectivity, Is.EqualTo(HalfReflectivity));
            Assert.That((added.Width, added.Height, added.ViewWidth, added.ViewHeight), Is.EqualTo((1, 1, 1, 1)));
        }
    }

    [Test]
    public void TakesTheSizeOfAnEmbeddedTexture()
    {
        PakfileLump pakfile = _bsp.GetLump<PakfileLump>()!;
        pakfile.Entries.Add(
            Entry(
                pakfile,
                "materials/custom/glass.vmt",
                "\"LightmappedGeneric\"\n{\n\t\"$basetexture\" \"custom/glass_base\"\n}\n"
            )
        );
        pakfile.Entries.Add(Entry(pakfile, "materials/custom/glass_base.vtf", Vtf(256, 128)));
        pakfile.Entries.Add(Entry(pakfile, "materials/custom/plain.vtf", Vtf(64, 32)));

        _ = _table.TexDataFor("CUSTOM/GLASS");
        _ = _table.TexDataFor("custom/plain");

        using (Assert.EnterMultipleScope())
        {
            Assert.That((_table.NewTexData[0].Width, _table.NewTexData[0].Height), Is.EqualTo((256, 128)));
            Assert.That((_table.NewTexData[1].Width, _table.NewTexData[1].Height), Is.EqualTo((64, 32)));
        }
    }

    [Test]
    public void FlagsComeFromTheMapThenToolsThenNothing()
    {
        // The map's own nodraw flags, a tool the map doesn't use, and a plain material
        SurfaceFlag nodraw = _bsp.GetLump<TexInfoLump>()!
            .Data.First(t => t.TexData.TexName == "TOOLS/TOOLSNODRAW")
            .Flags;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_table.FlagsFor(Material("tools/toolsnodraw")), Is.EqualTo(nodraw | SurfaceFlag.Nolight));
            Assert.That(
                _table.FlagsFor(Material("TOOLS/TOOLSSKIP")),
                Is.EqualTo(SurfaceFlag.Nodraw | SurfaceFlag.Nolight | SurfaceFlag.Skip)
            );
            Assert.That(_table.FlagsFor(Material("custom/wall")), Is.EqualTo(SurfaceFlag.Nolight));
        }
    }

    [Test]
    public void ExportKeysOverrideFlags()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _table.FlagsFor(Material("custom/wall", trigger: true, translucent: true)),
                Is.EqualTo(SurfaceFlag.Trigger | SurfaceFlag.Trans | SurfaceFlag.Nolight)
            );
            Assert.That(
                _table.FlagsFor(Material("custom/wall", nodraw: true)),
                Is.EqualTo(SurfaceFlag.Nodraw | SurfaceFlag.Nolight)
            );

            // false takes a material's flag away
            Assert.That(
                _table.FlagsFor(Material("TOOLS/TOOLSTRIGGER", trigger: false)),
                Is.EqualTo(SurfaceFlag.Nolight)
            );
        }
    }

    [Test]
    public void ContentsFollowTranslucentSides()
    {
        ExportSolid plain = Box(0, 0, 0, 64, 64, 64, "custom/wall");
        ExportSolid glass = Box(0, 0, 0, 64, 64, 64, "custom/wall");
        glass.Sides[2] = Material("custom/wall", translucent: true);
        var forced = new ExportSolid { Contents = 0x8 };
        forced.Sides.AddRange(glass.Sides);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_table.ContentsFor(plain), Is.EqualTo(0x1));
            Assert.That(_table.ContentsFor(glass), Is.EqualTo(0x10000002));
            Assert.That(_table.ContentsFor(forced), Is.EqualTo(0x8));
        }
    }

    [Test]
    public void TexinfoVectorsAreAxesOverScale()
    {
        ExportSide side = Material("TOOLS/TOOLSTRIGGER", u: U, v: V);
        TexInfo texInfo = Get(_table.TexInfoFor(side, Floor, Vec3d.Zero));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Row(texInfo.TextureVectors, 0), Is.EqualTo(new[] { 4f, 0, 0, 16 }));
            Assert.That(Row(texInfo.TextureVectors, 1), Is.EqualTo(new[] { 0f, -2, 0, -8 }));

            // The lightmap's shift is the texture's in luxels: 16 texels × 0.25 units per texel ÷ 16 units per luxel
            Assert.That(Row(texInfo.LightmapVectors, 0), Is.EqualTo(new[] { 1 / 16f, 0, 0, 0.25f }));
            Assert.That(Row(texInfo.LightmapVectors, 1), Is.EqualTo(new[] { 0f, -1 / 16f, 0, -0.25f }));
            Assert.That(texInfo.Flags, Is.EqualTo(SurfaceFlag.Trigger | SurfaceFlag.Nolight));
            Assert.That(texInfo.TexData.TexName, Is.EqualTo("TOOLS/TOOLSTRIGGER"));
        }
    }

    [Test]
    public void ShiftsAreRelativeToTheOrigin()
    {
        ExportSide side = Material("TOOLS/TOOLSTRIGGER", u: U, v: V);
        TexInfo texInfo = Get(_table.TexInfoFor(side, Floor, new Vec3d(100, 10, 5)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(texInfo.TextureVectors[0, 3], Is.EqualTo(16 + 400f));
            Assert.That(texInfo.TextureVectors[1, 3], Is.EqualTo(-8 - 20f));
            Assert.That(texInfo.LightmapVectors[0, 3], Is.EqualTo(0.25f + (100 / 16f)));
        }
    }

    [Test]
    public void SidesWithoutAxesAreWorldAligned()
    {
        TexInfo wall = Get(_table.TexInfoFor(Material("custom/wall"), new PlaneD(new Vec3d(0, -1, 0), 0), Vec3d.Zero));
        TexInfo floor = Get(_table.TexInfoFor(Material("custom/wall"), Floor, Vec3d.Zero));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Row(wall.TextureVectors, 0), Is.EqualTo(new[] { 4f, 0, 0, 0 }));
            Assert.That(Row(wall.TextureVectors, 1), Is.EqualTo(new[] { 0f, 0, -4, 0 }));
            Assert.That(Row(floor.TextureVectors, 1), Is.EqualTo(new[] { 0f, -4, 0, 0 }));
        }
    }

    [Test]
    public void ReusesIdenticalTexinfos()
    {
        ExportSide side = Material("custom/wall", u: U, v: V);
        int first = _table.TexInfoFor(side, Floor, Vec3d.Zero);
        int same = _table.TexInfoFor(Material("CUSTOM/WALL", u: U, v: V), Floor, Vec3d.Zero);
        int shifted = _table.TexInfoFor(Material("custom/wall", u: U with { Shift = 17 }, v: V), Floor, Vec3d.Zero);
        int nodraw = _table.TexInfoFor(Material("custom/wall", nodraw: true, u: U, v: V), Floor, Vec3d.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(_table.FirstNewTexInfo));
            Assert.That(same, Is.EqualTo(first));
            Assert.That(shifted, Is.EqualTo(first + 1));
            Assert.That(nodraw, Is.EqualTo(first + 2));
            Assert.That(_table.NewTexInfos, Has.Count.EqualTo(3));
        }
    }

    [Test]
    public void SidesWithoutFacesShareTexinfos()
    {
        int face = _table.TexInfoFor(Material("custom/wall", u: U, v: V), Floor, Vec3d.Zero);
        int count = _table.NewTexInfos.Count;

        // Any mapping of the same material and flags will do; a different material or flags still gets its own
        int shifted = _table.TexInfoForSideWithoutFace(
            Material("custom/wall", u: U with { Shift = 3 }, v: V),
            Floor,
            Vec3d.Zero
        );
        int nodraw = _table.TexInfoForSideWithoutFace(
            Material("custom/wall", nodraw: true, u: U, v: V),
            Floor,
            Vec3d.Zero
        );
        int other = _table.TexInfoForSideWithoutFace(Material("custom/other", u: U, v: V), Floor, Vec3d.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shifted, Is.EqualTo(face));
            Assert.That(nodraw, Is.EqualTo(_table.FirstNewTexInfo + count));
            Assert.That(other, Is.EqualTo(_table.FirstNewTexInfo + count + 1));
        }
    }

    [Test]
    public void RejectsMoreTexinfosThanAllowed()
    {
        var table = new TextureTable(_bsp, BspFormat.From(_bsp).Limits with { Texinfo = _table.FirstNewTexInfo + 1 });
        ExportSide side = Material("custom/wall", u: U, v: V);
        _ = table.TexInfoFor(side, Floor, Vec3d.Zero);

        Assert.Throws<InvalidOperationException>(
            () => table.TexInfoFor(Material("custom/wall", u: U with { Shift = 1 }, v: V), Floor, Vec3d.Zero)
        );
    }

    [Test]
    public void AppendsToTheMap()
    {
        List<TexInfo> texInfos = _bsp.GetLump<TexInfoLump>()!.Data;
        List<TexData> texData = _bsp.GetLump<TexDataLump>()!.Data;
        int index = _table.TexInfoFor(Material("custom/wall", u: U, v: V), Floor, Vec3d.Zero);
        int texInfoCount = texInfos.Count;

        _table.AppendTo(_bsp);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(texInfoCount, Is.EqualTo(_table.FirstNewTexInfo));
            Assert.That(texInfos[index], Is.SameAs(_table.NewTexInfos[0]));
            Assert.That(texData[texInfos[index].TexDataPointer].TexName, Is.EqualTo("custom/wall"));
            Assert.That(texInfos[index].TexData, Is.SameAs(texData[texInfos[index].TexDataPointer]));

            // A table made before the map changed can't append again
            Assert.Throws<InvalidOperationException>(() => _table.AppendTo(_bsp));
        }
    }

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    /// <summary>
    /// Every test trigger side's texinfo, made against the map without triggers, against vbsp's: the same texture
    /// and lightmap vectors (bit for bit), material and flags, and the same brush contents. Sides that make faces in
    /// our tree go first, then the others, as vbsp settles them. Whitelisted: we never light faces, so lit materials
    /// gain SURF_NOLIGHT; vbsp renames materials it patches for cubemaps (maps/...).
    /// </summary>
    [TestCaseSource(nameof(Maps))]
    public void MatchesVbspTexinfo(TriggerMakerMap map)
    {
        using BspFile without = TestAssets.LoadMap(map.Without);
        using BspFile with = TestAssets.LoadMap(map.With);
        var snapshot = GeometrySnapshot.Load(with);
        PlaneIndex planes = VbspTrees.Planes(snapshot);
        List<TexInfo> vbspTexInfos = with.GetLump<TexInfoLump>()!.Data;
        var table = new TextureTable(without, BspFormat.From(without).Limits);
        List<ExportEntity> entities = TriggerConfigs.For(map).Entities;
        List<string> problems = [];
        List<(string Where, ConvexBrushSide Side, Vec3d Origin, TexInfo Expected, int VbspIndex)> sides = [];
        HashSet<ConvexBrushSide> withFaces = [];

        for (int e = 0; e < entities.Count; e++)
        {
            string name = entities[e].Get("targetname")!;
            BrushEntityGeometry geometry = BrushBuilder.Build(entities[e], snapshot.Format.MaxCoord);
            List<uint> vbspBrushes = VbspTrees.Brushes(snapshot, 3 + e);
            List<TreeBrush> treeBrushes = [];
            for (int b = 0; b < geometry.Brushes.Count; b++)
            {
                ConvexBrush brush = geometry.Brushes[b];
                DBrush vbspBrush = snapshot.Brushes[(int)vbspBrushes[b]];
                int contents = table.ContentsFor(brush.Solid);
                if (contents != vbspBrush.Contents)
                    problems.Add($"{name} brush {b}: contents {contents:x}, vbsp's are {vbspBrush.Contents:x}");

                List<TreeSide> treeSides = [];
                foreach (ConvexBrushSide side in brush.Sides)
                {
                    if (side.Side is not { } exportSide)
                    {
                        treeSides.Add(default);
                        continue;
                    }

                    SurfaceFlag flags = table.FlagsFor(exportSide);
                    treeSides.Add(new TreeSide(0, flags.HasFlag(SurfaceFlag.Trans), flags.HasFlag(SurfaceFlag.Nodraw)));

                    int planeNum = planes.Find(side.Plane);
                    DBrushSide vbspSide = Enumerable
                        .Range(vbspBrush.FirstSide, vbspBrush.NumSides)
                        .Select(k => snapshot.BrushSides[k])
                        .First(k => k.Bevel == 0 && k.PlaneNum == planeNum);
                    sides.Add(
                        (
                            $"{name} brush {b} side {exportSide.Id}",
                            side,
                            geometry.Origin,
                            vbspTexInfos[vbspSide.TexInfo],
                            vbspSide.TexInfo
                        )
                    );
                }

                treeBrushes.Add(new TreeBrush(brush, contents, treeSides));
            }

            SubmodelTree tree = SubmodelTreeBuilder.Build(treeBrushes, planes, snapshot.Format.MaxCoord);
            withFaces.UnionWith(tree.Nodes.SelectMany(n => n.Faces).Select(f => f.Side));
        }

        int renamed = 0;
        HashSet<int> ours = [];
        HashSet<int> theirs = [];
        foreach (bool faces in (bool[])[true, false])
        {
            foreach ((string where, ConvexBrushSide side, Vec3d origin, TexInfo expected, int vbspIndex) in sides)
            {
                if (withFaces.Contains(side) != faces)
                    continue;

                var worldPlane = new PlaneD(side.Plane.Normal, side.Plane.Dist + Vec3d.Dot(side.Plane.Normal, origin));
                int index = faces
                    ? table.TexInfoFor(side.Side!, worldPlane, origin)
                    : table.TexInfoForSideWithoutFace(side.Side!, worldPlane, origin);
                TexInfo actual = Get(without, table, index);
                _ = ours.Add(index);
                _ = theirs.Add(vbspIndex);

                for (int i = 0; i < 2; i++)
                {
                    if (!Row(actual.TextureVectors, i).SequenceEqual(Row(expected.TextureVectors, i)))
                        problems.Add(
                            $"{where}: texture vector {i} is {Show(actual.TextureVectors, i)}, vbsp's is {Show(expected.TextureVectors, i)}"
                        );
                    if (!Row(actual.LightmapVectors, i).SequenceEqual(Row(expected.LightmapVectors, i)))
                        problems.Add(
                            $"{where}: lightmap vector {i} is {Show(actual.LightmapVectors, i)}, vbsp's is {Show(expected.LightmapVectors, i)}"
                        );
                }

                SurfaceFlag expectedFlags = (expected.Flags | SurfaceFlag.Nolight) & ~SurfaceFlag.Bumplight;
                if (actual.Flags != expectedFlags)
                    problems.Add($"{where}: flags {actual.Flags}, vbsp's are {expected.Flags}");

                if (expected.TexData.TexName.StartsWith("maps/", StringComparison.OrdinalIgnoreCase))
                    renamed++;
                else if (!actual.TexData.TexName.Equals(expected.TexData.TexName, StringComparison.OrdinalIgnoreCase))
                    problems.Add($"{where}: material {actual.TexData.TexName}, vbsp's is {expected.TexData.TexName}");
            }
        }

        TestContext.Out.WriteLine(
            $"{map.Game}: {sides.Count} sides ({withFaces.Count} with faces), {ours.Count} texinfos (vbsp {theirs.Count}), "
                + $"{table.NewTexInfos.Count} new, {table.NewTexData.Count} new texdata, "
                + $"{renamed} sides on cubemap-patched materials"
        );
        using (Assert.EnterMultipleScope())
        {
            Assert.That(problems, Is.Empty);
            Assert.That(ours, Has.Count.EqualTo(theirs.Count));
        }
    }

    private static ExportSide Material(
        string material,
        bool? trigger = null,
        bool? nodraw = null,
        bool? translucent = null,
        TextureAxis? u = null,
        TextureAxis? v = null
    )
    {
        return new ExportSide
        {
            Id = 1,
            Points = [Vec3d.Zero, new Vec3d(0, 1, 0), new Vec3d(1, 1, 0)],
            Material = material,
            Trigger = trigger,
            Nodraw = nodraw,
            Translucent = translucent,
            UAxis = u,
            VAxis = v,
        };
    }

    private TexInfo Get(int index)
    {
        return Get(_bsp, _table, index);
    }

    private static TexInfo Get(BspFile bsp, TextureTable table, int index)
    {
        return index < table.FirstNewTexInfo
            ? bsp.GetLump<TexInfoLump>()!.Data[index]
            : table.NewTexInfos[index - table.FirstNewTexInfo];
    }

    private static float[] Row(float[,] vectors, int row)
    {
        return [vectors[row, 0], vectors[row, 1], vectors[row, 2], vectors[row, 3]];
    }

    private static string Show(float[,] vectors, int row)
    {
        return string.Join(" ", Row(vectors, row).Select(x => x.ToString("R", CultureInfo.InvariantCulture)));
    }

    private static PakfileEntry Entry(PakfileLump pakfile, string key, string text)
    {
        return Entry(pakfile, key, Encoding.UTF8.GetBytes(text));
    }

    private static PakfileEntry Entry(PakfileLump pakfile, string key, byte[] data)
    {
        return new PakfileEntry(pakfile, key, new MemoryStream(data));
    }

    // Enough of a VTF header for its size
    private static byte[] Vtf(ushort width, ushort height)
    {
        byte[] data = new byte[80];
        "VTF\0"u8.CopyTo(data);
        BitConverter.GetBytes(width).CopyTo(data, 16);
        BitConverter.GetBytes(height).CopyTo(data, 18);
        return data;
    }
}
