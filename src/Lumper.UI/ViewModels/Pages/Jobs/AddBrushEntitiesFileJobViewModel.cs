namespace Lumper.UI.ViewModels.Pages.Jobs;

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Lumper.Lib.BrushEntities.Export;
using Lumper.Lib.Jobs;
using Lumper.UI.Views.Pages.Jobs;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;

public sealed class AddBrushEntitiesFileJobViewModel : AddBrushEntitiesJobViewModel
{
    public override AddBrushEntitiesFileJob Job { get; }

    [Reactive]
    public string? ConfigPath { get; set; }

    [Reactive]
    private int ReloadCount { get; set; }

    public AddBrushEntitiesFileJobViewModel(AddBrushEntitiesFileJob job)
        : base(job)
    {
        RegisterView<AddBrushEntitiesFileJobViewModel, AddBrushEntitiesFileJobView>();

        Job = job;
        ConfigPath = job.ConfigPath;
        this.WhenAnyValue(x => x.ConfigPath).BindTo(this, x => x.Job.ConfigPath);

        ConnectPreview(this.WhenAnyValue(x => x.ConfigPath, x => x.ReloadCount, (path, _) => path), ReadPreview);
    }

    /// <summary>Update the preview from the file, which may have changed since it was read.</summary>
    public void Reload()
    {
        ReloadCount++;
    }

    public async Task ShowFilePickerDialog()
    {
        IReadOnlyList<IStorageFile> result = await Program.MainWindow.StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "Pick Brush Entity Export",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Brush Entity Export") { Patterns = ["*.vmf", "*.txt"] },
                    new FilePickerFileType("All Files") { Patterns = ["*"] },
                ],
            }
        );

        if (result.Count == 0)
            return;

        ConfigPath = result[0].Path.LocalPath;
        Reload();
    }

    private static BrushEntityExportPreview ReadPreview(string? path)
    {
        if (string.IsNullOrEmpty(path))
            return BrushEntityExportPreview.FromText(null);

        try
        {
            return BrushEntityExportPreview.FromText(File.ReadAllText(path));
        }
        catch (Exception ex)
            when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return BrushEntityExportPreview.FromError(ex.Message);
        }
    }
}
