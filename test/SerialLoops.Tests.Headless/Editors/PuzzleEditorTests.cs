using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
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
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class PuzzleEditorTests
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
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        int offset = 0;
        grpMock.SetupMockedFile("SL4D0_BG.DNX", _uiVals.AssetsDirectory, 0xB07, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_BOOK.DNX", _uiVals.AssetsDirectory, 0xB09, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_LAY.BNL", _uiVals.AssetsDirectory, 0xB0A, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_OBJ.DNX", _uiVals.AssetsDirectory, 0xB0B, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_BG.DNX", _uiVals.AssetsDirectory, 0x18F, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_BOOK.DNX", _uiVals.AssetsDirectory, 0x190, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_LAY.BNL", _uiVals.AssetsDirectory, 0x191, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_OBJ.DNX", _uiVals.AssetsDirectory, 0x192, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_001.BNL", _uiVals.AssetsDirectory, 0xC33, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_001.DNX", _uiVals.AssetsDirectory, 0xC34, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_004.DNX", _uiVals.AssetsDirectory, 0xC3A, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files =
        [
            _project.Grp.GetFileByIndex(0xC33), _project.Grp.GetFileByIndex(0xC34),
            new() { Index = 0xC35, Name = "SYS_PPT_001BNA" }, _project.Grp.GetFileByIndex(0xC3A),
            new() { Index = 0xC3B, Name = "SYS_PPT_004BNA" },
        ];

        Mock<ArchiveFile<DataFile>> datMock = new();
        DataFile qmaps = new() { Index = 0x07D, Name = "QMAPS" };
        qmaps.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "QMAPS.bin")), 0, _log);
        datMock.SetupFileAccessMocks(qmaps, 0x07D, "QMAPS");
        _project.Dat = datMock.Object;
        _project.Dat.Files = [];
        _project.Evt = new() { Files = [] };

        EventFile topicFile = new() { Index = 0x245, Name = "TOPICS" };
        topicFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "TOPICS.bin")), 0, _log);
        topicFile.InitializeTopicFile();
        MessageInfoFile messInfo = new();
        messInfo.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "MESSINFO.bin")), 0, _log);
        string defaultCharactersJson =
            $"{Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Defaults", "DefaultCharacters")}.en.json";
        _project.Characters = JsonSerializer.Deserialize<Dictionary<int, NameplateProperties>>(
            File.ReadAllText(defaultCharactersJson), Project.SERIALIZER_OPTIONS);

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
        _project.Name = nameof(PuzzleEditorTests);

        _project.Items =
        [
            .. topicFile.Topics.Where(t => t.Type == TopicType.Main).Select(t => new TopicItem(t, _project)),
            .. messInfo.MessageInfos.Where(m => (int)m.Character > 0)
                .Select(m => new CharacterItem(m, _project.Characters[(int)m.Character], _project)),
            GetMapItem("SL4D0", 0x087, 16),
            GetMapItem("BUNN0", 0x005, 1),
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

    private MapItem GetMapItem(string name, int index, int qmapIndex)
    {
        MapFile map = new() { Index = index, Name = $"{name}S" };
        map.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{name}.bin")), 0, _log);
        return new(map, qmapIndex, _project);
    }

    private PuzzleItem GetPuzzleItem(string name, int index)
    {
        PuzzleFile puzzleFile = new() { Index = index, Name = $"{name}S" };
        puzzleFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{name}.bin")), 0, _log);
        PuzzleItem puzzle = new(puzzleFile, _project, _log);
        _project.Items.Add(puzzle);
        return puzzle;
    }

    private string GetPuzzleSource(PuzzleItem puzzle)
    {
        return puzzle.Puzzle.GetSource(new()
        {
            {
                "GRPBIN",
                _project.Grp.GetSourceInclude().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                    .Select(l => new IncludeEntry(l)).ToArray()
            },
        });
    }

    [AvaloniaTest]
    [TestCase("SLG01", 0x08E, 3, null)]
    [TestCase("SLG10", 0x08F, 3, null)]
    [TestCase("SLG40", 0x093, 5, "SL4D0")]
    public void PuzzleEditor_PuzzleIsDisplayed(string name, int index, int topicCount, string mapName)
    {
        PuzzleItem puzzle = GetPuzzleItem(name, index);
        string initialSource = GetPuzzleSource(puzzle);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);

        PuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.Map?.Name, Is.EqualTo(mapName));
            Assert.That(editorVm.AssociatedMainTopics, Has.Count.EqualTo(topicCount));
            Assert.That(editorVm.HaruhiRoutes, Is.EqualTo(puzzle.Puzzle.HaruhiRoutes.Select(r => r.ToString())));
            Assert.That(editor.FindDescendantOfType<Image>()?.Source, Is.Not.Null);
            Assert.That(puzzle.UnsavedChanges, Is.False);
            Assert.That(GetPuzzleSource(puzzle), Is.EqualTo(initialSource));
        }
    }

    [AvaloniaTest]
    [TestCase("SLG01", 0x08E, (Speaker)0, (Speaker)0, (Speaker)0)]
    [TestCase("SLG10", 0x08F, Speaker.MIKURU, Speaker.NAGATO, Speaker.KOIZUMI)]
    [TestCase("SLG40", 0x093, Speaker.UNKNOWN, Speaker.UNKNOWN, Speaker.UNKNOWN)]
    public void PuzzleEditor_CharactersCanBeChanged(string name, int index, Speaker accompanyingCharacter,
        Speaker powerCharacter1, Speaker powerCharacter2)
    {
        PuzzleItem puzzle = GetPuzzleItem(name, index);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.AccompanyingCharacter.Character?.MessageInfo.Character ?? 0,
                Is.EqualTo(accompanyingCharacter));
            Assert.That(editorVm.PowerCharacter1.Character?.MessageInfo.Character ?? 0, Is.EqualTo(powerCharacter1));
            Assert.That(editorVm.PowerCharacter2.Character?.MessageInfo.Character ?? 0, Is.EqualTo(powerCharacter2));
        }

        foreach (CharacterFilter character in editorVm.Characters)
        {
            Speaker speaker = character.Character?.MessageInfo.Character ?? 0;
            editorVm.AccompanyingCharacter = character;
            editorVm.PowerCharacter1 = character;
            editorVm.PowerCharacter2 = character;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(puzzle.Puzzle.Settings.AccompanyingCharacter, Is.EqualTo(speaker));
                Assert.That(puzzle.Puzzle.Settings.PowerCharacter1, Is.EqualTo(speaker));
                Assert.That(puzzle.Puzzle.Settings.PowerCharacter2, Is.EqualTo(speaker));
                Assert.That(puzzle.UnsavedChanges, Is.True);
            }
        }
    }

    [AvaloniaTest]
    [TestCase(0, nameof(PuzzleSettings.BaseTime), 300)]
    [TestCase(1, nameof(PuzzleSettings.NumSingularities), 16)]
    [TestCase(2, nameof(PuzzleSettings.Unknown04), 800)]
    [TestCase(2, nameof(PuzzleSettings.Unknown04), 1500)]
    [TestCase(3, nameof(PuzzleSettings.TopicSet), 8)]
    [TestCase(4, nameof(PuzzleSettings.Unknown15), 4375)]
    [TestCase(5, nameof(PuzzleSettings.Unknown16), 4376)]
    [TestCase(6, nameof(PuzzleSettings.Unknown17), 144)]
    public void PuzzleEditor_SettingsCanBeChanged(int boxIndex, string setting, int newValue)
    {
        PuzzleItem puzzle = GetPuzzleItem("SLG10", 0x08F);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);

        PuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox settingBox = editor.GetVisualDescendants().OfType<NumericUpDown>().ElementAt(boxIndex)
            .FindDescendantOfType<TextBox>();
        Assert.That(settingBox, Is.Not.Null);
        Assert.That(settingBox.Focus(), Is.True);
        settingBox.SelectAll();
        window.KeyTextInput($"{newValue}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(PuzzleSettings).GetProperty(setting)!.GetValue(puzzle.Puzzle.Settings),
                Is.EqualTo(newValue));
            Assert.That(puzzle.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0, nameof(PuzzleSettings.BaseTime), 255)]
    [TestCase(4, nameof(PuzzleSettings.Unknown15), 4365)]
    public void PuzzleEditor_LastDigitOfSettingCanBeChanged(int boxIndex, string setting, int newValue)
    {
        PuzzleItem puzzle = GetPuzzleItem("SLG10", 0x08F);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);

        PuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox settingBox = editor.GetVisualDescendants().OfType<NumericUpDown>().ElementAt(boxIndex)
            .FindDescendantOfType<TextBox>();
        Assert.That(settingBox, Is.Not.Null);
        Assert.That(settingBox.Focus(), Is.True);
        window.KeyPressQwerty(PhysicalKey.End, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        window.KeyTextInput($"{newValue % 10}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(typeof(PuzzleSettings).GetProperty(setting)!.GetValue(puzzle.Puzzle.Settings),
            Is.EqualTo(newValue));
    }

    [AvaloniaTest]
    [TestCase("SLG01", 0x08E, true)]
    [TestCase("SLG10", 0x08F, false)]
    public void PuzzleEditor_ContinueOnFailureCanBeToggled(string name, int index, bool initialValue)
    {
        PuzzleItem puzzle = GetPuzzleItem(name, index);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);

        PuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        CheckBox continueOnFailureBox = editor.FindDescendantOfType<CheckBox>();
        Assert.That(continueOnFailureBox, Is.Not.Null);
        Assert.That(continueOnFailureBox.IsChecked, Is.EqualTo(initialValue));
        continueOnFailureBox.IsChecked = !initialValue;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(puzzle.Puzzle.Settings.ContinueOnFailure, Is.EqualTo(!initialValue));
            Assert.That(puzzle.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void PuzzleEditor_MapCanBeChanged()
    {
        PuzzleItem puzzle = GetPuzzleItem("SLG40", 0x093);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);
        MapItem newMap = (MapItem)_project.Items.First(i => i.Name == "BUNN0");

        editorVm.Map = newMap;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(puzzle.Puzzle.Settings.MapId, Is.EqualTo(newMap.QmapIndex));
            Assert.That(puzzle.UnsavedChanges, Is.True);
        }

        PuzzleEditorViewModel newEditorVm = new(puzzle, _mainWindowViewModel, _log);
        Assert.That(newEditorVm.Map, Is.EqualTo(newMap));
    }

    [AvaloniaTest]
    [TestCase("SLG01", 0x08E)]
    [TestCase("SLG10", 0x08F)]
    [TestCase("SLG40", 0x093)]
    public void PuzzleEditor_ChangesAreSaved(string name, int index)
    {
        PuzzleItem puzzle = GetPuzzleItem(name, index);
        PuzzleEditorViewModel editorVm = new(puzzle, _mainWindowViewModel, _log);
        string initialSource = GetPuzzleSource(puzzle);

        editorVm.BaseTime = 123;
        editorVm.AccompanyingCharacter = editorVm.Characters[2];
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(puzzle.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "data", $"{index:X3}.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(GetPuzzleSource(puzzle)));
                Assert.That(savedSource, Does.Contain(".word 123"));
            }
        }
    }
}
