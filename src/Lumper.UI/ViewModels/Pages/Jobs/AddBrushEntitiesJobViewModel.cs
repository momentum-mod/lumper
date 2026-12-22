namespace Lumper.UI.ViewModels.Pages.Jobs;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Linq;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.Jobs;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

/// <summary>Shared by the brush entity jobs: the dry run option and a live preview of the export.</summary>
public abstract class AddBrushEntitiesJobViewModel : JobViewModel
{
    [Reactive]
    public bool DryRun { get; set; }

    [ObservableAsProperty]
    public BrushEntityExportPreview? Preview { get; }

    [ObservableAsProperty]
    public string? Summary { get; }

    [ObservableAsProperty]
    public string? WarningText { get; }

    protected AddBrushEntitiesJobViewModel(AddBrushEntitiesJob job)
        : base(job)
    {
        DryRun = job.DryRun;
        this.WhenAnyValue(x => x.DryRun).Subscribe(x => job.DryRun = x);
    }

    /// <summary>Update the preview whenever the export changes.</summary>
    /// <param name="source">The export's text or path</param>
    /// <param name="read">Makes the preview from it, on a background thread</param>
    protected void ConnectPreview(IObservable<string?> source, Func<string?, BrushEntityExportPreview> read)
    {
        IObservable<BrushEntityExportPreview> previews = source
            .Throttle(TimeSpan.FromMilliseconds(100), RxApp.TaskpoolScheduler)
            .Select(read)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Publish()
            .RefCount(3);

        previews.ToPropertyEx(this, x => x.Preview);
        previews.Select(Summarize).ToPropertyEx(this, x => x.Summary);
        previews
            .Select(x => x.Warnings.Count > 0 ? string.Join(Environment.NewLine, x.Warnings) : null)
            .ToPropertyEx(this, x => x.WarningText);
    }

    private static string Summarize(BrushEntityExportPreview preview)
    {
        if (preview.Error is not null)
            return "Invalid export!";

        IReadOnlyList<PreviewEntity> entities = preview.Entities;
        return entities.Count == 0
            ? "No brush entities"
            : $"{Count(entities.Count, "brush entity", "brush entities")}, "
                + Count(entities.Sum(x => x.Solids), "solid", "solids");
    }

    private static string Count(int count, string one, string many)
    {
        return $"{count} {(count == 1 ? one : many)}";
    }
}
