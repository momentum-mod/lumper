namespace Lumper.Test;

using System.Text.RegularExpressions;
using Lumper.Lib.Bsp;
using Lumper.Lib.Bsp.Enum;
using Lumper.Lib.Bsp.Lumps.BspLumps;

[TestFixture]
public partial class DevassetsMapTests
{
    // Numbered test cases (tm_01_box_basic, tm_26b_far_v25, ...), not the helper entities (tm_dest, tm_filter, ...)
    [GeneratedRegex(@"^tm_\d{2}[a-z]?_")]
    private static partial Regex TestCaseName();

    private static IEnumerable<string> AllMaps()
    {
        return TestAssets.AllMaps();
    }

    private static IEnumerable<TriggerMakerMap> TriggerMakerMaps()
    {
        return TestAssets.TriggerMakerMaps;
    }

    [TestCaseSource(nameof(AllMaps))]
    public void MapLoads(string path)
    {
        using BspFile bsp = TestAssets.LoadMap(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bsp.GetLump<EntityLump>()?.Data, Is.Not.Empty);
            Assert.That(bsp.GetLump(BspLumpType.Models).Empty, Is.False);
        }
    }

    [TestCaseSource(nameof(TriggerMakerMaps))]
    public void TriggerMakerMapsLoad(TriggerMakerMap map)
    {
        using BspFile without = TestAssets.LoadMap(map.Without);
        using BspFile with = TestAssets.LoadMap(map.With);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(without.Version, Is.EqualTo(map.BspVersion));
            Assert.That(with.Version, Is.EqualTo(map.BspVersion));
            Assert.That(CountTriggerMakerEntities(without), Is.Zero);
            Assert.That(CountTriggerMakerEntities(with), Is.EqualTo(map.BspVersion == 25 ? 28 : 27));
        }
    }

    [Test]
    public void TriggerMakerVmfExists()
    {
        Assert.That(File.Exists(TestAssets.TriggerMakerVmf), Is.True);
    }

    private static int CountTriggerMakerEntities(BspFile bsp)
    {
        return bsp.GetLump<EntityLump>()!
            .Data.Count(e => e.Properties.Any(p => p.Key == "targetname" && TestCaseName().IsMatch(p.ValueString)));
    }
}
