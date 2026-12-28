using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Util;
using Moq;
using NUnit.Framework;
using SerialLoops.Controls;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SkiaSharp;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class GroupSelectionEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private FontFile _fontFile;
    private GraphicsFile _paletteFile;
    private SKBitmap _fontBitmap;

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

        _fontFile = new();
        _fontFile.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "FONT.bin")), 1, _log);

        _paletteFile = new();
        _paletteFile.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "FONT0.DNX")), 2,
            _log);

        _fontBitmap = SKBitmap.Decode(Path.Combine(_uiVals.AssetsDirectory, "ZENFONT.png"));
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _fontBitmap.Dispose();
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
        grpMock.SetupMockedFile("SYS_CMN_B02.DNX", _uiVals.AssetsDirectory, 0xB75, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B22.DNX", _uiVals.AssetsDirectory, 0xB98, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B36.DNX", _uiVals.AssetsDirectory, 0xBAA, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files = [];
        _project.DialogueBitmap = _project.Grp.GetFileByName("SYS_CMN_B02DNX").GetImage(transparentIndex: 0);
        _project.FontMap = _fontFile;
        _project.FontBitmap = _fontBitmap;
        for (int i = 0; i < _project.DialogueColors.Length; i++)
        {
            _project.DialogueColors[i] = _paletteFile.Palette[i * 16 + 15];
            _project.DialogueColorFilters[i] = _project.DialogueColors[i].GetColorFilter();
        }

        EventFile topicFile = new() { Index = 0x245, Name = "TOPICS" };
        topicFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "TOPICS.bin")), 0, _log);
        topicFile.InitializeTopicFile();
        EventFile scenarioFile = new() { Index = 0x244, Name = "SCENARIOS" };
        scenarioFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "SCENARIOS.bin")), 0, _log);
        scenarioFile.InitializeScenarioFile();
        _project.Scenario = scenarioFile.Scenario;
        _project.Evt = new()
        {
            Files =
            [
                scenarioFile,
                .. _project.Scenario.Commands.Where(c => c.Verb == ScenarioCommand.ScenarioVerb.LOAD_SCENE)
                    .Select(c => c.Parameter)
                    .Concat(_project.Scenario.Selects.SelectMany(s => s.Activities).Where(a => a is not null)
                        .SelectMany(a => a.Routes).Select(r => (int)r.ScriptIndex))
                    .Distinct().Select(i => new EventFile { Index = i, Name = $"EV{i}S" }),
            ],
        };
        _project.Dat = new()
        {
            Files =
            [
                .. _project.Scenario.Commands.Where(c => c.Verb == ScenarioCommand.ScenarioVerb.PUZZLE_PHASE)
                    .Select(c => c.Parameter).Distinct().Select(i => new DataFile { Index = i, Name = $"SLG{i}S" }),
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
        _project.Name = nameof(GroupSelectionEditorTests);

        _project.Items =
        [
            .. _project.Evt.Files.Where(e => e.Name != "SCENARIOS")
                .Select(e => new ScriptItem(e.Name[..^1]) { Event = e }),
            .. topicFile.Topics.Select(t => new TopicItem(t, _project)),
            .. _project.Scenario.Selects.Select((s, i) => new GroupSelectionItem(s, i, _project)),
        ];
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    private GroupSelectionItem GetGroupSelection(int index)
    {
        return _project.Items.OfType<GroupSelectionItem>().First(g => g.Index == index);
    }

    private (GroupSelectionEditorViewModel, GroupSelectionEditorView, Window) OpenEditor(
        GroupSelectionItem groupSelection)
    {
        GroupSelectionEditorViewModel editorVm = new(groupSelection, _mainWindowViewModel, _log);
        GroupSelectionEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor, Width = 1280, Height = 1600 };
        window.Show();
        return (editorVm, editor, window);
    }

    private string GetScenarioSource()
    {
        return _project.Scenario.GetSource(new()
        {
            {
                "EVTBIN",
                _project.Evt.GetSourceInclude().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                    .Select(l => new IncludeEntry(l)).ToArray()
            },
            {
                "DATBIN",
                _project.Dat.GetSourceInclude().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                    .Select(l => new IncludeEntry(l)).ToArray()
            },
        }, _log);
    }

    private static void ClickActivity(GroupSelectionEditorView editor, Window window, int position)
    {
        Point activityPoint = editor.FindDescendantOfType<ItemsControl>()!.ContainerFromIndex(position)!
            .TranslatePoint(new(20, 20), window)!.Value;
        window.MouseDown(activityPoint, MouseButton.Left);
        window.MouseUp(activityPoint, MouseButton.Left);
    }

    private static void ReplaceText(Window window, TextBox textBox, string text)
    {
        Assert.That(textBox.Focus(), Is.True);
        textBox.SelectAll();
        window.KeyTextInput(text);
    }

    [AvaloniaTest]
    [TestCase(0, new[] { 0, 1 }, new[] { 0, 1 })]
    [TestCase(1, new[] { 0, 1, 2 }, new[] { 1, 1, 1 })]
    [TestCase(3, new[] { 2, 3 }, new[] { 1, 1 })]
    [TestCase(6, new[] { 0, 1, 2, 3 }, new[] { 2, 0, 0, 1 })]
    public void GroupSelectionEditor_ActivitiesAreDisplayed(int index, int[] activityIndices, int[] iconCounts)
    {
        string initialSource = GetScenarioSource();
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.Activities.Select(a => a.Index), Is.EqualTo(activityIndices));
            Assert.That(editorVm.Activities.Select(a => a.Title), Is.EqualTo(activityIndices
                .Select(i => groupSelection.Selection.Activities[i].Title.GetSubstitutedString(_project))));
            Assert.That(editorVm.Activities.Select(a => a.LockedIcons.Count), Is.EqualTo(iconCounts));
            Assert.That(editorVm.Activities.Select(a => (a.CanvasLeft, a.CanvasTop)).Distinct().Count(),
                Is.EqualTo(activityIndices.Length));
            Assert.That(editor.FindDescendantOfType<ItemsControl>()!.ItemCount, Is.EqualTo(activityIndices.Length));
            Assert.That(editorVm.SelectedActivity, Is.Null);
            Assert.That(groupSelection.UnsavedChanges, Is.False);
            Assert.That(GetScenarioSource(), Is.EqualTo(initialSource));
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(3)]
    [TestCase(6)]
    public void GroupSelectionEditor_ActivitiesCanBeSelected(int index)
    {
        string initialSource = GetScenarioSource();
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        for (int i = 0; i < editorVm.Activities.Count; i++)
        {
            ClickActivity(editor, window, i);
            window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
                TestContext.CurrentContext.Test.Name, ref currentFrame);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(editorVm.SelectedActivity, Is.EqualTo(editorVm.Activities[i]));
                Assert.That(editorVm.Activities.Where(a => a.Selected), Is.EqualTo(new[] { editorVm.Activities[i] }));
                Assert.That(editor.FindDescendantOfType<TextBox>()?.Text, Is.EqualTo(editorVm.Activities[i].Title));
                Assert.That(editor.FutureDescBox.Text, Is.EqualTo(editorVm.Activities[i].FutureDesc));
                Assert.That(editor.PastDescBox.Text, Is.EqualTo(editorVm.Activities[i].PastDesc));
            }
        }
        using (Assert.EnterMultipleScope())
        {
            Assert.That(groupSelection.UnsavedChanges, Is.False);
            Assert.That(GetScenarioSource(), Is.EqualTo(initialSource));
        }
    }

    [AvaloniaTest]
    [TestCase(0, 0)]
    [TestCase(1, 1)]
    [TestCase(3, 1)]
    public void GroupSelectionEditor_RoutesAreDisplayed(int index, int position)
    {
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickActivity(editor, window, position);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ScenarioActivityViewModel activity = editorVm.Activities[position];
        ScenarioRoute[] routes = [.. groupSelection.Selection.Activities[activity.Index].Routes];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(activity.Routes.Select(r => r.Title),
                Is.EqualTo(routes.Select(r => r.Title.GetSubstitutedString(_project))));
            Assert.That(activity.Routes.Select(r => r.Script?.Event.Index),
                Is.EqualTo(routes.Select(r => (int)r.ScriptIndex)));
            Assert.That(activity.Routes.Select(r => r.CharacterIcons.Count),
                Is.EqualTo(routes.Select(r => r.CharactersInvolved.Count)));
            Assert.That(activity.Routes.SelectMany(r => r.KyonlessTopics).Select(t => t.TopicEntry.Id),
                Is.EqualTo(routes.SelectMany(r => r.KyonlessTopics).Where(t => t > 0)));
            Assert.That(editor.GetVisualDescendants().OfType<ItemLink>().Select(l => l.Item),
                Is.EquivalentTo(activity.Routes.Select(r => r.Script)));
        }
    }

    [AvaloniaTest]
    [TestCase(0, 0)]
    [TestCase(3, 1)]
    public void GroupSelectionEditor_ActivityTitleCanBeChanged(int index, int position)
    {
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickActivity(editor, window, position);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ScenarioActivityViewModel activity = editorVm.Activities[position];
        byte[] initialTitlePlate = activity.TitlePlateText.Bytes;
        ReplaceText(window, editor.FindDescendantOfType<TextBox>(), "New Title 1");
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(activity.Title, Is.EqualTo("New Title 1"));
            Assert.That(groupSelection.Selection.Activities[activity.Index].Title, Is.EqualTo("Ｎｅｗ　Ｔｉｔｌｅ　１"));
            Assert.That(activity.TitlePlateText.Bytes, Is.Not.EqualTo(initialTitlePlate));
            Assert.That(groupSelection.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(nameof(ScenarioActivity.FutureDesc))]
    [TestCase(nameof(ScenarioActivity.PastDesc))]
    public void GroupSelectionEditor_DescriptionCanBeChanged(string description)
    {
        GroupSelectionItem groupSelection = GetGroupSelection(0);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickActivity(editor, window, 0);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox descriptionBox = description == nameof(ScenarioActivity.FutureDesc)
            ? editor.FutureDescBox
            : editor.PastDescBox;
        Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage, Is.Null);
        Assert.That(descriptionBox.Focus(), Is.True);
        Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage, Is.Not.Null);
        byte[] initialDescriptionImage = editorVm.SelectedActivity.SelectedDescriptionImage.Bytes;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);

        ReplaceText(window, descriptionBox, "First line.");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyTextInput("Second line.");
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(ScenarioActivity).GetProperty(description)!
                    .GetValue(groupSelection.Selection.Activities[0]),
                Is.EqualTo("Ｆｉｒｓｔ　ｌｉｎｅ．\nＳｅｃｏｎｄ　ｌｉｎｅ．"));
            Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage.Bytes,
                Is.Not.EqualTo(initialDescriptionImage));
            Assert.That(groupSelection.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void GroupSelectionEditor_DescriptionPreviewFollowsFocus()
    {
        GroupSelectionItem groupSelection = GetGroupSelection(0);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickActivity(editor, window, 0);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        editor.FutureDescBox.Focus();
        byte[] futureDescImage = editorVm.SelectedActivity.SelectedDescriptionImage.Bytes;
        editor.PastDescBox.Focus();
        byte[] pastDescImage = editorVm.SelectedActivity.SelectedDescriptionImage.Bytes;
        Assert.That(pastDescImage, Is.Not.EqualTo(futureDescImage));
        editor.FutureDescBox.Focus();
        Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage.Bytes, Is.EqualTo(futureDescImage));

        ClickActivity(editor, window, 1);
        Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage, Is.Null);
        ClickActivity(editor, window, 0);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SelectedActivity.SelectedDescriptionImage, Is.Null);
            Assert.That(groupSelection.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase(0, 0, 0)]
    [TestCase(3, 1, 2)]
    public void GroupSelectionEditor_RouteTitleCanBeChanged(int index, int position, int routeIndex)
    {
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        (GroupSelectionEditorViewModel editorVm, GroupSelectionEditorView editor, Window window) =
            OpenEditor(groupSelection);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickActivity(editor, window, position);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ScenarioActivityViewModel activity = editorVm.Activities[position];
        TextBox routeTitleBox = editor.GetVisualDescendants().OfType<TextBox>()
            .First(t => t.DataContext == activity.Routes[routeIndex]);
        ReplaceText(window, routeTitleBox, "New Route");
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(activity.Routes[routeIndex].Title, Is.EqualTo("New Route"));
            Assert.That(groupSelection.Selection.Activities[activity.Index].Routes[routeIndex].Title,
                Is.EqualTo("Ｎｅｗ　Ｒｏｕｔｅ"));
            Assert.That(groupSelection.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0, 0)]
    [TestCase(3, 1)]
    public void GroupSelectionEditor_ChangesAreSaved(int index, int position)
    {
        GroupSelectionItem groupSelection = GetGroupSelection(index);
        GroupSelectionEditorViewModel editorVm = new(groupSelection, _mainWindowViewModel, _log);
        string initialSource = GetScenarioSource();

        editorVm.Activities[position].Title = "New Title";
        editorVm.Activities[position].FutureDesc = "New future";
        editorVm.Activities[position].PastDesc = "New past";
        editorVm.Activities[position].Routes[0].Title = "New Route";
        string expectedSource = GetScenarioSource();
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(groupSelection.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "events", "244.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(expectedSource));
            }
        }
    }

    [AvaloniaTest]
    public void GroupSelectionEditor_MultipleSelectionChangesAreSaved()
    {
        GroupSelectionItem[] groupSelections = [GetGroupSelection(0), GetGroupSelection(1), GetGroupSelection(3)];
        for (int i = 0; i < groupSelections.Length; i++)
        {
            GroupSelectionEditorViewModel editorVm = new(groupSelections[i], _mainWindowViewModel, _log);
            editorVm.Activities.First(a => a is not null).Title = $"New Title {i}";
        }
        Assert.That(groupSelections.Select(g => g.UnsavedChanges), Has.All.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(groupSelections.Select(g => g.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "events", "244.s"));
            for (int i = 0; i < groupSelections.Length; i++)
            {
                Assert.That(savedSource, Does.Contain($"New Title {i}".GetOriginalString(_project).EscapeShiftJIS()));
            }
        }
    }
}
