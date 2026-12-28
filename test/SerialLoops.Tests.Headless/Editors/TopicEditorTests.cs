using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive.Event;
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

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class TopicEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;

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
        _project.Grp = new() { Files = [] };
        _project.Evt = new() { Files = [] };
        _project.Dat = new() { Files = [] };
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

        _project.TopicFile = new() { Index = 0x245, Name = "TOPICS" };
        _project.TopicFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "TOPICS.bin")), 0, _log);
        _project.TopicFile.InitializeTopicFile();

        Mock<MainWindowViewModel> windowMock = new() { CallBase = true };
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.Window = new() { ConfigurationFactory = configFactory, DataContext = _mainWindowViewModel };
        _mainWindowViewModel.Window.Show();

        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(TopicEditorTests);

        _project.Items =
        [
            new ScriptItem("CH01") { Event = new() { Index = 93, Name = "CH01S" } },
            new ScriptItem("CA01") { Event = new() { Index = 2, Name = "CA01S" } },
            new ScriptItem("MT01") { Event = new() { Index = 538, Name = "MT01S" } },
            new ScriptItem("MT30") { Event = new() { Index = 567, Name = "MT30S" } },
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

    private TopicItem GetTopicItem(int id)
    {
        Topic topic = _project.TopicFile.Topics.First(t => t.Id == id);
        TopicItem topicItem = new(topic, _project);
        if (topic.Type == TopicType.Main)
        {
            topicItem.HiddenMainTopic =
                _project.TopicFile.Topics.FirstOrDefault(t => t.Type == TopicType.Main && t.Id == id + 40);
        }
        _project.Items.Add(topicItem);
        return topicItem;
    }

    [AvaloniaTest]
    [TestCase(122, "Main")]
    [TestCase(145, "Main, Puzzle Phase Group 7")]
    [TestCase(154, "Main, Puzzle Phase Group 8")]
    [TestCase(191, "Main, No Hidden Topic")]
    [TestCase(202, "Haruhi")]
    [TestCase(302, "Character")]
    [TestCase(602, "Sub")]
    public void TopicEditor_OpeningTopicDoesNotChangeIt(int id, string type)
    {
        TopicItem topic = GetTopicItem(id);
        string initialSource = _project.TopicFile.GetSource([]);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);

        TopicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic.UnsavedChanges, Is.False);
            Assert.That(_project.TopicFile.GetSource([]), Is.EqualTo(initialSource));
        }
    }

    [AvaloniaTest]
    [TestCase(122, "Main")]
    [TestCase(202, "Haruhi")]
    [TestCase(602, "Sub")]
    public void TopicEditor_TitleCanBeChanged(int id, string type)
    {
        TopicItem topic = GetTopicItem(id);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);

        TopicEditorView editor = new() { DataContext = editorVm };
        string newTitle = "Test Topic";

        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox titleBox = editor.FindDescendantOfType<TextBox>();
        Assert.That(titleBox, Is.Not.Null);
        Assert.That(titleBox.Text, Is.EqualTo(topic.TopicEntry.Title.GetSubstitutedString(_project)));
        Assert.That(titleBox.Focus(), Is.True);
        titleBox.SelectAll();
        window.KeyTextInput(newTitle);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(titleBox.Text, Is.EqualTo(newTitle));
            Assert.That(topic.TopicEntry.Title, Is.EqualTo(newTitle.GetOriginalString(_project)));
            Assert.That(topic.DisplayName, Is.EqualTo($"{id - 1} - {newTitle}"));
            Assert.That(topic.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(122, "MT01", "Main")]
    [TestCase(191, "MT30", "Main, No Hidden Topic")]
    [TestCase(202, "CH01", "Haruhi")]
    [TestCase(302, "CA01", "Character")]
    public void TopicEditor_AssociatedScriptCanBeChanged(int id, string scriptName, string type)
    {
        TopicItem topic = GetTopicItem(id);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);
        Assert.That(editorVm.AssociatedScript.Name, Is.EqualTo(scriptName));

        ScriptItem newScript = editorVm.Scripts.First(s => s.Name != scriptName);
        Assert.DoesNotThrow(() => editorVm.AssociatedScript = newScript);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((topic.HiddenMainTopic ?? topic.TopicEntry).EventIndex, Is.EqualTo(newScript.Event.Index));
            Assert.That(topic.UnsavedChanges, Is.True);
        }

        TopicEditorViewModel newEditorVm = new(topic, _mainWindowViewModel, _log);
        Assert.That(newEditorVm.AssociatedScript, Is.EqualTo(newScript));
    }

    [AvaloniaTest]
    [TestCase(122, true, "Main")]
    [TestCase(202, true, "Haruhi")]
    [TestCase(302, true, "Character")]
    [TestCase(602, false, "Sub")]
    public void TopicEditor_AssociatedScriptNotVisibleOnSubTopics(int id, bool visible, string type)
    {
        TopicItem topic = GetTopicItem(id);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);

        TopicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(editor.GetVisualDescendants().OfType<ItemLink>().Any(l => l.IsEffectivelyVisible),
            Is.EqualTo(visible));
    }

    [AvaloniaTest]
    [TestCase(3)]
    [TestCase(6)]
    [TestCase(8)]
    public void TopicEditor_PuzzlePhaseGroupCanBeChanged(int puzzlePhaseGroup)
    {
        TopicItem topic = GetTopicItem(202);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);

        TopicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox puzzlePhaseGroupBox = editor.FindDescendantOfType<NumericUpDown>().FindDescendantOfType<TextBox>();
        Assert.That(puzzlePhaseGroupBox, Is.Not.Null);
        Assert.That(puzzlePhaseGroupBox.Focus(), Is.True);
        puzzlePhaseGroupBox.SelectAll();
        window.KeyTextInput($"{puzzlePhaseGroup}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic.TopicEntry.PuzzlePhaseGroup, Is.EqualTo(puzzlePhaseGroup));
            Assert.That(topic.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void TopicEditor_TimesAreCalculatedFromPercentages()
    {
        TopicItem topic = GetTopicItem(202);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.KyonTime, Is.EqualTo(72));
            Assert.That(editorVm.MikuruTime, Is.EqualTo(90));
            Assert.That(editorVm.NagatoTime, Is.EqualTo(60));
            Assert.That(editorVm.KoizumiTime, Is.EqualTo(48));
        }

        editorVm.BaseTimeGain = 200;
        editorVm.KyonTimePercentage = 50;
        editorVm.MikuruTimePercentage = 75;
        editorVm.NagatoTimePercentage = 125;
        editorVm.KoizumiTimePercentage = 200;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.KyonTime, Is.EqualTo(100));
            Assert.That(editorVm.MikuruTime, Is.EqualTo(150));
            Assert.That(editorVm.NagatoTime, Is.EqualTo(250));
            Assert.That(editorVm.KoizumiTime, Is.EqualTo(400));
            Assert.That(topic.TopicEntry.BaseTimeGain, Is.EqualTo(200));
            Assert.That(topic.TopicEntry.KyonTimePercentage, Is.EqualTo(50));
            Assert.That(topic.TopicEntry.MikuruTimePercentage, Is.EqualTo(75));
            Assert.That(topic.TopicEntry.NagatoTimePercentage, Is.EqualTo(125));
            Assert.That(topic.TopicEntry.KoizumiTimePercentage, Is.EqualTo(200));
            Assert.That(topic.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void TopicEditor_ChangesCanBeUndoneAndRedone()
    {
        TopicItem topic = GetTopicItem(202);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);
        byte initialEpisodeGroup = topic.TopicEntry.EpisodeGroup;
        short initialBaseTimeGain = topic.TopicEntry.BaseTimeGain;

        editorVm.EpisodeGroup = 3;
        editorVm.BaseTimeGain = 200;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic.TopicEntry.EpisodeGroup, Is.EqualTo(4));
            Assert.That(topic.TopicEntry.BaseTimeGain, Is.EqualTo(200));
        }

        editorVm.UndoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic.TopicEntry.EpisodeGroup, Is.EqualTo(4));
            Assert.That(topic.TopicEntry.BaseTimeGain, Is.EqualTo(initialBaseTimeGain));
        }

        editorVm.UndoCommand.Execute(null);
        Assert.That(topic.TopicEntry.EpisodeGroup, Is.EqualTo(initialEpisodeGroup));

        editorVm.RedoCommand.Execute(null);
        editorVm.RedoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(topic.TopicEntry.EpisodeGroup, Is.EqualTo(4));
            Assert.That(topic.TopicEntry.BaseTimeGain, Is.EqualTo(200));
        }
    }

    [AvaloniaTest]
    public void TopicEditor_ChangesAreSaved()
    {
        TopicItem topic = GetTopicItem(202);
        TopicEditorViewModel editorVm = new(topic, _mainWindowViewModel, _log);
        string initialSource = _project.TopicFile.GetSource([]);

        editorVm.Title = "Test Topic";
        editorVm.BaseTimeGain = 200;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(topic.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "events", "245.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(_project.TopicFile.GetSource([])));
            }
        }
    }

    [AvaloniaTest]
    [TestCase(new[] { 202, 302 }, "Haruhi and Character")]
    [TestCase(new[] { 122, 202, 302, 602 }, "One of Each Type")]
    [TestCase(new[] { 122, 145, 154, 191 }, "All Main")]
    public void TopicEditor_MultipleTopicChangesAreSaved(int[] ids, string topicTypes)
    {
        TopicItem[] topics = ids.Select(GetTopicItem).ToArray();
        TopicEditorViewModel[] editorVms =
            topics.Select(t => new TopicEditorViewModel(t, _mainWindowViewModel, _log)).ToArray();
        TopicItem unchangedTopic = GetTopicItem(203);
        string unchangedTitle = unchangedTopic.TopicEntry.Title;

        for (int i = 0; i < topics.Length; i++)
        {
            editorVms[i].Title = $"Test Topic {i}";
            editorVms[i].BaseTimeGain = (short)(200 + i);
        }
        Assert.That(topics.Select(t => t.UnsavedChanges), Has.All.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(topics.Select(t => t.UnsavedChanges), Has.All.False);
            Assert.That(topics.Select(t => (int)t.TopicEntry.BaseTimeGain),
                Is.EqualTo(Enumerable.Range(200, topics.Length)));
            Assert.That(unchangedTopic.TopicEntry.Title, Is.EqualTo(unchangedTitle));
        }
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "events", "245.s"));
            using (Assert.EnterMultipleScope())
            {
                for (int i = 0; i < topics.Length; i++)
                {
                    Assert.That(savedSource,
                        Does.Contain($"Test Topic {i}".GetOriginalString(_project).EscapeShiftJIS()));
                }
                Assert.That(savedSource, Is.EqualTo(_project.TopicFile.GetSource([])));
            }
        }
    }

    [AvaloniaTest]
    public void TopicEditor_ConsecutiveSavesKeepEarlierChanges()
    {
        TopicItem[] topics = [GetTopicItem(202), GetTopicItem(302)];
        for (int i = 0; i < topics.Length; i++)
        {
            TopicEditorViewModel editorVm = new(topics[i], _mainWindowViewModel, _log) { Title = $"Test Topic {i}" };
            _mainWindowViewModel.SaveProjectCommand.Execute(null);
            Assert.That(editorVm.Title, Is.EqualTo($"Test Topic {i}"));
        }

        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "events", "245.s"));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Does.Contain("Test Topic 0".GetOriginalString(_project).EscapeShiftJIS()));
                Assert.That(savedSource, Does.Contain("Test Topic 1".GetOriginalString(_project).EscapeShiftJIS()));
            }
        }
    }
}
