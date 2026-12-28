using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Util;
using Moq;
using NUnit.Framework;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.ViewModels.Editors;
using SerialLoops.ViewModels.Editors.ScenarioCommandEditors;
using SerialLoops.Views.Dialogs;
using SerialLoops.Views.Editors;
using SerialLoops.Views.Editors.ScenarioCommandEditors;
using static HaruhiChokuretsuLib.Archive.Event.ScenarioCommand;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class ScenarioEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private ScenarioItem _scenario;

    [OneTimeSetUp]
    public async Task OneTimeSetup()
    {
        _log = new();
        if (Path.Exists("ui_vals.json"))
        {
            _uiVals = JsonSerializer.Deserialize<UiVals>(await File.ReadAllTextAsync("ui_vals.json"));
        }
        else
        {
            _uiVals = await UiVals.DownloadTestAssets();
        }
    }

    [SetUp]
    public void Setup()
    {
        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        _project = projectMock.Object;
        _project.SetupMockedProperties(_uiVals);
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        int offset = 0;
        grpMock.SetupMockedFile("SYS_PPT_001.BNL", _uiVals.AssetsDirectory, 0xC33, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_001.DNX", _uiVals.AssetsDirectory, 0xC34, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files = [];

        EventFile scenarioFile = new() { Index = 0x244, Name = "SCENARIOS" };
        scenarioFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "SCENARIOS.bin")), 0, _log);
        scenarioFile.InitializeScenarioFile();
        _project.Scenario = scenarioFile.Scenario;
        _project.Evt = new()
        {
            Files =
            [
                scenarioFile,
                .. _project.Scenario.Commands.Where(c => c.Verb == ScenarioVerb.LOAD_SCENE).Select(c => c.Parameter)
                    .Concat(_project.Scenario.Selects.SelectMany(s => s.Activities).Where(a => a is not null)
                        .SelectMany(a => a.Routes).Select(r => (int)r.ScriptIndex))
                    .Distinct().Select(i => new EventFile { Index = i, Name = $"EV{i}S" }),
            ],
        };
        _project.Dat = new()
        {
            Files =
            [
                .. _project.Scenario.Commands.Where(c => c.Verb == ScenarioVerb.PUZZLE_PHASE).Select(c => c.Parameter)
                    .Distinct().Select(i => new DataFile { Index = i, Name = $"SLG{i}S" }),
            ],
        };

        Mock<MainWindowViewModel> windowMock = new() { CallBase = true };
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.Window =
            new() { ConfigurationFactory = configFactory, DataContext = _mainWindowViewModel };
        _mainWindowViewModel.Window.Show();

        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(ScenarioEditorTests);

        _project.Items =
        [
            .. _project.Evt.Files.Where(e => e.Name != "SCENARIOS")
                .Select(e => new ScriptItem(e.Name[..^1]) { Event = e }),
            .. _project.Dat.Files.Select(d => new PuzzleItem(
                new()
                {
                    Index = d.Index,
                    Name = d.Name,
                    Settings = new(new byte[0x48]) { SingularityLayout = 0xC33, SingularityTexture = 0xC34 },
                }, _project, _log)),
            .. _project.Scenario.Selects.Select((s, i) => new GroupSelectionItem(s, i, _project)),
        ];
        _scenario = new(_project.Scenario, _project, _log);
        _project.Items.Add(_scenario);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    private (ScenarioEditorViewModel, ScenarioEditorView, Window) OpenEditor()
    {
        ScenarioEditorViewModel editorVm = new(_scenario, _mainWindowViewModel, _log);
        ScenarioEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        return (editorVm, editor, window);
    }

    private void AssertCommandsMatchScenario(ScenarioEditorViewModel editorVm)
    {
        Assert.That(editorVm.Commands.Select(c => (c.Verb, c.Parameter)),
            Is.EqualTo(_scenario.Scenario.Commands.Select(c => _scenario.GetCommandMacro(c))));
    }

    private void AddCommand(ScenarioEditorViewModel editorVm, ScenarioVerb verb)
    {
        editorVm.AddCommand.Execute(null);
        AddScenarioCommandDialog dialog =
            _mainWindowViewModel.Window.OwnedWindows.OfType<AddScenarioCommandDialog>().First();
        AddScenarioCommandDialogViewModel dialogVm = (AddScenarioCommandDialogViewModel)dialog.DataContext;
        dialogVm!.SelectedVerb = verb;
        dialogVm.CreateCommand.Execute(dialog);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaTest]
    [TestCase(0, ScenarioVerb.NEW_GAME, "1", typeof(ScenarioCommandEditorView))]
    [TestCase(1, ScenarioVerb.LOAD_SCENE, "EV358", typeof(LoadSceneScenarioCommandEditorView))]
    [TestCase(7, ScenarioVerb.PUZZLE_PHASE, "SLG142", typeof(PuzzlePhaseScenarioCommandEditorView))]
    [TestCase(10, ScenarioVerb.ROUTE_SELECT, "Selection 1", typeof(RouteSelectScenarioCommandEditorView))]
    public void ScenarioEditor_SelectedCommandIsDisplayed(int index, ScenarioVerb verb, string parameter,
        Type commandEditorType)
    {
        (ScenarioEditorViewModel editorVm, ScenarioEditorView editor, Window window) = OpenEditor();
        Assert.That(editorVm.Commands, Has.Count.EqualTo(_scenario.Scenario.Commands.Count));

        editorVm.SelectedCommand = editorVm.Commands[index];
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.CommandsBox.SelectedIndex, Is.EqualTo(index));
            Assert.That(editorVm.SelectedCommand.Verb, Is.EqualTo(verb));
            Assert.That(editorVm.SelectedCommand.Parameter, Is.EqualTo(parameter));
            Assert.That(editor.GetVisualDescendants().Any(v => v.GetType() == commandEditorType), Is.True);
            Assert.That(_scenario.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase(9)]
    [TestCase(1)]
    [TestCase(7)]
    [TestCase(10)]
    public void ScenarioEditor_ParameterCanBeChanged(int index)
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[index];
        int initialParameter = _scenario.Scenario.Commands[index].Parameter;

        int newParameter = ChangeParameter(editorVm.CurrentCommandViewModel);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(newParameter, Is.Not.EqualTo(initialParameter));
            Assert.That(_scenario.Scenario.Commands[index].Parameter, Is.EqualTo(newParameter));
            Assert.That(_scenario.UnsavedChanges, Is.True);
        }

        AssertCommandsMatchScenario(editorVm);

        editorVm.UndoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands[index].Parameter, Is.EqualTo(initialParameter));
        AssertCommandsMatchScenario(editorVm);

        editorVm.RedoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands[index].Parameter, Is.EqualTo(newParameter));
        AssertCommandsMatchScenario(editorVm);
    }

    [AvaloniaTest]
    public void ScenarioEditor_LargeParameterIsKeptAfterReselecting()
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[9];
        editorVm.CurrentCommandViewModel.Parameter = 1234;

        editorVm.SelectedCommand = editorVm.Commands[0];
        editorVm.SelectedCommand = editorVm.Commands[9];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.CurrentCommandViewModel.Parameter, Is.EqualTo(1234));
            Assert.That(_scenario.Scenario.Commands[9].Parameter, Is.EqualTo(1234));
        }
    }

    private static int ChangeParameter(ScenarioCommandEditorViewModel commandVm)
    {
        switch (commandVm)
        {
            case LoadSceneScenarioCommandEditorViewModel loadSceneVm:
                loadSceneVm.Scene = loadSceneVm.Scripts.Last();
                return loadSceneVm.Scene.Event.Index;
            case PuzzlePhaseScenarioCommandEditorViewModel puzzlePhaseVm:
                puzzlePhaseVm.Puzzle = puzzlePhaseVm.Puzzles.Last();
                return puzzlePhaseVm.Puzzle.Puzzle.Index;
            case RouteSelectScenarioCommandEditorViewModel routeSelectVm:
                routeSelectVm.GroupSelection = routeSelectVm.GroupSelections.Last();
                return routeSelectVm.GroupSelection.Index;
            default:
                commandVm.Parameter = 50;
                return commandVm.Parameter;
        }
    }

    [AvaloniaTest]
    [TestCase(ScenarioVerb.SAVE)]
    [TestCase(ScenarioVerb.NEW_GAME)]
    [TestCase(ScenarioVerb.LOAD_SCENE)]
    [TestCase(ScenarioVerb.PUZZLE_PHASE)]
    [TestCase(ScenarioVerb.ROUTE_SELECT)]
    public void ScenarioEditor_CommandCanBeAdded(ScenarioVerb verb)
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        ScenarioCommand[] initialCommands = [.. _scenario.Scenario.Commands];
        editorVm.SelectedCommand = editorVm.Commands[5];

        AddCommand(editorVm, verb);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.Scenario.Commands, Has.Count.EqualTo(initialCommands.Length + 1));
            Assert.That(_scenario.Scenario.Commands[6].Verb, Is.EqualTo(verb));
            Assert.That(_scenario.UnsavedChanges, Is.True);
        }

        AssertCommandsMatchScenario(editorVm);

        editorVm.UndoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands, Is.EqualTo(initialCommands));
        AssertCommandsMatchScenario(editorVm);

        editorVm.RedoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands[6].Verb, Is.EqualTo(verb));
        AssertCommandsMatchScenario(editorVm);
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(5)]
    [TestCase(127)]
    public void ScenarioEditor_CommandCanBeDeleted(int index)
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        ScenarioCommand[] initialCommands = [.. _scenario.Scenario.Commands];
        ScenarioCommand[] expectedCommands = [.. initialCommands[..index], .. initialCommands[(index + 1)..]];
        editorVm.SelectedCommand = editorVm.Commands[index];

        editorVm.DeleteCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.Scenario.Commands, Is.EqualTo(expectedCommands));
            Assert.That(_scenario.UnsavedChanges, Is.True);
        }

        AssertCommandsMatchScenario(editorVm);

        editorVm.UndoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands, Is.EqualTo(initialCommands));
        AssertCommandsMatchScenario(editorVm);

        editorVm.RedoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands, Is.EqualTo(expectedCommands));
        AssertCommandsMatchScenario(editorVm);
    }

    [AvaloniaTest]
    [TestCase(5, true, 4)]
    [TestCase(5, false, 6)]
    [TestCase(0, true, 0)]
    [TestCase(127, false, 127)]
    public void ScenarioEditor_CommandCanBeMoved(int index, bool up, int expectedIndex)
    {
        (ScenarioEditorViewModel editorVm, ScenarioEditorView editor, _) = OpenEditor();
        ScenarioCommand[] initialCommands = [.. _scenario.Scenario.Commands];
        PrettyScenarioCommand command = editorVm.Commands[index];
        editorVm.SelectedCommand = command;

        (up ? editorVm.UpCommand : editorVm.DownCommand).Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.Scenario.Commands[expectedIndex], Is.EqualTo(initialCommands[index]));
            Assert.That(_scenario.Scenario.Commands[index], Is.EqualTo(initialCommands[expectedIndex]));
            Assert.That(editorVm.SelectedCommand, Is.EqualTo(command));
            Assert.That(editor.CommandsBox.SelectedIndex, Is.EqualTo(expectedIndex));
            Assert.That(_scenario.UnsavedChanges, Is.EqualTo(index != expectedIndex));
        }

        AssertCommandsMatchScenario(editorVm);

        editorVm.UndoCommand.Execute(null);
        Assert.That(_scenario.Scenario.Commands, Is.EqualTo(initialCommands));
        AssertCommandsMatchScenario(editorVm);
    }

    [AvaloniaTest]
    [TestCase("Add")]
    [TestCase("Delete")]
    [TestCase("Up")]
    [TestCase("Down")]
    public void ScenarioEditor_CorrectCommandIsEditedAfterChangingOrder(string change)
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[5];
        switch (change)
        {
            case "Add":
                AddCommand(editorVm, ScenarioVerb.SAVE);
                editorVm.SelectedCommand = editorVm.Commands[8];
                break;
            case "Delete":
                editorVm.DeleteCommand.Execute(null);
                editorVm.SelectedCommand = editorVm.Commands[8];
                break;
            case "Up":
                editorVm.UpCommand.Execute(null);
                break;
            case "Down":
                editorVm.DownCommand.Execute(null);
                break;
        }

        int index = editorVm.Commands.IndexOf(editorVm.SelectedCommand);
        int newParameter = ChangeParameter(editorVm.CurrentCommandViewModel);
        Assert.That(_scenario.Scenario.Commands[index].Parameter, Is.EqualTo(newParameter));
        AssertCommandsMatchScenario(editorVm);
    }

    [AvaloniaTest]
    [TestCase("Add")]
    [TestCase("Delete")]
    [TestCase("Down")]
    [TestCase("Parameter")]
    public void ScenarioEditor_ChangesAreShownAfterReopening(string change)
    {
        (ScenarioEditorViewModel editorVm, _, Window window) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[5];
        switch (change)
        {
            case "Add":
                AddCommand(editorVm, ScenarioVerb.SAVE);
                break;
            case "Delete":
                editorVm.DeleteCommand.Execute(null);
                break;
            case "Down":
                editorVm.DownCommand.Execute(null);
                break;
            case "Parameter":
                ChangeParameter(editorVm.CurrentCommandViewModel);
                break;
        }

        AssertCommandsMatchScenario(editorVm);
        window.Close();

        (ScenarioEditorViewModel newEditorVm, _, _) = OpenEditor();
        AssertCommandsMatchScenario(newEditorVm);
    }

    [AvaloniaTest]
    [TestCase(true)]
    [TestCase(false)]
    public void ScenarioEditor_ScenarioCanBeCleared(bool confirm)
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        int initialCount = _scenario.Scenario.Commands.Count;

        editorVm.ClearCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        int currentFrame = 0;
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button button = _mainWindowViewModel.Window.GetVisualDescendants().OfType<Button>()
            .First(b => b.IsEffectivelyVisible && b.Content is string content && content == (confirm ? "Yes" : "No"));
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.Commands, Has.Count.EqualTo(confirm ? 0 : initialCount));
            Assert.That(_scenario.Scenario.Commands, Has.Count.EqualTo(confirm ? 0 : initialCount));
            Assert.That(_scenario.UnsavedChanges, Is.EqualTo(confirm));
        }
    }

    [AvaloniaTest]
    public void ScenarioEditor_ClearCannotBeUndone()
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[0];
        editorVm.DeleteCommand.Execute(null);

        editorVm.ClearCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Button button = _mainWindowViewModel.Window.GetVisualDescendants().OfType<Button>()
            .First(b => b.IsEffectivelyVisible && b.Content is "Yes");
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.That(_scenario.Scenario.Commands, Is.Empty);

        editorVm.UndoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.Commands, Is.Empty);
            Assert.That(_scenario.Scenario.Commands, Is.Empty);
        }
    }

    [AvaloniaTest]
    public void ScenarioEditor_ChangesAreSaved()
    {
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[9];
        ChangeParameter(editorVm.CurrentCommandViewModel);
        editorVm.SelectedCommand = editorVm.Commands[1];
        editorVm.DeleteCommand.Execute(null);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(_scenario.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "events", "244.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Does.Contain("SAVE 50"));
                Assert.That(savedSource, Does.Not.Contain("LOAD_SCENE \"EV358S\""));
                Assert.That(savedSource, Does.Contain("LOAD_SCENE \"EV360S\""));
            }
        }
    }

    [AvaloniaTest]
    [TestCase(false)]
    [TestCase(true)]
    public void ScenarioEditor_ScenarioAndGroupSelectionChangesAreSavedTogether(bool scenarioFirst)
    {
        if (scenarioFirst)
        {
            _project.Items.Remove(_scenario);
            _project.Items.Insert(0, _scenario);
        }
        GroupSelectionItem groupSelection = _project.Items.OfType<GroupSelectionItem>().First();
        groupSelection.Selection.Activities.First(a => a is not null).Title = "New Title".GetOriginalString(_project);
        groupSelection.UnsavedChanges = true;
        (ScenarioEditorViewModel editorVm, _, _) = OpenEditor();
        editorVm.SelectedCommand = editorVm.Commands[1];
        editorVm.DeleteCommand.Execute(null);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scenario.UnsavedChanges, Is.False);
            Assert.That(groupSelection.UnsavedChanges, Is.False);
        }
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "events", "244.s"));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Does.Contain("New Title".GetOriginalString(_project).EscapeShiftJIS()));
                Assert.That(savedSource, Does.Not.Contain("LOAD_SCENE \"EV358S\""));
            }
        }
    }
}
