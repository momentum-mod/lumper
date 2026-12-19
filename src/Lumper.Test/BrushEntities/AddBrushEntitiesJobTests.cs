namespace Lumper.Test.BrushEntities;

using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps;
using Lumper.Lib.Bsp.Lumps.BspLumps;
using Lumper.Lib.Bsp.Struct;
using Lumper.Lib.Jobs;

[TestFixture]
public class AddBrushEntitiesJobTests
{
    // One trigger box, as Hammer writes it
    private const string Box = """
        entity
        {
            "id" "10"
            "classname" "trigger_multiple"
            "targetname" "job_box"
            "_trigger_maker" "1a2b3c4d"
            "wait" "1"
            connections
            {
                "OnStartTouch" "!activator,AddOutput,gravity 0.5,0,-1"
            }
            solid
            {
                "id" "11"
                side
                {
                    "id" "1"
                    "plane" "(-32 -32 64) (-32 32 64) (32 32 64)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[1 0 0 0] 0.25"
                    "vaxis" "[0 -1 0 0] 0.25"
                }
                side
                {
                    "id" "2"
                    "plane" "(-32 32 0) (-32 -32 0) (32 -32 0)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[1 0 0 0] 0.25"
                    "vaxis" "[0 -1 0 0] 0.25"
                }
                side
                {
                    "id" "3"
                    "plane" "(-32 -32 0) (-32 32 0) (-32 32 64)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[0 1 0 0] 0.25"
                    "vaxis" "[0 0 -1 0] 0.25"
                }
                side
                {
                    "id" "4"
                    "plane" "(32 32 0) (32 -32 0) (32 -32 64)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[0 1 0 0] 0.25"
                    "vaxis" "[0 0 -1 0] 0.25"
                }
                side
                {
                    "id" "5"
                    "plane" "(32 -32 0) (-32 -32 0) (-32 -32 64)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[1 0 0 0] 0.25"
                    "vaxis" "[0 0 -1 0] 0.25"
                }
                side
                {
                    "id" "6"
                    "plane" "(-32 32 0) (32 32 0) (32 32 64)"
                    "material" "TOOLS/TOOLSTRIGGER"
                    "uaxis" "[1 0 0 0] 0.25"
                    "vaxis" "[0 0 -1 0] 0.25"
                }
            }
        }
        """;

    private static IEnumerable<TriggerMakerMap> Maps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(Maps))]
    public void TextJobAddsTheEntity(TriggerMakerMap map)
    {
        using BspFile bsp = TestAssets.LoadMap(map.Without);
        int models = GeometrySnapshot.Load(bsp).Models.Count;
        var job = new AddBrushEntitiesTextJob { Config = Box };

        bool ran = job.Run(bsp);
        Entity entity = bsp.GetLump<EntityLump>()!.Data.Single(e => Value(e, "targetname") == "job_box");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran, Is.True);
            Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
            Assert.That(GeometrySnapshot.Load(bsp).Models.Count, Is.EqualTo(models + 1));
            Assert.That(Value(entity, "model"), Is.EqualTo($"*{models}"));
            Assert.That(Value(entity, "_trigger_maker"), Is.EqualTo("1a2b3c4d"));
            Assert.That(entity.Properties.OfType<Entity.EntityProperty<EntityIo>>().Count(), Is.EqualTo(1));
            Assert.That(job.Progress.Count, Is.EqualTo(job.Progress.Max));
        }
    }

    [Test]
    public void SameConfigTwiceAddsTwoModels()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[2].Without);
        int models = GeometrySnapshot.Load(bsp).Models.Count;

        Assert.That(new AddBrushEntitiesTextJob { Config = Box }.Run(bsp), Is.True);
        Assert.That(new AddBrushEntitiesTextJob { Config = Box }.Run(bsp), Is.True);
        List<Entity> added = [.. bsp.GetLump<EntityLump>()!.Data.Where(e => Value(e, "targetname") == "job_box")];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
            Assert.That(added.Select(e => Value(e, "model")), Is.EqualTo(new[] { $"*{models}", $"*{models + 1}" }));
            Assert.That(added.Select(e => Value(e, "_trigger_maker")).Distinct().Single(), Is.EqualTo("1a2b3c4d"));
            Assert.That(added.Select(e => Value(e, "hammerid")).Distinct().Count(), Is.EqualTo(2));
        }
    }

    [Test]
    public void DryRunLeavesTheMapUnchanged()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        Dictionary<BspLumpType, Lump<BspLumpType>> lumps = new(bsp.Lumps);
        int entities = bsp.GetLump<EntityLump>()!.Data.Count;
        var job = new AddBrushEntitiesTextJob { Config = Box, DryRun = true };

        bool ran = job.Run(bsp);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran, Is.True);
            Assert.That(bsp.Lumps, Is.EqualTo(lumps));
            Assert.That(bsp.GetLump<EntityLump>()!.Data, Has.Count.EqualTo(entities));
            Assert.That(job.Progress.Count, Is.EqualTo(1));
        }
    }

    [TestCase("", TestName = "Empty config")]
    [TestCase("entity { \"classname\" \"trigger_multiple\"", TestName = "Unclosed block")]
    [TestCase("entity { \"targetname\" \"x\" }", TestName = "No classname")]
    public void BadConfigFailsWithoutChanges(string config)
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        Dictionary<BspLumpType, Lump<BspLumpType>> lumps = new(bsp.Lumps);

        bool ran = new AddBrushEntitiesTextJob { Config = config }.Run(bsp);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran, Is.False);
            Assert.That(bsp.Lumps, Is.EqualTo(lumps));
        }
    }

    [Test]
    public void BadGeometryFailsWithoutChanges()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[0].Without);
        Dictionary<BspLumpType, Lump<BspLumpType>> lumps = new(bsp.Lumps);
        int entities = bsp.GetLump<EntityLump>()!.Data.Count;

        // The good box first, then the same box with its top missing
        int top = Box.IndexOf("side", StringComparison.Ordinal);
        string open = Box[..top] + Box[Box.IndexOf("side", top + 4, StringComparison.Ordinal)..];
        bool ran = new AddBrushEntitiesTextJob { Config = Box + "\n" + open }.Run(bsp);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ran, Is.False);
            Assert.That(bsp.Lumps, Is.EqualTo(lumps));
            Assert.That(bsp.GetLump<EntityLump>()!.Data, Has.Count.EqualTo(entities));
        }
    }

    [Test]
    public void FileJobAddsTheEntity()
    {
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}.vmf");
        File.WriteAllText(path, Box);
        try
        {
            using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[1].Without);

            bool ran = new AddBrushEntitiesFileJob { ConfigPath = path }.Run(bsp);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(ran, Is.True);
                Assert.That(BspIntegrityChecker.Check(bsp), Is.Empty);
                Assert.That(
                    bsp.GetLump<EntityLump>()!.Data.Count(e => Value(e, "targetname") == "job_box"),
                    Is.EqualTo(1)
                );
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void FileJobFailsOnAMissingFile()
    {
        using BspFile bsp = TestAssets.LoadMap(TestAssets.TriggerMakerMaps[1].Without);
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"{Guid.NewGuid():N}.vmf");

        Assert.That(new AddBrushEntitiesFileJob { ConfigPath = path }.Run(bsp), Is.False);
    }

    [Test]
    public void WorkflowRoundTrips()
    {
        List<Job> workflow =
        [
            new AddBrushEntitiesTextJob { Config = Box, DryRun = true },
            new AddBrushEntitiesFileJob { ConfigPath = "/maps/triggers.vmf" },
        ];

        // Saving closes the stream, so read it back from a copy of its bytes
        var saved = new MemoryStream();
        Job.SaveWorkflow(saved, workflow);
        using var stream = new MemoryStream(saved.ToArray());
        bool loaded = Job.TryLoadWorkflow(stream, out List<Job>? reloaded);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded, Is.True);
            Assert.That(reloaded![0], Is.TypeOf<AddBrushEntitiesTextJob>());
            Assert.That(((AddBrushEntitiesTextJob)reloaded[0]).Config, Is.EqualTo(Box));
            Assert.That(((AddBrushEntitiesTextJob)reloaded[0]).DryRun, Is.True);
            Assert.That(reloaded[1], Is.TypeOf<AddBrushEntitiesFileJob>());
            Assert.That(((AddBrushEntitiesFileJob)reloaded[1]).ConfigPath, Is.EqualTo("/maps/triggers.vmf"));
            Assert.That(((AddBrushEntitiesFileJob)reloaded[1]).DryRun, Is.False);
        }
    }

    private static string? Value(Entity entity, string key)
    {
        return entity.Properties.FirstOrDefault(p => p.Key == key)?.ValueString;
    }
}
