namespace Lumper.Test.BrushEntities;

using System.Globalization;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.IO;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;

/// <summary>
/// Each test map with the triggers added by Lumper, saved and loaded again, next to the same map compiled by vbsp
/// with them. Built once and shared by a fixture's tests, which must not change them.
/// </summary>
public static class GoldenMaps
{
    private static readonly Dictionary<string, GoldenPair> Pairs = [];

    /// <summary>Close every map, at the end of a fixture.</summary>
    public static void Dispose()
    {
        foreach (GoldenPair pair in Pairs.Values)
        {
            pair.Ours.Bsp.Dispose();
            pair.Vbsp.Bsp.Dispose();
        }

        Pairs.Clear();
    }

    public static GoldenPair For(TriggerMakerMap map)
    {
        if (Pairs.TryGetValue(map.Game, out GoldenPair? pair))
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

        var ours = new GoldenMap(
            BspFile.FromStream(new MemoryStream(stream.ToArray()), null)
                ?? throw new AssertionException("The result didn't load")
        );
        var vbsp = new GoldenMap(TestAssets.LoadMap(map.With));

        List<GoldenTrigger> triggers = [];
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
            triggers.Add(
                new GoldenTrigger(name, entity, ourEntity, vbspEntity, Model(ourEntity), Model(vbspEntity), axial)
            );
        }

        pair = new GoldenPair(ours, vbsp, triggers);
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
}

public sealed record GoldenPair(GoldenMap Ours, GoldenMap Vbsp, IReadOnlyList<GoldenTrigger> Triggers);

/// <summary>A test trigger in both maps. <c>Axial</c> if every side of its brushes is.</summary>
public sealed record GoldenTrigger(
    string Name,
    ExportEntity Export,
    Entity OurEntity,
    Entity VbspEntity,
    int OurModel,
    int VbspModel,
    bool Axial
);

public sealed class GoldenMap(BspFile bsp)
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
