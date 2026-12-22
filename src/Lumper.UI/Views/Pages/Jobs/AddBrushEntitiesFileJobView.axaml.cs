namespace Lumper.UI.Views.Pages.Jobs;

using Avalonia.ReactiveUI;
using Lumper.UI.ViewModels.Pages.Jobs;
using ReactiveUI;

public partial class AddBrushEntitiesFileJobView : ReactiveUserControl<AddBrushEntitiesFileJobViewModel>
{
    public AddBrushEntitiesFileJobView()
    {
        InitializeComponent();

        this.WhenActivated(_ => ViewModel?.Reload());
    }
}
