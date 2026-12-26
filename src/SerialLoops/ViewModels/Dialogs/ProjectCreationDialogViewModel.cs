using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using HaruhiChokuretsuLib.Util;
using MsBox.Avalonia.Enums;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using SerialLoops.Assets;
using SerialLoops.Lib;
using SerialLoops.Lib.Util;
using SerialLoops.Utility;
using SerialLoops.Views.Dialogs;

namespace SerialLoops.ViewModels.Dialogs;

public partial class ProjectCreationDialogViewModel : ViewModelBase
{
    private readonly ILogger _log;
    private readonly MainWindowViewModel _mainWindow;
    private readonly ConfigUser _configUser;

    public static ObservableCollection<LocalizedLanguage> Languages =>
    [
        new("en", Strings.LanguageEnglish, "85F5D0109238AA9016388A049C557F821FB01B7C"),
        new("ja", Strings.LanguageJapanese, "81D5C6316DBCEF9F4C51984ADCAAE171124EBB08"),
        new("zh-Hans", Strings.LanguageChineseSimplified, ""),
        new("it", Strings.LanguageItalian, ""),
        new("ru", Strings.LanguageRussian, ""),
        new("es", Strings.LanguageSpanish, ""),
        new("pt-BR", Strings.LanguagePtBr, ""),
        new("fr", Strings.LanguageFrench, ""),
        new("de", Strings.LanguageGerman, ""),
        new("el", Strings.LanguageGreek, ""),
    ];

    public string ProjectName { get; set; }
    [Reactive] public partial LocalizedLanguage SelectedLanguage { get; set; } = Languages[0];
    [Reactive]
    public partial string RomPath { get; set; } = Strings.ProjectCreationNoRomSelected;

    public bool Migrate { get; set; }

    public string Title => Migrate ? Strings.MenuMigrateProject : Strings.ProjectCreationCreateNewProjectTitle;
    public string ButtonText => Migrate ? Strings.ProjectMigrateMigrateButton : Strings.ProjectCreateButtonLabel;

    public ICommand PickRomCommand { get; set; }
    public ICommand CreateCommand { get; set; }
    public ICommand CancelCommand { get; set; }

    public ProjectCreationDialogViewModel(ConfigUser configUser, MainWindowViewModel mainWindow, ILogger log, bool migrate = false)
    {
        _log = log;
        _mainWindow = mainWindow;
        _configUser = configUser;
        Migrate = migrate;
        PickRomCommand = ReactiveCommand.CreateFromTask(PickRom);
        CreateCommand = Migrate ? ReactiveCommand.Create<ProjectCreationDialog>(dialog => dialog.Close((RomPath, SelectedLanguage.Code))) : ReactiveCommand.CreateFromTask<ProjectCreationDialog>(CreateProject);
        CancelCommand = ReactiveCommand.Create<ProjectCreationDialog>((dialog) => dialog.Close());
    }

    private async Task PickRom()
    {
        IStorageFile rom = await _mainWindow.Window.ShowOpenFilePickerAsync(Strings.RomOpenFileDialogTitle, [new(Strings.ProjectCreationChokuretsuROMLabel) { Patterns = ["*.nds"] }]);
        if (rom is not null)
        {
            RomPath = rom.Path.LocalPath;
            string hash = string.Join("", SHA1.HashData(await File.ReadAllBytesAsync(RomPath)).Select(b => $"{b:X2}"));
            LocalizedLanguage knownLang =
                Languages.FirstOrDefault(l => l.Hash.Equals(hash, StringComparison.OrdinalIgnoreCase));
            if (knownLang is not null)
            {
                SelectedLanguage = knownLang;
            }
        }
    }

    private async Task CreateProject(ProjectCreationDialog dialog)
    {
        if (string.IsNullOrEmpty(RomPath) || RomPath.Equals(Strings.ProjectCreationNoRomSelected))
        {
            await dialog.ShowMessageBoxAsync(Strings.ProjectCreationWarning, Strings.ProjectCreationNoROMSelectedMessage, ButtonEnum.Ok, Icon.Warning, _log);
        }
        else if (string.IsNullOrWhiteSpace(ProjectName))
        {
            await dialog.ShowMessageBoxAsync(Strings.ProjectCreationWarning, Strings.ProjectCreationNoNameMessage, ButtonEnum.Ok, Icon.Warning, _log);
        }
        else
        {
            Project newProject = new(ProjectName, SelectedLanguage.Code, _configUser, Strings.ResourceManager.GetString, _log);
            ProgressDialogViewModel tracker = new(Strings.ProjectCreationProgressMessage);
            tracker.InitializeTasks(() =>
            {
                ((IProgressTracker)tracker).Focus(Strings.ProjectCreationProgressMessage, 1);
                Lib.IO.OpenRom(newProject, RomPath, _log, tracker);
                tracker.Finished++;
                newProject.Load(_configUser, _log, tracker);
                newProject.SetBaseRomHash(RomPath);
                newProject.Save(_log);
            }, () => dialog.Close(newProject));
            await new ProgressDialog { DataContext = tracker }.ShowDialog(dialog);
        }
    }
}

public record LocalizedLanguage(string Code, string Name, string Hash);
