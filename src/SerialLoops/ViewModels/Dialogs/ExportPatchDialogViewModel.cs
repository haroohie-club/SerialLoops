using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Platform.Storage;
using HaruhiChokuretsuLib.Util;
using MsBox.Avalonia.Enums;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using SerialLoops.Assets;
using SerialLoops.Lib;
using SerialLoops.Utility;
using SerialLoops.Views.Dialogs;

namespace SerialLoops.ViewModels.Dialogs;

public partial class ExportPatchDialogViewModel : ViewModelBase
{
    private readonly Project _project;
    private readonly ILogger _log;
    private const string ExpectedHash = "81D5C6316DBCEF9F4C51984ADCAAE171124EBB08";

    [Reactive]
    public partial string RomPath { get; set; }
    [Reactive]
    public partial string BaseRomHash { get; set; }
    [Reactive]
    public partial string MatchSvgPath { get; set; }
    [Reactive]
    public partial string XDeltaPath { get; set; }

    public string ExpectedRomHashString { get; } = string.Format(Strings.ExpectedRomHashLabel, ExpectedHash);

    public ICommand OpenRomCommand { get; }
    public ICommand SelectXdeltaPathCommand { get; }
    public ICommand CreateCommand { get; }
    public ICommand CancelCommand { get; }

    public ExportPatchDialogViewModel(Project project, ILogger log)
    {
        _project = project;
        _log = log;

        OpenRomCommand = ReactiveCommand.CreateFromTask<ExportPatchDialog>(OpenRom);
        SelectXdeltaPathCommand = ReactiveCommand.CreateFromTask<ExportPatchDialog>(SelectXDeltaPath);
        CreateCommand = ReactiveCommand.CreateFromTask<ExportPatchDialog>(CreateXDelta);
        CancelCommand = ReactiveCommand.Create<ExportPatchDialog>(dialog => dialog.Close());
    }

    private async Task OpenRom(ExportPatchDialog dialog)
    {
        string romPath =
            (await dialog.ShowOpenFilePickerAsync(Strings.ExportPatchSelectBaseRom,
                [new(Strings.FiletypeNdsRom) { Patterns = ["*.nds"] }]))?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(romPath))
        {
            RomPath = romPath;
            BaseRomHash = string.Join("", SHA1.HashData(await File.ReadAllBytesAsync(romPath)).Select(b => $"{b:X2}"));
            MatchSvgPath = BaseRomHash.Equals(ExpectedHash) ? string.Empty : // I'd like to have a green checkmark here
                "avares://SerialLooops/Assets/Icons/Warning.svg"; // Ideally this would be a red X ?
        }
    }

    private async Task SelectXDeltaPath(ExportPatchDialog dialog)
    {
        string xDeltaPath = (await dialog.ShowSaveFilePickerAsync(Strings.FiletypeXdelta,
            [new(Strings.FiletypeXdelta) { Patterns = ["*.xdelta"] }], $"{_project.Name}.xdelta"))?.TryGetLocalPath();
        if (!string.IsNullOrEmpty(xDeltaPath))
        {
            XDeltaPath = xDeltaPath;
        }
    }

    private async Task CreateXDelta(ExportPatchDialog dialog)
    {
        if (string.IsNullOrEmpty(RomPath))
        {
            await dialog.ShowMessageBoxAsync(Strings.ExportPatchNoBaseRomSelected,
                Strings.ExportPatchSelectBaseRomMessage, ButtonEnum.Ok,
                Icon.Warning, _log);
            return;
        }
        if (string.IsNullOrEmpty(XDeltaPath))
        {
            await dialog.ShowMessageBoxAsync(Strings.ExportPatchNoXdeltaSelected,
                Strings.ExportPatchNoXdeltaMessage, ButtonEnum.Ok,
                Icon.Warning, _log);
            return;
        }

        ProgressDialogViewModel tracker = new(Strings.ExportPatchProgressMessage);
        tracker.InitializeTasks(
            () => Patch.CreatePatch(RomPath, Path.Combine(_project.MainDirectory, $"{_project.Name}.nds"),
                XDeltaPath, _log),
            () => { });
        try
        {
            await new ProgressDialog { DataContext = tracker }.ShowDialog(dialog);
            await dialog.ShowMessageBoxAsync(Strings.ExportPatchSuccessMessageTitle, Strings.MessageBoxTitleSuccessGeneric, ButtonEnum.Ok, Icon.Success,
                _log);
        }
        catch (Exception ex)
        {
            _log.LogException(Strings.ErrorFailedCreatingXdelta, ex);
        }

        dialog.Close();
    }
}
