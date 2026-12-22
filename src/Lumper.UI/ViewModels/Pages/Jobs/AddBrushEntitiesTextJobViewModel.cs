namespace Lumper.UI.ViewModels.Pages.Jobs;

using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.Jobs;
using Lumper.UI.Views.Pages.Jobs;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

public sealed class AddBrushEntitiesTextJobViewModel : AddBrushEntitiesJobViewModel
{
    public override AddBrushEntitiesTextJob Job { get; }

    [Reactive]
    public string? Config { get; set; }

    public AddBrushEntitiesTextJobViewModel(AddBrushEntitiesTextJob job)
        : base(job)
    {
        RegisterView<AddBrushEntitiesTextJobViewModel, AddBrushEntitiesTextJobView>();

        Job = job;
        Config = job.Config;
        this.WhenAnyValue(x => x.Config).BindTo(this, x => x.Job.Config);

        ConnectPreview(this.WhenAnyValue(x => x.Config), BrushEntityExportPreview.FromText);
    }
}
