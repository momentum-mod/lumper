namespace Lumper.Lib.Jobs;

using System;
using Lumper.Lib.BrushEntities.Bsp;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.BrushEntities.Geometry;
using Lumper.Lib.Bsp;
using NLog;

/// <summary>
/// Adds the brush entities of a Trigger Maker export (VMF entity blocks) to the map, each as a new model. The
/// map is only changed if every entity can be added.
/// </summary>
public abstract class AddBrushEntitiesJob : Job
{
    /// <summary>Check that the entities can be added and report what would be added, without changing the map.</summary>
    public bool DryRun { get; set; }

    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    /// <summary>Read the export, or log why it can't be read and return null.</summary>
    /// <exception cref="BrushEntityExportException">The export isn't valid</exception>
    protected abstract BrushEntityExport? ReadExport();

    public override bool Run(BspFile bsp)
    {
        BrushEntityExport? export;
        try
        {
            export = ReadExport();
        }
        catch (BrushEntityExportException ex)
        {
            Logger.Error($"Invalid brush entity export: {ex.Message}");
            return false;
        }

        if (export is null)
            return false;

        foreach (ExportWarning warning in export.Warnings)
            Logger.Warn(warning.ToString());

        if (export.Entities.Count == 0)
        {
            Logger.Warn("The export has no entities, ignoring job.");
            return false;
        }

        Progress.Max = export.Entities.Count;
        Progress.Count = 0;

        BrushEntityWriteResult result;
        try
        {
            result = BrushEntityWriter.Write(bsp, export.Entities, DryRun, () => Progress.Count++);
        }
        catch (Exception ex)
            when (ex
                    is BrushBuildException
                        or BrushEntityWriteException
                        or BspPreconditionException
                        or UnsupportedBspFormatException
                        or RecordOverflowException
                        or InvalidOperationException
            )
        {
            Logger.Error($"Can't add the brush entities, the map is unchanged: {ex.Message}");
            return false;
        }

        foreach (string warning in result.Warnings)
            Logger.Warn(warning);

        string verb = DryRun ? "Would add" : "Added";
        foreach (WrittenBrushEntity entity in result.Entities)
        {
            Logger.Info(
                $"{verb} {entity.Entity.Describe()} as *{entity.Model}: {entity.Brushes} brushes, "
                    + $"{entity.Sides} sides (bevels included), {entity.Nodes} nodes, {entity.Leaves} leaves, "
                    + $"{entity.Faces} faces"
            );

            if (entity.Entity.TriggerMakerIdGenerated)
                Logger.Info(
                    $"{entity.Entity.Describe()} had no Trigger Maker id; gave it {entity.Entity.TriggerMakerId}"
                );
        }

        Logger.Info(
            $"{verb} {result.Entities.Count} brush entities, {result.NewPlanes} planes, {result.NewTexInfos} texinfos "
                + $"and {result.NewTexData} materials"
                + (DryRun ? "; dry run, the map is unchanged." : ".")
        );

        return true;
    }
}
