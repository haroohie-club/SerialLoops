using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Save;
using Moq;
using NUnit.Framework;
using SerialLoops.Assets;
using SerialLoops.Controls;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.SaveFile;
using SerialLoops.Lib.Util;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Controls;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Dialogs;
using SerialLoops.Views.Editors;
using SkiaSharp;
using static HaruhiChokuretsuLib.Archive.Event.EventFile;
using GameSaveFile = HaruhiChokuretsuLib.Save.SaveFile;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class SaveEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private SaveItem _save;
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
        grpMock.SetupGrpMock(_uiVals.AssetsDirectory, _log);
        grpMock.SetupMockedFile("BG_ROUD0_128.DNX", _uiVals.AssetsDirectory, 0x0AF, _log, ref offset);
        grpMock.SetupMockedFile("BG_ROUD0_64.DNX", _uiVals.AssetsDirectory, 0x0B0, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_BL.BNA", _uiVals.AssetsDirectory, 0x5ED, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_BL.DNX", _uiVals.AssetsDirectory, 0x5EE, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B02.DNX", _uiVals.AssetsDirectory, 0xB75, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B38.DNX", _uiVals.AssetsDirectory, 0xBAE, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B46.DNX", _uiVals.AssetsDirectory, 0xBBD, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_T_K15.DNX", _uiVals.AssetsDirectory, 0xBD1, _log, ref offset);
        grpMock.SetupMockedFile("SYS_MNU_B00.DNX", _uiVals.AssetsDirectory, 0xC2F, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_001.BNL", _uiVals.AssetsDirectory, 0xC33, _log, ref offset);
        grpMock.SetupMockedFile("SYS_PPT_001.DNX", _uiVals.AssetsDirectory, 0xC34, _log, ref offset);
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

        EventFile scenarioFile = new() { Index = 0x244, Name = "SCENARIOS" };
        scenarioFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "SCENARIOS.bin")), 0, _log);
        scenarioFile.InitializeScenarioFile();
        _project.Scenario = scenarioFile.Scenario;
        EventFile scriptFile = new() { Index = 0x241, Name = "MT30S" };
        scriptFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "MT30.bin")), 0, _log);
        _project.TutorialFile = new() { Index = 0x24C, Name = "TUTORIALS" };
        _project.TutorialFile.Initialize(
            File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "TUTORIALS.bin")), 0, _log);
        _project.TutorialFile.InitializeTutorialFile();
        _project.Evt = new()
        {
            Files =
            [
                scenarioFile,
                .. _project.Scenario.Commands.Where(c => c.Verb == ScenarioCommand.ScenarioVerb.LOAD_SCENE)
                    .Select(c => c.Parameter)
                    .Concat(_project.Scenario.Selects.SelectMany(s => s.Activities).Where(a => a is not null)
                        .SelectMany(a => a.Routes).Select(r => (int)r.ScriptIndex))
                    .Concat(_project.TutorialFile.Tutorials.Select(t => (int)t.AssociatedScript))
                    .Where(i => i > 0 && i != 0x241).Distinct()
                    .Select(i => new EventFile { Index = i, Name = $"EV{i}S" }),
                scriptFile,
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
        _project.UiText = new();
        _project.UiText.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "MESS.bin")), 0, _log);
        _project.MessInfo = new();
        _project.MessInfo.Initialize(
            File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "MESSINFO.bin")), 0, _log);
        _project.Characters = JsonSerializer.Deserialize<Dictionary<int, NameplateProperties>>(
            File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Defaults",
                "DefaultCharacters.en.json")), Project.SERIALIZER_OPTIONS);
        _project.Extra = new();
        _project.Extra.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "EXTRA.bin")), 0, _log);
        BgTableFile bgTable = new();
        bgTable.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "BGTBL.bin")), 1, _log);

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
        _project.Name = nameof(SaveEditorTests);

        _project.Items =
        [
            .. _project.MessInfo.MessageInfos.Where(m => (int)m.Character > 0)
                .Select(m => new CharacterItem(m, _project.Characters[(int)m.Character], _project)),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xBAE },
                _project, "SYSTEX_SYS_CMN_B38"),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xBBD },
                _project, "SYSTEX_SYS_CMN_B46"),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xC2F },
                _project, "SYSTEX_SYS_MNU_B00"),
            new BackgroundItem("BG_OKUD0", 47, bgTable.BgTableEntries[47], _project),
            new BackgroundItem("BG_ROUD0", 75, bgTable.BgTableEntries[75], _project),
            new BackgroundItem("BG_ROUD2", 76, bgTable.BgTableEntries[76], _project),
            new BackgroundItem("BG_KBG00", 182, bgTable.BgTableEntries[182], _project),
            new BackgroundItem("BG_EV352", 283, bgTable.BgTableEntries[283], _project),
            new BackgroundMusicItem(Path.Combine(_project.IterativeDirectory, "BGM003.bin"), 2, _project),
            new ChibiItem(new() { ChibiEntries = [new() { Texture = 0x5EE, Animation = 0x5ED }] }, 0, _project),
            new PlaceItem(0, _project.Grp.GetFileByIndex(0xBD1)),
            .. _project.Evt.Files.Where(e => e.Name.StartsWith("EV"))
                .Select(e => new ScriptItem(e.Name[..^1]) { Event = e }),
            new ScriptItem(scriptFile, new(), s => s, _log),
            .. _project.Dat.Files.Select(d => new PuzzleItem(
                new()
                {
                    Index = d.Index,
                    Name = d.Name,
                    Settings = new(new byte[0x48]) { SingularityLayout = 0xC33, SingularityTexture = 0xC34 },
                }, _project, _log)),
            .. _project.Scenario.Selects.Select((s, i) => new GroupSelectionItem(s, i, _project)),
        ];
        _project.Items.Add(new ScenarioItem(_project.Scenario, _project, _log));

        GameSaveFile saveFile = new(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "SAVE.sav")));
        SetupSlot(saveFile.CheckpointSaveSlots[0], 2);
        SetupSlot(saveFile.QuickSaveSlot, 3);
        saveFile.QuickSaveSlot.BgIndex = 75;
        saveFile.QuickSaveSlot.KbgIndex = 182;
        saveFile.QuickSaveSlot.BgmIndex = 2;
        saveFile.QuickSaveSlot.CurrentScript = 0x241;
        saveFile.QuickSaveSlot.CurrentScriptBlock = 1;
        saveFile.QuickSaveSlot.CurrentScriptCommand = 2;
        Directory.CreateDirectory(_project.MainDirectory);
        string savePath = Path.Combine(_project.MainDirectory, "SAVE.sav");
        File.WriteAllBytes(savePath, saveFile.GetBytes());
        _save = new(savePath, "SAVE");
        _project.Items.Add(_save);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    private static void SetupSlot(SaveSlotData slot, short episode)
    {
        slot.SaveTime = new(2007, 7, 7, 12, 34, 56, TimeSpan.Zero);
        slot.ScenarioPosition = 5;
        slot.EpisodeNumber = episode;
        slot.KyonObjectiveIndex = 1;
        slot.ObjectiveA = CharacterMask.HARUHI | CharacterMask.SELECTION1;
        slot.ObjectiveB = CharacterMask.KYON | CharacterMask.MIKURU;
        slot.ObjectiveC = CharacterMask.NAGATO;
        slot.ObjectiveD = CharacterMask.KOIZUMI;
        slot.HaruhiFriendshipLevel = 10;
        slot.MikuruFriendshipLevel = 20;
        slot.NagatoFriendshipLevel = 30;
        slot.KoizumiFriendshipLevel = 40;
        slot.TsuruyaFriendshipLevel = 50;
        slot.UnknownFriendshipLevel = 60;
        slot.SetFlag(3);
        slot.SetFlag(500);
        slot.SetFlag(3000);
    }

    private SaveSection GetSection(int section)
    {
        return section switch
        {
            0 or 1 => _save.Save.CheckpointSaveSlots[section],
            2 => _save.Save.QuickSaveSlot,
            _ => _save.Save.CommonData,
        };
    }

    private (SaveEditorView, Window) OpenEditor()
    {
        SaveEditorView editor = new() { DataContext = new SaveEditorViewModel(_save, _mainWindowViewModel, _log) };
        Window window = new() { Content = editor, Width = 1280, Height = 800 };
        window.Show();
        return (editor, window);
    }

    private (SaveSlotEditorDialog, SaveSlotEditorDialogViewModel) OpenDialog(SaveEditorView editor, Window window,
        int section)
    {
        Click(window, section < 3
            ? GetSlotButton(editor, section, 0)
            : editor.GetVisualDescendants().OfType<Button>().Last());
        SaveSlotEditorDialog dialog =
            _mainWindowViewModel.Window.OwnedWindows.OfType<SaveSlotEditorDialog>().First();
        dialog.Height = 1600;
        dialog.UpdateLayout();
        return (dialog, (SaveSlotEditorDialogViewModel)dialog.DataContext);
    }

    private static Button GetSlotButton(SaveEditorView editor, int slot, int button)
    {
        return editor.GetVisualDescendants().OfType<SaveSlotPreview>().ElementAt(slot).GetVisualDescendants()
            .OfType<Button>().ElementAt(button);
    }

    private static SKBitmap GetSlotPreview(SaveEditorView editor, int slot)
    {
        return ((SaveSlotPreviewViewModel)editor.GetVisualDescendants().OfType<SaveSlotPreview>()
            .ElementAt(slot).DataContext)!.SaveSlotPreview;
    }

    private static T GetControl<T>(Visual parent, int index) where T : Control
    {
        return parent.GetVisualDescendants().OfType<T>().ElementAt(index);
    }

    private static void Click(Window window, Control control)
    {
        Point point = control.TranslatePoint(new(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void ClickDialogButton(SaveSlotEditorDialog dialog, string content)
    {
        Click(dialog, dialog.GetVisualDescendants().OfType<Button>().First(b => content.Equals(b.Content)));
    }

    private static void SelectTab(SaveSlotEditorDialog dialog, string header)
    {
        TabControl tabs = dialog.FindDescendantOfType<TabControl>();
        tabs!.SelectedItem = tabs.Items.OfType<TabItem>().First(t => header.Equals(t.Header));
        dialog.UpdateLayout();
    }

    [AvaloniaTest]
    public void SaveEditor_SlotsAreDisplayed()
    {
        byte[] initialBytes = _save.Save.GetBytes();
        (SaveEditorView editor, Window window) = OpenEditor();
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.GetVisualDescendants().OfType<SaveSlotPreview>().Count(), Is.EqualTo(3));
            Assert.That(Enumerable.Range(0, 3).Select(i => GetSlotButton(editor, i, 0).IsEffectivelyEnabled),
                Is.All.True);
            Assert.That(Enumerable.Range(0, 3).Select(i => GetSlotButton(editor, i, 1).IsEffectivelyEnabled),
                Is.EqualTo(new[] { true, false, true }));
            Assert.That(Enumerable.Range(0, 3).Select(i => Convert.ToBase64String(GetSlotPreview(editor, i).Bytes)),
                Is.Unique);
            Assert.That(_save.UnsavedChanges, Is.False);
            Assert.That(_save.Save.GetBytes(), Is.EqualTo(initialBytes));
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(2)]
    public void SaveEditor_SlotCanBeCleared(int slot)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Click(window, GetSlotButton(editor, slot, 1));
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        SaveSlotData slotData = (SaveSlotData)GetSection(slot);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(slotData.EpisodeNumber, Is.Zero);
            Assert.That(slotData.SaveTime, Is.EqualTo(DateTimeOffset.MinValue));
            Assert.That(slotData.Flags, Is.All.Zero);
            Assert.That(GetSlotPreview(editor, slot).Bytes, Is.EqualTo(GetSlotPreview(editor, 1).Bytes));
            Assert.That(GetSlotButton(editor, slot, 1).IsEffectivelyEnabled, Is.False);
            Assert.That(_save.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0, 2)]
    [TestCase(2, 3)]
    public void SaveEditor_SlotValuesAreDisplayed(int slot, int episode)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, slot);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dialog.FindDescendantOfType<CalendarDatePicker>()!.SelectedDate,
                Is.EqualTo(new DateTime(2007, 7, 7)));
            Assert.That(dialog.FindDescendantOfType<TimePicker>()!.SelectedTime,
                Is.EqualTo(new TimeSpan(12, 34, 56)));
            Assert.That(dialogVm.ScenarioCommandPickerVm.ScenarioCommandIndex, Is.EqualTo(5));
            Assert.That(dialog.GetVisualDescendants().OfType<NumericUpDown>().Select(n => (int)n.Value!),
                Is.EqualTo(new[] { episode, 10, 20, 30, 40, 50, 60 }));
            Assert.That(dialogVm.RecentObjectives.Select(o => o.GetCharacterMask()), Is.EqualTo(new[]
            {
                CharacterMask.HARUHI | CharacterMask.SELECTION1, CharacterMask.KYON | CharacterMask.MIKURU,
                CharacterMask.NAGATO, CharacterMask.KOIZUMI,
            }));
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void SaveEditor_SlotCanBeEdited(int slot)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, slot);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        dialog.FindDescendantOfType<CalendarDatePicker>()!.SelectedDate = new DateTime(2009, 5, 28);
        dialog.FindDescendantOfType<TimePicker>()!.SelectedTime = new TimeSpan(8, 15, 0);
        dialogVm.ScenarioCommandPickerVm.ScenarioCommandIndex = 7;
        for (int i = 0; i < 7; i++)
        {
            GetControl<NumericUpDown>(dialog, i).Value = i + 4;
        }
        dialogVm.RecentObjectives[2].KyonPresent = true;
        dialogVm.RecentObjectives[2].SecondSelection = true;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        SaveSlotData slotData = (SaveSlotData)GetSection(slot);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.Window.OwnedWindows, Is.Empty);
            Assert.That(slotData.SaveTime, Is.EqualTo(new DateTimeOffset(2009, 5, 28, 8, 15, 0, TimeSpan.Zero)));
            Assert.That(slotData.ScenarioPosition, Is.EqualTo(7));
            Assert.That(slotData.EpisodeNumber, Is.EqualTo(4));
            Assert.That(slotData.HaruhiFriendshipLevel, Is.EqualTo(5));
            Assert.That(slotData.MikuruFriendshipLevel, Is.EqualTo(6));
            Assert.That(slotData.NagatoFriendshipLevel, Is.EqualTo(7));
            Assert.That(slotData.KoizumiFriendshipLevel, Is.EqualTo(8));
            Assert.That(slotData.TsuruyaFriendshipLevel, Is.EqualTo(9));
            Assert.That(slotData.UnknownFriendshipLevel, Is.EqualTo(10));
            Assert.That(slotData.ObjectiveC.HasFlag(CharacterMask.KYON | CharacterMask.SELECTION2), Is.True);
            Assert.That(slotData.KyonObjectiveIndex, Is.EqualTo(2));
            Assert.That(_save.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(1)]
    public void SaveEditor_SlotPreviewIsUpdatedAfterEditing(int slot)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        byte[] initialPreview = GetSlotPreview(editor, slot).Bytes;
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, slot);
        GetControl<NumericUpDown>(dialog, 0).Value = 5;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(((SaveSlotData)GetSection(slot)).EpisodeNumber, Is.EqualTo(5));
            Assert.That(GetSlotPreview(editor, slot).Bytes, Is.Not.EqualTo(initialPreview));
            Assert.That(GetSlotButton(editor, slot, 1).IsEffectivelyEnabled, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(2)]
    [TestCase(3)]
    public void SaveEditor_SavingWithoutChangesKeepsData(int section)
    {
        byte[] initialBytes = _save.Save.GetBytes();
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, section);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.Window.OwnedWindows, Is.Empty);
            Assert.That(_save.Save.GetBytes(), Is.EqualTo(initialBytes));
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(2)]
    [TestCase(3)]
    public void SaveEditor_CancelDiscardsChanges(int section)
    {
        byte[] initialBytes = _save.Save.GetBytes();
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, section);
        int currentFrame = 0;
        GetControl<NumericUpDown>(dialog, 0).Value = 4;
        SelectTab(dialog, Strings.SaveSlotEditorFlagsHeader);
        Click(dialog, GetControl<CheckBox>(dialog, 1));
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Cancel);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.Window.OwnedWindows, Is.Empty);
            Assert.That(_save.Save.GetBytes(), Is.EqualTo(initialBytes));
            Assert.That(_save.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    public void SaveEditor_CommonSaveDataCanBeEdited()
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, 3);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        NumericUpDown[] numbers = [.. dialog.GetVisualDescendants().OfType<NumericUpDown>()];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(numbers.Select(n => (int)n.Value!),
                Is.EqualTo(new[] { 0, 100, 100, 100, 100, 1, 1, 0, 2, 1, 1, 0, 2, 1, 1, 0, 2 }));
            Assert.That(dialog.GetVisualDescendants().OfType<CheckBox>().Select(c => c.IsChecked),
                Is.EqualTo(new[] { true, true, true, true, true, true, true, true, true, false }));
        }
        for (int i = 0; i < 5; i++)
        {
            numbers[i].Value = (i + 1) * 10;
        }
        for (int i = 5; i < numbers.Length; i++)
        {
            numbers[i].Value = i % 4 + 2;
        }
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        CommonSaveData commonData = _save.Save.CommonData;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(commonData.NumSaves, Is.EqualTo(10));
            Assert.That(commonData.Options.BgmVolume, Is.EqualTo(200));
            Assert.That(commonData.Options.SfxVolume, Is.EqualTo(300));
            Assert.That(commonData.Options.WordsVolume, Is.EqualTo(400));
            Assert.That(commonData.Options.VoiceVolume, Is.EqualTo(500));
            foreach (CharacterPowerStatus status in new[]
                         { commonData.MikuruPowerStatus, commonData.NagatoPowerStatus, commonData.KoizumiPowerStatus })
            {
                Assert.That(status.Level, Is.EqualTo(3));
                Assert.That(status.RemainingUses, Is.EqualTo(4));
                Assert.That(status.UsesSinceLevelUp, Is.EqualTo(5));
                Assert.That(status.UsesToLevelUp, Is.EqualTo(2));
            }
            Assert.That(_save.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0, SaveOptions.VoiceOptions.KYON)]
    [TestCase(1, SaveOptions.VoiceOptions.HARUHI)]
    [TestCase(2, SaveOptions.VoiceOptions.MIKURU)]
    [TestCase(3, SaveOptions.VoiceOptions.NAGATO)]
    [TestCase(4, SaveOptions.VoiceOptions.KOIZUMI)]
    [TestCase(5, SaveOptions.VoiceOptions.SISTER)]
    [TestCase(6, SaveOptions.VoiceOptions.TSURUYA)]
    [TestCase(7, SaveOptions.VoiceOptions.TANIGUCHI)]
    [TestCase(8, SaveOptions.VoiceOptions.KUNIKIDA)]
    [TestCase(9, SaveOptions.VoiceOptions.MYSTERY_GIRL)]
    public void SaveEditor_VoiceCanBeToggled(int index, SaveOptions.VoiceOptions voice)
    {
        SaveOptions.VoiceOptions initialVoices = _save.Save.CommonData.Options.VoiceToggles;
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, 3);
        int currentFrame = 0;
        Click(dialog, GetControl<CheckBox>(dialog, index));
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        Assert.That(_save.Save.CommonData.Options.VoiceToggles, Is.EqualTo(initialVoices ^ voice));
    }

    [AvaloniaTest]
    [TestCase(0, (SaveOptions.PuzzleInvestigationOptions)0)]
    [TestCase(1, SaveOptions.PuzzleInvestigationOptions.PUZZLE_INTERRUPT_SCENES_UNSEEN_ONLY)]
    [TestCase(4, SaveOptions.PuzzleInvestigationOptions.PUZZLE_INTERRUPTE_SCENES_ON |
                 SaveOptions.PuzzleInvestigationOptions.TOPIC_STOCK_MODE_ON)]
    [TestCase(6, SaveOptions.PuzzleInvestigationOptions.PUZZLE_INTERRUPTE_SCENES_ON |
                 SaveOptions.PuzzleInvestigationOptions.DIALOGUE_SKIPPING_SKIP_ALREADY_READ)]
    [TestCase(8, SaveOptions.PuzzleInvestigationOptions.PUZZLE_INTERRUPTE_SCENES_ON |
                 SaveOptions.PuzzleInvestigationOptions.BATCH_DIALOGUE_DISPLAY_ON)]
    public void SaveEditor_StoryOptionCanBeChanged(int index, SaveOptions.PuzzleInvestigationOptions expectedOptions)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, 3);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialog.GetVisualDescendants().OfType<RadioButton>().Select(r => r.IsChecked),
            Is.EqualTo(new[] { false, false, true, true, false, true, false, true, false }));
        Click(dialog, GetControl<RadioButton>(dialog, index));
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        Assert.That(_save.Save.CommonData.Options.StoryOptions, Is.EqualTo(expectedOptions));
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(2)]
    [TestCase(3)]
    public void SaveEditor_FlagsCanBeChanged(int section)
    {
        SaveSection saveSection = GetSection(section);
        bool[] initialFlags = [.. Enumerable.Range(1, Flags.NUM_FLAGS - 1).Select(saveSection.IsFlagSet)];
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, section);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveSlotEditorFlagsHeader);
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialog.GetVisualDescendants().OfType<CheckBox>().Skip(1).Select(c => c.IsChecked),
            Is.EqualTo(initialFlags[..12]));
        Click(dialog, GetControl<CheckBox>(dialog, 3));
        Click(dialog, GetControl<CheckBox>(dialog, 5));
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        initialFlags[2] = !initialFlags[2];
        initialFlags[4] = !initialFlags[4];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dialogVm.VisibleFlags.Select(f => f.Id), Is.EqualTo(Enumerable.Range(1, 12)));
            Assert.That(Enumerable.Range(1, Flags.NUM_FLAGS - 1).Select(saveSection.IsFlagSet),
                Is.EqualTo(initialFlags));
        }
    }

    [AvaloniaTest]
    public void SaveEditor_FlagPagesCanBeChanged()
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, 0);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveSlotEditorFlagsHeader);
        Button previousButton = dialog.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == dialogVm.PreviousFlagsCommand);
        Button nextButton = dialog.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == dialogVm.NextFlagsCommand);
        foreach ((Button button, int expectedPage) in new[]
                     { (previousButton, 1), (nextButton, 2), (nextButton, 3), (previousButton, 2) })
        {
            Click(dialog, button);
            dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
                TestContext.CurrentContext.Test.Name, ref currentFrame);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetControl<NumericUpDown>(dialog, 0).Value, Is.EqualTo(expectedPage));
                Assert.That(dialogVm.VisibleFlags.Select(f => f.Id),
                    Is.EqualTo(Enumerable.Range((expectedPage - 1) * 12 + 1, 12)));
            }
        }
        GetControl<NumericUpDown>(dialog, 0).Value = 427;
        Click(dialog, nextButton);
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetControl<NumericUpDown>(dialog, 0).Value, Is.EqualTo(427));
            Assert.That(dialogVm.VisibleFlags.Select(f => f.Id), Is.EqualTo(Enumerable.Range(5113, 7)));
        }
    }

    [AvaloniaTest]
    [TestCase("", true, new[] { 3, 500, 3000 })]
    [TestCase("F2999", false, new[] { 3000 })]
    [TestCase("f2999 ", false, new[] { 3000 })]
    [TestCase("F2999", true, new[] { 3000 })]
    [TestCase("f2999 ", true, new[] { 3000 })]
    [TestCase("Not a flag", false, new int[0])]
    public void SaveEditor_FlagsCanBeFiltered(string filter, bool hideUnset, int[] expectedFlags)
    {
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, 0);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveSlotEditorFlagsHeader);
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        if (hideUnset)
        {
            Click(dialog, GetControl<CheckBox>(dialog, 0));
        }
        Assert.That(GetControl<TextBox>(dialog, 0).Focus(), Is.True);
        dialog.KeyTextInput(filter);
        Click(dialog, dialog.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == dialogVm.FilterFlagsCommand));
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialogVm.VisibleFlags.Select(f => f.Id), Is.EqualTo(expectedFlags));
    }

    [AvaloniaTest]
    public void SaveEditor_QuickSavePositionIsDisplayed()
    {
        ScriptItem script = _project.Items.OfType<ScriptItem>().First(s => s.Name == "MT30");
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, 2);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveEditorScriptPosition);
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetControl<ComboBox>(dialog, 0).SelectedItem, Is.EqualTo(script));
            Assert.That(GetControl<ComboBox>(dialog, 1).SelectedItem, Is.EqualTo(script.Event.ScriptSections[1]));
            Assert.That(GetControl<NumericUpDown>(dialog, 0).Value, Is.EqualTo(2));
            Assert.That(dialogVm.ScriptPreview, Is.Not.Null);
        }
    }

    [AvaloniaTest]
    public void SaveEditor_QuickSavePositionCanBeChanged()
    {
        _save.Save.QuickSaveSlot.TopScreenChibis = CharacterMask.KYON;
        ScriptItem script = _project.Items.OfType<ScriptItem>().First(s => s.Name == "MT30");
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel dialogVm) = OpenDialog(editor, window, 2);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveEditorScriptPosition);
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        byte[] initialPreview = dialogVm.ScriptPreview.Bytes;
        GetControl<ComboBox>(dialog, 1).SelectedItem = script.Event.ScriptSections[0];
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(GetControl<NumericUpDown>(dialog, 0).Value, Is.Zero);
        GetControl<ComboBox>(dialog, 1).SelectedItem = script.Event.ScriptSections[1];
        GetControl<NumericUpDown>(dialog, 0).Value = 4;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialogVm.ScriptPreview.Bytes, Is.Not.EqualTo(initialPreview));
        ClickDialogButton(dialog, Strings.Save);
        QuickSaveSlotData quickSave = _save.Save.QuickSaveSlot;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(quickSave.CurrentScript, Is.EqualTo(0x241));
            Assert.That(quickSave.CurrentScriptBlock, Is.EqualTo(1));
            Assert.That(quickSave.CurrentScriptCommand, Is.EqualTo(4));
            Assert.That(quickSave.BgIndex, Is.EqualTo(75));
            Assert.That(quickSave.CgIndex, Is.Zero);
            Assert.That(quickSave.KbgIndex, Is.EqualTo(182));
            Assert.That(quickSave.BgmIndex, Is.EqualTo(2));
            Assert.That(quickSave.TopScreenChibis, Is.EqualTo((CharacterMask)0));
        }
    }

    [AvaloniaTest]
    public void SaveEditor_QuickSaveKeepsLastBackgroundBehindCg()
    {
        ScriptItem script = _project.Items.OfType<ScriptItem>().First(s => s.Name == "MT30");
        foreach ((CommandVerb verb, short background) in new[]
                     { (CommandVerb.BG_DISP, (short)76), (CommandVerb.BG_DISPCG, (short)283) })
        {
            ScriptCommandInvocation command = new(CommandsAvailable.First(c => c.Mnemonic == verb.ToString()));
            command.Parameters[0] = background;
            script.Event.ScriptSections[0].Objects.Add(command);
        }
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, 2);
        int currentFrame = 0;
        SelectTab(dialog, Strings.SaveEditorScriptPosition);
        GetControl<NumericUpDown>(dialog, 0).Value = 1;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_save.Save.QuickSaveSlot.CgIndex, Is.EqualTo(283));
            Assert.That(_save.Save.QuickSaveSlot.BgIndex, Is.EqualTo(76));
        }
    }

    [AvaloniaTest]
    public void SaveEditor_EmptyQuickSaveCanBeSaved()
    {
        _save.Save.QuickSaveSlot.Clear();
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, 2);
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        GetControl<NumericUpDown>(dialog, 0).Value = 3;
        ClickDialogButton(dialog, Strings.Save);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.Window.OwnedWindows, Is.Empty);
            Assert.That(_save.Save.QuickSaveSlot.EpisodeNumber, Is.EqualTo(3));
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(2)]
    [TestCase(3)]
    public void SaveEditor_ChangesAreSaved(int section)
    {
        byte[] initialBytes = File.ReadAllBytes(_save.SaveLoc);
        (SaveEditorView editor, Window window) = OpenEditor();
        (SaveSlotEditorDialog dialog, SaveSlotEditorDialogViewModel _) = OpenDialog(editor, window, section);
        int currentFrame = 0;
        GetControl<NumericUpDown>(dialog, 0).Value = 4;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ClickDialogButton(dialog, Strings.Save);
        Assert.That(_save.UnsavedChanges, Is.True);

        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        byte[] savedBytes = File.ReadAllBytes(_save.SaveLoc);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_save.UnsavedChanges, Is.False);
            Assert.That(savedBytes, Is.Not.EqualTo(initialBytes));
            Assert.That(savedBytes, Is.EqualTo(_save.Save.GetBytes()));
            Assert.That(new GameSaveFile(savedBytes).GetBytes(), Is.EqualTo(savedBytes));
        }
    }
}
