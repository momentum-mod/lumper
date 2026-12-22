namespace Lumper.Lib.BrushEntities.Export;

using System.Collections.Generic;
using Lumper.Lib.BrushEntities.Geometry;

/// <summary>
/// What a brush entity export has in it, or the first thing wrong with it. Checks the text and each solid's
/// geometry, without a map: whether the entities fit a map is only known when they're added to it.
/// </summary>
public sealed class BrushEntityExportPreview
{
    // The most any map format allows. Older formats allow less.
    private const int MaxCoord = 65536;

    /// <summary>The entities that would be added. Empty if there's an error.</summary>
    public IReadOnlyList<PreviewEntity> Entities { get; private init; } = [];

    /// <summary>Things skipped or changed when reading the export. Empty if there's an error.</summary>
    public IReadOnlyList<ExportWarning> Warnings { get; private init; } = [];

    /// <summary>The first problem, with its line, or null if the export is valid.</summary>
    public string? Error { get; private init; }

    /// <summary>A preview that only has an error, e.g. for a file that can't be read.</summary>
    public static BrushEntityExportPreview FromError(string error)
    {
        return new BrushEntityExportPreview { Error = error };
    }

    /// <summary>Read and check an export.</summary>
    /// <param name="text">VMF entity blocks. Blank text is valid and has no entities.</param>
    public static BrushEntityExportPreview FromText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new BrushEntityExportPreview();

        try
        {
            BrushEntityExport export = BrushEntityExportParser.Parse(text);

            List<PreviewEntity> entities = [];
            foreach (ExportEntity entity in export.Entities)
            {
                BrushEntityGeometry geometry = BrushBuilder.Build(entity, MaxCoord);
                entities.Add(
                    new PreviewEntity(
                        entity.ClassName,
                        entity.Get("targetname") ?? "",
                        geometry.Brushes.Count,
                        entity.TriggerMakerIdGenerated ? "" : entity.TriggerMakerId
                    )
                );
            }

            return new BrushEntityExportPreview { Entities = entities, Warnings = export.Warnings };
        }
        catch (BrushEntityExportException ex)
        {
            return FromError(ex.Message);
        }
        catch (BrushBuildException ex)
        {
            return FromError(ex.Message);
        }
    }
}

/// <summary>An entity in a <see cref="BrushEntityExportPreview"/>.</summary>
/// <param name="ClassName">The entity's classname</param>
/// <param name="TargetName">The entity's targetname, empty if it has none</param>
/// <param name="Solids">Number of solids, not counting origin brushes</param>
/// <param name="TriggerMakerId">
/// Its Trigger Maker id, empty if the export doesn't give one. It gets a new one each time it's read.
/// </param>
public sealed record PreviewEntity(string ClassName, string TargetName, int Solids, string TriggerMakerId);
