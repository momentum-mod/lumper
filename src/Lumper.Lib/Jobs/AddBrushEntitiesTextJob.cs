namespace Lumper.Lib.Jobs;

using Lumper.Lib.BrushEntities.Export;
using NLog;

/// <summary>Adds brush entities from export text stored in the job.</summary>
public class AddBrushEntitiesTextJob : AddBrushEntitiesJob, IJob
{
    public static string JobName => "Add Brush Entities (Text)";
    public override string JobNameInternal => JobName;

    /// <summary>The export: VMF entity blocks.</summary>
    public string? Config { get; set; }

    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    protected override BrushEntityExport? ReadExport()
    {
        if (string.IsNullOrWhiteSpace(Config))
        {
            Logger.Warn("Empty config, ignoring job.");
            return null;
        }

        return BrushEntityExportParser.Parse(Config);
    }
}
