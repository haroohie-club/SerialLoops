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
using Avalonia.Skia;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Tests.Shared;
using SerialLoops.Utility;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SkiaSharp;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class CharacterEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private FontFile _fontFile;
    private MessageInfoFile _messInfo;
    private SKBitmap _speakerBitmap;
    private SKBitmap _nameplateBitmap;
    private GraphicInfo _nameplateInfo;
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

        _messInfo = new();
        _messInfo.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "MESSINFO.bin")), 0, _log);

        _fontFile = new();
        _fontFile.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "FONT.bin")), 1, _log);

        GraphicsFile nameplateFile = new();
        nameplateFile.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "SYS_CMN_B12.DNX")), 2, _log);
        _speakerBitmap = nameplateFile.GetImage(transparentIndex: 0);
        _nameplateBitmap = nameplateFile.GetImage();
        _nameplateInfo = new(nameplateFile);

        _fontBitmap = SKBitmap.Decode(Path.Combine(_uiVals.AssetsDirectory, "ZENFONT.png"));
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        _speakerBitmap.Dispose();
        _nameplateBitmap.Dispose();
        _fontBitmap.Dispose();
        Directory.Delete(_mainWindowViewModel.CurrentConfig.UserDirectory, true);
    }

    [SetUp]
    public void Setup()
    {
        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        _project = projectMock.Object;
        _project.SetupMockedProperties(_uiVals);
        _project.SpeakerBitmap = _speakerBitmap;
        _project.NameplateBitmap = _nameplateBitmap;
        _project.NameplateInfo = _nameplateInfo;
        _project.MessInfo = _messInfo;
        _project.FontMap = _fontFile;
        _project.FontBitmap = _fontBitmap;
        _project.Grp = new() { Files = [] };
        _project.Evt = new() { Files = [] };
        _project.Dat = new() { Files = [] };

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
        _project.Name = nameof(CharacterEditorTests);
        Directory.CreateDirectory(Path.Combine(_project.IterativeDirectory, "assets", "graphics"));
        Directory.CreateDirectory(Path.Combine(_project.BaseDirectory, "assets", "graphics"));
        Directory.CreateDirectory(Path.Combine(_project.IterativeDirectory, "assets", "data"));
        Directory.CreateDirectory(Path.Combine(_project.BaseDirectory, "assets", "data"));

        SfxEntry[] sfxEntries = [new() { Index = 20, SequenceArchive = 0 }, new() { Index = 21, SequenceArchive = 0 }];
        _project.Snd = new();
        _project.Snd.SetupSndMock(sfxEntries, _log);

        string defaultCharactersJson = $"{Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Defaults", "DefaultCharacters")}.en.json";
        _project.Characters = JsonSerializer.Deserialize<Dictionary<int, NameplateProperties>>(File.ReadAllText(defaultCharactersJson), Project.SERIALIZER_OPTIONS);

        _project.Items =
        [
            new CharacterItem(_messInfo.MessageInfos.First(m => m.Character == Speaker.KYON),
                new("Kyon", CharacterItem.BuiltInColors["Kyon"], CharacterItem.BuiltInColors["Kyon"], new(0x38, 0x38, 0x38), true),
                _project),
            new CharacterItem(_messInfo.MessageInfos.First(m => m.Character == Speaker.HARUHI),
                new("Haruhi", CharacterItem.BuiltInColors["Haruhi"], CharacterItem.BuiltInColors["Haruhi"], new(0x38, 0x38, 0x38), true),
                _project),
            new SfxItem(sfxEntries[0], "KyonSound", 20, _project),
            new SfxItem(sfxEntries[1], "HaruhiSound", 21, _project),
        ];
        _project.ItemNames = new()
        {
            { "CHR_Kyon", "CHR_Kyon" },
            { "CHR_Haruhi", "CHR_Haruhi" },
        };

        _project.Save(_log);
        _mainWindowViewModel.OpenProjectView(_project, new TestProgressTracker());
    }

    [AvaloniaTest]
    public void CharacterEditor_NameplateChangesPersistThroughReload()
    {
        int currentFrame = 0;

        string newName = "Booyah";
        SKColor newColor = new(0, 80, 255);
        SKColor newOutline = new(255, 0, 0);

        CharacterItem character = (CharacterItem)_project.Items[0];
        _mainWindowViewModel.EditorTabs.OpenTab(character);
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(_mainWindowViewModel.EditorTabs.SelectedTab.Description.DisplayName[4..], Is.Not.EqualTo(newName));

        CharacterEditorViewModel editor = (CharacterEditorViewModel)_mainWindowViewModel.EditorTabs.SelectedTab;
        Assert.Multiple(() =>
        {
            Assert.That(editor.TextColor, Is.Not.EqualTo(newColor));
            Assert.That(editor.PlateColor, Is.Not.EqualTo(newColor));
            Assert.That(editor.OutlineColor, Is.Not.EqualTo(newOutline));
        });
        editor.CharacterName = newName;
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);

        editor.TextColor = newColor;
        editor.PlateColor = newColor;
        editor.OutlineColor = newOutline;
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);

        if (OperatingSystem.IsMacOS())
        {
            _mainWindowViewModel.Window.KeyPress(Key.S, RawInputModifiers.Meta, PhysicalKey.S, "Cmd+S");
        }
        else
        {
            _mainWindowViewModel.Window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, "Ctrl+S");
        }
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.EditorTabs.SelectedTab.Description.DisplayName[4..], Is.EqualTo(newName));
            Assert.That(editor.TextColor, Is.EqualTo(newColor));
            Assert.That(editor.PlateColor, Is.EqualTo(newColor));
            Assert.That(editor.OutlineColor, Is.EqualTo(newOutline));
        }
        
        _mainWindowViewModel.CloseProjectCommand.Execute(null);
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        _mainWindowViewModel.OpenProject = _project;
        _mainWindowViewModel.OpenProjectView(_project, new TestProgressTracker());

        _mainWindowViewModel.EditorTabs.OpenTab(character);
        CharacterEditorViewModel newEditor = (CharacterEditorViewModel)_mainWindowViewModel.EditorTabs.SelectedTab;
        _mainWindowViewModel.Window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_mainWindowViewModel.EditorTabs.SelectedTab.Description.DisplayName[4..], Is.EqualTo(newName));
            Assert.That(newEditor.TextColor, Is.EqualTo(newColor));
            Assert.That(newEditor.PlateColor, Is.EqualTo(newColor));
            Assert.That(newEditor.OutlineColor, Is.EqualTo(newOutline));
        }
    }

    private (CharacterEditorViewModel, CharacterEditorView, Window) OpenEditor(CharacterItem character)
    {
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log);
        CharacterEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor, Width = 800, Height = 600 };
        window.Show();
        return (editorVm, editor, window);
    }

    private static SKBitmap GetNameplate(SKBitmap nameplates, CharacterItem character)
    {
        SKBitmap nameplate = new(64, 16);
        using SKCanvas canvas = new(nameplate);
        canvas.DrawBitmap(nameplates, new SKPoint(0, -16 * ((int)character.MessageInfo.Character - 1)),
            SKSamplingOptions.Default);
        canvas.Flush();
        return nameplate;
    }

    private void CopyNameplates()
    {
        _project.NameplateBitmap = _nameplateBitmap.Copy();
        _project.SpeakerBitmap = _speakerBitmap.Copy();
    }

    private static SKBitmap GetTestNameplate()
    {
        SKBitmap nameplate = new(64, 16);
        nameplate.Erase(SKColors.Red);
        nameplate.Erase(SKColors.Blue, new SKRectI(8, 4, 40, 12));
        return nameplate;
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon", "Kyon", 20)]
    [TestCase("CHR_Haruhi", "Haruhi", 21)]
    public void CharacterEditor_CharacterIsDisplayed(string name, string characterName, int voiceFont)
    {
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        character.MessageInfo.VoiceFont = (short)voiceFont;
        character.MessageInfo.TextTimer = 4;
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        CheckBox[] checkBoxes = editor.GetVisualDescendants().OfType<CheckBox>().ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.FindDescendantOfType<TextBox>()!.Text, Is.EqualTo(characterName));
            Assert.That(editor.GetVisualDescendants().OfType<ColorPicker>().Select(c => c.Color.ToSKColor()),
                Is.EqualTo(new[]
                {
                    CharacterItem.BuiltInColors[characterName], CharacterItem.BuiltInColors[characterName],
                    new SKColor(0x38, 0x38, 0x38),
                }));
            Assert.That(checkBoxes[0].IsChecked, Is.True);
            Assert.That(checkBoxes[1].IsChecked, Is.False);
            Assert.That(((SfxItem)editor.FindDescendantOfType<ComboBox>()!.SelectedItem)!.Index,
                Is.EqualTo(voiceFont));
            Assert.That(editor.FindDescendantOfType<NumericUpDown>()!.Value, Is.EqualTo(4));
            Assert.That(editorVm.NameplateBitmap.Pixels.SequenceEqual(
                GetNameplate(_project.NameplateBitmap, character).Pixels), Is.True);
            Assert.That(character.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_NameCanBeChanged(string name)
    {
        const string newName = "Booyah";
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);
        SKColor[] initialNameplate = editorVm.NameplateBitmap.Pixels;

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox nameBox = editor.FindDescendantOfType<TextBox>();
        nameBox!.Focus();
        nameBox.SelectAll();
        window.KeyTextInput(newName);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.NameplateProperties.Name, Is.EqualTo(newName));
            Assert.That(editorVm.NameplateBitmap.Pixels.SequenceEqual(initialNameplate), Is.False);
            Assert.That(character.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void CharacterEditor_ColorsCanBeChanged(int colorPicker)
    {
        SKColor newColor = new(0, 80, 255);
        CharacterItem character = (CharacterItem)_project.Items[0];
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);
        NameplateProperties properties = character.NameplateProperties;
        SKColor[] initialColors = [properties.NameColor, properties.PlateColor, properties.OutlineColor];

        editor.GetVisualDescendants().OfType<ColorPicker>().ElementAt(colorPicker).Color = newColor.ToAvalonia();
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(new[] { properties.NameColor, properties.PlateColor, properties.OutlineColor },
                Is.EqualTo(initialColors.Select((c, i) => i == colorPicker ? newColor : c)));
            Assert.That(editorVm.NameplateBitmap.Pixels,
                Has.Some.Matches<SKColor>(p =>
                    Math.Abs(p.Red - newColor.Red) < 25 && Math.Abs(p.Green - newColor.Green) < 25 &&
                    Math.Abs(p.Blue - newColor.Blue) < 25));
            Assert.That(character.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_OutlineCanBeToggled(string name)
    {
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);

        editorVm.OutlineColor = SKColors.Red;
        editor.FindDescendantOfType<CheckBox>()!.IsChecked = false;
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.NameplateProperties.HasOutline, Is.False);
            Assert.That(editorVm.NameplateBitmap.Pixels, Does.Not.Contain(SKColors.Red));
            Assert.That(character.UnsavedChanges, Is.True);
        }

        editor.FindDescendantOfType<CheckBox>()!.IsChecked = true;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.NameplateProperties.HasOutline, Is.True);
            Assert.That(editorVm.NameplateBitmap.Pixels, Does.Contain(SKColors.Red));
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon", 20, 21)]
    [TestCase("CHR_Haruhi", 21, 20)]
    public void CharacterEditor_VoiceFontAndTextTimerCanBeChanged(string name, int voiceFont, int newVoiceFont)
    {
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        character.MessageInfo.VoiceFont = (short)voiceFont;
        character.MessageInfo.TextTimer = 4;
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);

        editor.FindDescendantOfType<ComboBox>()!.SelectedItem = editorVm.Sfxs.First(s => s.Index == newVoiceFont);
        editor.FindDescendantOfType<NumericUpDown>()!.Value = 10;
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.MessageInfo.VoiceFont, Is.EqualTo(newVoiceFont));
            Assert.That(character.MessageInfo.TextTimer, Is.EqualTo(10));
            Assert.That(character.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void CharacterEditor_ChangesCanBeUndoneAndRedone()
    {
        SKColor newColor = new(0, 80, 255);
        CharacterItem character = (CharacterItem)_project.Items[0];
        (CharacterEditorViewModel editorVm, _, _) = OpenEditor(character);
        SKColor initialColor = editorVm.TextColor;
        short initialTimer = editorVm.TextTimer;

        editorVm.TextColor = newColor;
        editorVm.TextTimer = 10;
        editorVm.UndoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.TextColor, Is.EqualTo(newColor));
            Assert.That(editorVm.TextTimer, Is.EqualTo(initialTimer));
        }

        editorVm.UndoCommand.Execute(null);
        Assert.That(character.NameplateProperties.NameColor, Is.EqualTo(initialColor));

        editorVm.RedoCommand.Execute(null);
        editorVm.RedoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.NameplateProperties.NameColor, Is.EqualTo(newColor));
            Assert.That(character.MessageInfo.TextTimer, Is.EqualTo(10));
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_NameplateCanBeOverridden(string name)
    {
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        (CharacterEditorViewModel editorVm, CharacterEditorView editor, Window window) = OpenEditor(character);
        SKColor[] initialNameplate = editorVm.NameplateBitmap.Pixels;
        Button replaceButton = editor.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == editorVm.OverrideNameplateCommand);
        Assert.That(replaceButton.IsEffectivelyEnabled, Is.False);

        editor.GetVisualDescendants().OfType<CheckBox>().ElementAt(1).IsChecked = true;
        editorVm.CharacterName = "Booyah";
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.NameplateOverride, Is.Not.Null);
            Assert.That(replaceButton.IsEffectivelyEnabled, Is.True);
            Assert.That(editor.GetVisualDescendants().OfType<ColorPicker>().Select(c => c.IsEffectivelyEnabled),
                Has.All.False);
            Assert.That(editorVm.NameplateBitmap.Pixels.SequenceEqual(initialNameplate), Is.True);
            Assert.That(character.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_VoiceFontAndTextTimerAreSaved(string name)
    {
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log);
        editorVm.TextTimer = 4;
        string initialSource = _messInfo.GetSource([]);

        editorVm.VoiceFont = editorVm.Sfxs.First(s => s != editorVm.VoiceFont);
        editorVm.TextTimer = 10;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(character.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "data", $"{_messInfo.Index:X3}.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(_messInfo.GetSource([])));
            }
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon", "Booyah", false, true)]
    [TestCase("CHR_Haruhi", "Booyah", true, false)]
    [TestCase("CHR_Kyon", "Kyon", true, true)]
    [TestCase("CHR_Haruhi", "Haruhi", false, false)]
    public void CharacterEditor_NameplateIsSaved(string name, string newName, bool changeColors, bool hasOutline)
    {
        CopyNameplates();
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        CharacterItem otherCharacter = (CharacterItem)_project.Items.First(i =>
            i.Type == ItemDescription.ItemType.Character && i.Name != name);
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log);
        SKColor[] otherNameplate = GetNameplate(_project.NameplateBitmap, otherCharacter).Pixels;

        editorVm.CharacterName = newName;
        editorVm.HasOutline = hasOutline;
        if (changeColors)
        {
            editorVm.TextColor = new(0, 80, 255);
            editorVm.PlateColor = new(0, 160, 80);
        }
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.UnsavedChanges, Is.False);
            Assert.That(character.DisplayName, Is.EqualTo($"CHR_{newName}"));
            Assert.That(_project.ItemNames[name], Is.EqualTo($"CHR_{newName}"));
        }
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", "B87.png");
            string giFile = Path.Combine(directory, "assets", "graphics", "B87.gi");
            Assert.That(File.Exists(pngFile), Is.True);
            using SKBitmap savedNameplates = SKBitmap.Decode(pngFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetNameplate(savedNameplates, character).Pixels
                    .SequenceEqual(editorVm.NameplateBitmap.Pixels), Is.True);
                Assert.That(GetNameplate(savedNameplates, otherCharacter).Pixels.SequenceEqual(otherNameplate),
                    Is.True);
                Assert.That(File.ReadAllText(giFile), Is.EqualTo(JsonSerializer.Serialize(_nameplateInfo)));
            }
        }
    }

    [AvaloniaTest]
    public void CharacterEditor_MultipleNameplatesAreSaved()
    {
        CopyNameplates();
        CharacterItem[] characters = _project.Items.OfType<CharacterItem>().ToArray();
        CharacterEditorViewModel[] editorVms =
            characters.Select(c => new CharacterEditorViewModel(c, _mainWindowViewModel, _log)).ToArray();
        for (int i = 0; i < characters.Length; i++)
        {
            editorVms[i].CharacterName = $"Test {i}";
            editorVms[i].TextTimer = (short)(20 + i);
        }
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(characters.Select(c => c.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            Assert.That(File.ReadAllText(Path.Combine(directory, "assets", "data", $"{_messInfo.Index:X3}.s")),
                Is.EqualTo(_messInfo.GetSource([])));
            using SKBitmap savedNameplates =
                SKBitmap.Decode(Path.Combine(directory, "assets", "graphics", "B87.png"));
            for (int i = 0; i < characters.Length; i++)
            {
                Assert.That(GetNameplate(savedNameplates, characters[i]).Pixels
                    .SequenceEqual(editorVms[i].NameplateBitmap.Pixels), Is.True, characters[i].Name);
            }
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_OverriddenNameplateIsSaved(string name)
    {
        CopyNameplates();
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log)
        {
            NameplateBitmap = GetTestNameplate(), OverrideGeneratedNameplate = true,
        };
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(character.UnsavedChanges, Is.False);
        SKColor[] expectedNameplate = editorVm.NameplateBitmap.Pixels;
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            using SKBitmap savedNameplates =
                SKBitmap.Decode(Path.Combine(directory, "assets", "graphics", "B87.png"));
            Assert.That(GetNameplate(savedNameplates, character).Pixels.SequenceEqual(expectedNameplate), Is.True);
        }
        Assert.That(GetNameplate(_project.SpeakerBitmap, character).Pixels.SequenceEqual(expectedNameplate), Is.True);
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon")]
    [TestCase("CHR_Haruhi")]
    public void CharacterEditor_NameplateOverrideCanBeRemoved(string name)
    {
        CopyNameplates();
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log)
        {
            NameplateBitmap = GetTestNameplate(), OverrideGeneratedNameplate = true,
        };
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        editorVm.OverrideGeneratedNameplate = false;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        SKColor[] overriddenNameplate = GetTestNameplate().Pixels;
        using SKBitmap savedNameplates =
            SKBitmap.Decode(Path.Combine(_project.IterativeDirectory, "assets", "graphics", "B87.png"));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(character.UnsavedChanges, Is.False);
            Assert.That(editorVm.NameplateBitmap.Pixels.SequenceEqual(overriddenNameplate), Is.False);
            Assert.That(GetNameplate(savedNameplates, character).Pixels.SequenceEqual(overriddenNameplate), Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("CHR_Kyon", true, false)]
    [TestCase("CHR_Kyon", true, true)]
    [TestCase("CHR_Haruhi", false, false)]
    public void CharacterEditor_SpeakerNameIsReplacedAfterSaving(string name, bool hasOutline, bool overrideFirst)
    {
        CopyNameplates();
        CharacterItem character = (CharacterItem)_project.Items.First(i => i.Name == name);
        CharacterEditorViewModel editorVm = new(character, _mainWindowViewModel, _log);
        if (overrideFirst)
        {
            editorVm.NameplateBitmap = GetTestNameplate();
            editorVm.OverrideGeneratedNameplate = true;
            _mainWindowViewModel.SaveProjectCommand.Execute(null);
            editorVm.OverrideGeneratedNameplate = false;
        }

        editorVm.HasOutline = hasOutline;
        editorVm.CharacterName = "Booyah";
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        SKColor[] expectedSpeaker = editorVm.NameplateBitmap.Pixels
            .Select(p => p == new SKColor(0, 128, 0) ? SKColors.Transparent : p).ToArray();
        SKColor[] speaker = GetNameplate(_project.SpeakerBitmap, character).Pixels
            .Select(p => p.Alpha == 0 ? SKColors.Transparent : p).ToArray();
        Assert.That(speaker.SequenceEqual(expectedSpeaker), Is.True);
    }
}
