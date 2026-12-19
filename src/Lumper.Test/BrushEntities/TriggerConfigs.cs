namespace Lumper.Test.BrushEntities;

using System.Text.RegularExpressions;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Vmf;

/// <summary>
/// The Trigger Maker test configs: the <c>tm_NN_*</c> brush entities of <c>tm_test.vmf</c>, which vbsp compiled into
/// the <c>_triggers</c> maps.
/// </summary>
public static partial class TriggerConfigs
{
    /// <summary>
    /// The config for one of <see cref="TestAssets.TriggerMakerMaps"/>, in VMF order (the order vbsp numbered the
    /// models in). Case 21's sides get <c>"translucent" "1"</c>, since its glass material can't be read from the game.
    /// The second far case is only compiled into the v25 map.
    /// </summary>
    public static BrushEntityExport For(TriggerMakerMap map)
    {
        return For(map.BspVersion);
    }

    /// <summary>The config for a map of this BSP version, for maps vbsp didn't compile the triggers into.</summary>
    public static BrushEntityExport For(int bspVersion)
    {
        using FileStream stream = File.OpenRead(TestAssets.TriggerMakerVmf);
        VmfNode root = VmfReader.Parse(stream);

        _ = root.Children.RemoveAll(node =>
            !node.Name.Equals("entity", StringComparison.OrdinalIgnoreCase)
            || node.Get("targetname") is not { } name
            || !TestEntityName().IsMatch(name)
            || (name.StartsWith("tm_26b_", StringComparison.Ordinal) && bspVersion < 25)
        );

        foreach (
            VmfNode entity in root.Children.Where(e =>
                e.Get("targetname")!.StartsWith("tm_21_", StringComparison.Ordinal)
            )
        )
        {
            foreach (VmfNode side in entity.ChildrenNamed("solid").SelectMany(solid => solid.ChildrenNamed("side")))
                side.KeyValues.Add(new VmfKeyValue("translucent", "1", side.Line));
        }

        return BrushEntityExportParser.Parse(root);
    }

    [GeneratedRegex(@"^tm_\d{2}[a-z]?_")]
    private static partial Regex TestEntityName();
}
