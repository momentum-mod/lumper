namespace Lumper.Lib.Jobs;

using System.IO;
using Lumper.Lib.BrushEntities.Export;
using NLog;

/// <summary>Adds brush entities from an export file, such as a .vmf.</summary>
public class AddBrushEntitiesFileJob : AddBrushEntitiesJob, IJob
{
    public static string JobName => "Add Brush Entities (File)";
    public override string JobNameInternal => JobName;

    /// <summary>Path to the export: a file of VMF entity blocks.</summary>
    public string? ConfigPath { get; set; }

    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    protected override BrushEntityExport? ReadExport()
    {
        if (string.IsNullOrEmpty(ConfigPath) || !File.Exists(ConfigPath))
        {
            Logger.Warn($"""Cannot load config "{ConfigPath}", ignoring job.""");
            return null;
        }

        using FileStream stream = File.Open(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        return BrushEntityExportParser.Parse(stream);
    }
}
