using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Audio.ADX;
using HaruhiChokuretsuLib.Util;
using Moq;
using NAudio.Wave;
using NUnit.Framework;
using SerialLoops.Assets;
using SerialLoops.Controls;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.Utility;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SkiaSharp;
using static HaruhiChokuretsuLib.Archive.Event.VoiceMapFile;
using static SerialLoops.Lib.Script.Parameters.ScreenScriptParameter;
using IO = SerialLoops.Lib.IO;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class VoicedLineEditorTests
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

    [SetUp]
    public void Setup()
    {
        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        _project = projectMock.Object;
        _project.SetupMockedProperties(_uiVals);
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

        _project.Grp = new() { Files = [] };
        _project.Evt = new() { Files = [] };
        _project.Dat = new() { Files = [] };
        _project.FontMap = _fontFile;
        _project.FontBitmap = _fontBitmap;
        for (int i = 0; i < _project.DialogueColors.Length; i++)
        {
            _project.DialogueColors[i] = _paletteFile.Palette[i * 16 + 15];
            _project.DialogueColorFilters[i] = _project.DialogueColors[i].GetColorFilter();
        }
        _project.VoiceMap = new() { Index = 0x24D, Name = "VOICEMAPS" };
        _project.VoiceMap.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "VOICEMAP.bin")), 0, _log);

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
        _project.Name = nameof(VoicedLineEditorTests);

        _project.Items =
        [
            GetVoicedLineItem("NGT_NGTWIT00", 1),
            GetVoicedLineItem("NGT_CMP00", 2),
            GetVoicedLineItem("NGT_BACK00", 3),
            GetVoicedLineItem("ANZ_ANOTHER02", 4),
            GetVoicedLineItem("S1ED_06_KYN", 5),
            GetVoicedLineItem("EPR_40_MNL", 6),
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

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _fontBitmap.Dispose();
    }

    private VoicedLineItem GetVoicedLineItem(string name, int index)
    {
        string voiceFile = Path.Combine(_uiVals.AssetsDirectory, $"{name}.bin");
        IO.CopyFileToDirectories(_project, voiceFile, Path.Combine("original", "vce", $"{name}.bin"), _log);
        IO.CopyFileToDirectories(_project, voiceFile, Path.Combine("rom", "data", "vce", $"{name}.bin"), _log);
        return new(Path.Combine(_project.IterativeDirectory, "rom", "data", "vce", $"{name}.bin"), index, _project);
    }

    private VoiceMapEntry GetVoiceMapEntry(string name)
    {
        return _project.VoiceMap.VoiceMapEntries.FirstOrDefault(v => v.VoiceFileName == name);
    }

    private byte[] GetAudio(VoicedLineItem voicedLine)
    {
        using MemoryStream audioStream = new();
        WaveFileWriter.WriteWavFileToStream(audioStream, voicedLine.GetWaveProvider(_log));
        return audioStream.ToArray();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", AdxEncoding.Standard, "No.", false, VoiceMapEntry.YPosition.ABOVE_BOTTOM)]
    [TestCase("NGT_CMP00", AdxEncoding.Ahx11, "Understood.", false, VoiceMapEntry.YPosition.BOTTOM)]
    [TestCase("NGT_BACK00", AdxEncoding.Ahx11, "Bye.", true, VoiceMapEntry.YPosition.BOTTOM)]
    [TestCase("ANZ_ANOTHER02", AdxEncoding.Ahx11, "I can't let you go.", false, VoiceMapEntry.YPosition.ABOVE_BOTTOM)]
    public void VoicedLineEditor_VoicedLineIsDisplayed(string name, AdxEncoding adxType, string subtitle,
        bool forceDropShadow, VoiceMapEntry.YPosition position)
    {
        string initialSource = _project.VoiceMap.GetSource();
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        string[] text = editor.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain(Strings.ResourceManager.GetString($"AdxEncoding{adxType}")));
            Assert.That(editor.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible).Text,
                Is.EqualTo(subtitle));
            Assert.That(editorVm.ForceDropShadow, Is.EqualTo(forceDropShadow));
            Assert.That(editorVm.SubtitlePosition.Position, Is.EqualTo(position));
            Assert.That(voicedLine.UnsavedChanges, Is.False);
            Assert.That(_project.VoiceMap.GetSource(), Is.EqualTo(initialSource));
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", DsScreen.BOTTOM)]
    [TestCase("NGT_CMP00", DsScreen.TOP)]
    [TestCase("NGT_BACK00", DsScreen.TOP)]
    public void VoicedLineEditor_ScreenSelectorMatchesSubtitleScreen(string name, DsScreen screen)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SubtitleScreen, Is.EqualTo(screen));
            Assert.That(editorVm.ScreenSelector.SelectedScreen, Is.EqualTo(screen));
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", "A new subtitle!")]
    [TestCase("NGT_CMP00", "Some other subtitle.")]
    [TestCase("NGT_BACK00", "One more subtitle.")]
    public void VoicedLineEditor_SubtitleCanBeChanged(string name, string newSubtitle)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry(name);
        int initialX = entry.X;
        byte[] initialPreview = editorVm.SubtitlesPreview.Bytes;

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox subtitleBox = editor.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        Assert.That(subtitleBox.Focus(), Is.True);
        subtitleBox.SelectAll();
        window.KeyTextInput(newSubtitle);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(subtitleBox.Text, Is.EqualTo(newSubtitle));
            Assert.That(entry.Subtitle, Is.EqualTo(newSubtitle.GetOriginalString(_project)));
            Assert.That(entry.X, Is.LessThan(initialX));
            Assert.That(editorVm.SubtitlesPreview.Bytes, Is.Not.EqualTo(initialPreview));
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", VoiceMapEntry.Screen.TOP)]
    [TestCase("NGT_CMP00", VoiceMapEntry.Screen.TOP)]
    [TestCase("NGT_BACK00", VoiceMapEntry.Screen.TOP_FORCE_SHADOW)]
    public void VoicedLineEditor_SubtitleScreenCanBeChanged(string name, VoiceMapEntry.Screen topScreen)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry(name);

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button topButton = editor.FindDescendantOfType<ScreenSelector>().Get<Button>("TopButton");
        Button bottomButton = editor.FindDescendantOfType<ScreenSelector>().Get<Button>("BottomButton");
        topButton.Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        byte[] topPreview = editorVm.SubtitlesPreview.Bytes;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.TargetScreen, Is.EqualTo(topScreen));
            Assert.That(topButton.IsEffectivelyEnabled, Is.False);
            Assert.That(bottomButton.IsEffectivelyEnabled, Is.True);
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        bottomButton.Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.TargetScreen, Is.EqualTo(VoiceMapEntry.Screen.BOTTOM));
            Assert.That(topButton.IsEffectivelyEnabled, Is.True);
            Assert.That(bottomButton.IsEffectivelyEnabled, Is.False);
            Assert.That(editorVm.SubtitlesPreview.Bytes, Is.Not.EqualTo(topPreview));
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", VoiceMapEntry.Screen.BOTTOM)]
    [TestCase("NGT_CMP00", VoiceMapEntry.Screen.TOP_FORCE_SHADOW)]
    [TestCase("NGT_BACK00", VoiceMapEntry.Screen.TOP)]
    public void VoicedLineEditor_ForceDropShadowCanBeToggled(string name, VoiceMapEntry.Screen toggledScreen)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry(name);
        VoiceMapEntry.Screen initialScreen = entry.TargetScreen;

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        CheckBox dropShadowBox = editor.GetVisualDescendants().OfType<CheckBox>()
            .First(c => Strings.VoicedLineEditorSubtitleForceDropShadow.Equals(c.Content));
        dropShadowBox.IsChecked = !dropShadowBox.IsChecked;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(entry.TargetScreen, Is.EqualTo(toggledScreen));

        dropShadowBox.IsChecked = !dropShadowBox.IsChecked;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(entry.TargetScreen, Is.EqualTo(initialScreen));

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", VoiceMapEntry.YPosition.TOP)]
    [TestCase("NGT_NGTWIT00", VoiceMapEntry.YPosition.BELOW_TOP)]
    [TestCase("NGT_CMP00", VoiceMapEntry.YPosition.ABOVE_BOTTOM)]
    [TestCase("ANZ_ANOTHER02", VoiceMapEntry.YPosition.BOTTOM)]
    public void VoicedLineEditor_SubtitlePositionCanBeChanged(string name, VoiceMapEntry.YPosition position)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry(name);
        byte[] initialPreview = editorVm.SubtitlesPreview.Bytes;

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ListBox positionBox = editor.GetVisualDescendants().OfType<ListBox>()
            .First(l => l.ItemsSource == editorVm.SubtitlePositions);
        positionBox.SelectedItem = editorVm.SubtitlePositions.First(p => p.Position == position);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.YPos, Is.EqualTo(position));
            Assert.That(entry.Y, Is.EqualTo((short)position));
            Assert.That(editorVm.SubtitlesPreview.Bytes, Is.Not.EqualTo(initialPreview));
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase(DialogueColor.YELLOW)]
    [TestCase(DialogueColor.GRAY)]
    [TestCase(DialogueColor.LAVENDER)]
    [TestCase(DialogueColor.RED)]
    public void VoicedLineEditor_SubtitleColorCanBeChanged(DialogueColor color)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_NGTWIT00");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry("NGT_NGTWIT00");
        byte[] initialPreview = editorVm.SubtitlesPreview.Bytes;

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        editor.FindDescendantOfType<ColorView>().Color = _project.DialogueColors[(int)color].ToAvalonia();
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.Color, Is.EqualTo(color));
            Assert.That(editorVm.SubtitlesPreview.Bytes, Is.Not.EqualTo(initialPreview));
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_ChangesCanBeUndoneAndRedone()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_CMP00");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);
        string initialSource = _project.VoiceMap.GetSource();

        editorVm.SubtitlePosition = editorVm.SubtitlePositions.First(p => p.Position == VoiceMapEntry.YPosition.TOP);
        editorVm.ForceDropShadow = true;
        editorVm.SubtitleColor = _project.DialogueColors[(int)DialogueColor.RED].ToAvalonia();
        editorVm.SubtitleScreen = DsScreen.BOTTOM;
        string changedSource = _project.VoiceMap.GetSource();
        Assert.That(changedSource, Is.Not.EqualTo(initialSource));

        for (int i = 0; i < 4; i++)
        {
            editorVm.UndoCommand.Execute(null);
        }
        Assert.That(_project.VoiceMap.GetSource(), Is.EqualTo(initialSource));

        for (int i = 0; i < 4; i++)
        {
            editorVm.RedoCommand.Execute(null);
        }
        Assert.That(_project.VoiceMap.GetSource(), Is.EqualTo(changedSource));

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_SubtitleCanBeAdded()
    {
        int initialCount = _project.VoiceMap.VoiceMapEntries.Count;
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "S1ED_06_KYN");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox subtitleBox = editor.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible);
        Assert.That(subtitleBox.Focus(), Is.True);
        window.KeyTextInput("A brand new subtitle.");
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);

        AdxHeader header = new(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "S1ED_06_KYN.bin")), _log);
        VoiceMapEntry entry = GetVoiceMapEntry("S1ED_06_KYN");
        Assert.That(entry, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_project.VoiceMap.VoiceMapEntries, Has.Count.EqualTo(initialCount + 1));
            Assert.That(entry.Subtitle, Is.EqualTo("A brand new subtitle.".GetOriginalString(_project)));
            Assert.That(entry.TargetScreen, Is.EqualTo(VoiceMapEntry.Screen.BOTTOM));
            Assert.That(entry.Timer, Is.EqualTo((int)((double)header.TotalSamples / header.SampleRate * 180 + 30)));
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_AddedSubtitleKeepsSettingsChosenBeforehand()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "S1ED_06_KYN");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ListBox positionBox = editor.GetVisualDescendants().OfType<ListBox>()
            .First(l => l.ItemsSource == editorVm.SubtitlePositions);
        Assert.DoesNotThrow(() => positionBox.SelectedItem =
            editorVm.SubtitlePositions.First(p => p.Position == VoiceMapEntry.YPosition.BELOW_TOP));
        editorVm.ScreenSelector.SelectedScreen = DsScreen.TOP;
        editorVm.ForceDropShadow = true;
        editorVm.SubtitleColor = _project.DialogueColors[(int)DialogueColor.RED].ToAvalonia();
        editorVm.Subtitle = "A brand new subtitle.";
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);

        VoiceMapEntry entry = GetVoiceMapEntry("S1ED_06_KYN");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(entry.YPos, Is.EqualTo(VoiceMapEntry.YPosition.BELOW_TOP));
            Assert.That(entry.TargetScreen, Is.EqualTo(VoiceMapEntry.Screen.TOP_FORCE_SHADOW));
            Assert.That(entry.Color, Is.EqualTo(DialogueColor.RED));
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_DialogueColorsAreShownWithoutSubtitle()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "S1ED_06_KYN");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ColorView colorView = editor.FindDescendantOfType<ColorView>();
        Assert.That(colorView.PaletteColors, Is.EqualTo(_project.DialogueColors.Select(c => c.ToAvalonia())));

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_SubtitleControlsNotVisibleWithoutVoiceMap()
    {
        _project.VoiceMap = null;
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_NGTWIT00");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(editor.GetVisualDescendants().OfType<ColorView>().Any(c => c.IsEffectivelyVisible), Is.False);

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00")]
    [TestCase("S1ED_06_KYN")]
    public void VoicedLineEditor_ChangesAreSaved(string name)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);
        string initialSource = _project.VoiceMap.GetSource();

        editorVm.Subtitle = "A saved subtitle.";
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(voicedLine.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "events", "24D.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(_project.VoiceMap.GetSource()));
            }
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("NGT_NGTWIT00", "ANZ_ANOTHER02", false, AdxEncoding.Standard)]
    [TestCase("NGT_NGTWIT00", "ANZ_ANOTHER02", true, AdxEncoding.Ahx10)]
    [TestCase("NGT_CMP00", "NGT_NGTWIT00", false, AdxEncoding.Standard)]
    public void VoicedLineEditor_ReplacementAndRestoreWork(string name, string replacementName, bool asAhx,
        AdxEncoding replacedType)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == name);
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        VoiceMapEntry entry = GetVoiceMapEntry(name);
        VoicedLineItem replacement = (VoicedLineItem)_project.Items.First(i => i.Name == replacementName);
        AdxEncoding initialType = voicedLine.AdxType;
        int initialTimer = entry.Timer;
        byte[] initialAudio = GetAudio(voicedLine);
        string wavFile = $"{name}_replacement.wav";
        WaveFileWriter.CreateWaveFile(wavFile, replacement.GetWaveProvider(_log));

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        voicedLine.Replace(wavFile, _project, $"{name}_cached.wav", _log, entry, asAhx);
        byte[] replacedAudio = GetAudio(voicedLine);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(voicedLine.AdxType, Is.EqualTo(replacedType));
            Assert.That(replacedAudio, Is.Not.EqualTo(initialAudio));
            Assert.That(entry.Timer, Is.EqualTo(GetVoiceMapEntry(replacementName).Timer).Within(20));
            Assert.That(voicedLine.UnsavedChanges, Is.True);
        }

        editorVm.RestoreCommand.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetAudio(voicedLine), Is.EqualTo(initialAudio));
            Assert.That(voicedLine.AdxType, Is.EqualTo(initialType));
            Assert.That(entry.Timer, Is.EqualTo(initialTimer));
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_AudioTypeIsUpdatedAfterRestoring()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_CMP00");
        const string wavFile = "NGT_CMP00_restore.wav";
        WaveFileWriter.CreateWaveFile(wavFile, voicedLine.GetWaveProvider(_log));
        voicedLine.Replace(wavFile, _project, "NGT_CMP00_restore_cached.wav", _log);

        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);
        Assert.That(editorVm.VcePlayer.TrackDetails, Is.EqualTo(Strings.AdxEncodingStandard));

        editorVm.RestoreCommand.Execute(null);
        Assert.That(editorVm.VcePlayer.TrackDetails, Is.EqualTo(Strings.AdxEncodingAhx11));

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_StereoReplacementIsConverted()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_NGTWIT00");
        string cachedFile = Path.Combine(_project.MainDirectory, "NGT_NGTWIT00.wav");
        string replacementFile = Path.Combine(_uiVals.AssetsDirectory, "music.wav");
        voicedLine.Replace(replacementFile, _project, cachedFile, _log, GetVoiceMapEntry("NGT_NGTWIT00"));

        AdxHeader header = new(File.ReadAllBytes(Path.Combine(_project.IterativeDirectory, voicedLine.VoiceFile)), _log);
        using WaveFileReader replacement = new(replacementFile);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(header.ChannelCount, Is.EqualTo(1));
            Assert.That(header.SampleRate, Is.EqualTo(SoundItem.MAX_SAMPLERATE));
            Assert.That((double)header.TotalSamples / header.SampleRate,
                Is.EqualTo(replacement.TotalTime.TotalSeconds).Within(0.1));
            Assert.That(GetVoiceMapEntry("NGT_NGTWIT00").Timer,
                Is.EqualTo((int)(replacement.TotalTime.TotalSeconds * 180 + 30)));
        }
    }

    [AvaloniaTest]
    public async Task VoicedLineEditor_VoicedLineCanBePlayedPausedAndStopped()
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "EPR_40_MNL");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button[] buttons = editor.FindDescendantOfType<SoundPlayerPanel>().GetVisualDescendants()
            .OfType<Button>().ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        buttons[0].Command?.Execute(null);
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[0].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[0].Command?.Execute(null);
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[1].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase(1)]
    [TestCase(2)]
    public async Task VoicedLineEditor_ButtonsAreResetWhenVoicedLineEnds(int timesPlayed)
    {
        VoicedLineItem voicedLine = (VoicedLineItem)_project.Items.First(i => i.Name == "NGT_NGTWIT00");
        VoicedLineEditorViewModel editorVm = new(voicedLine, _mainWindowViewModel, _log);

        VoicedLineEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button[] buttons = editor.FindDescendantOfType<SoundPlayerPanel>().GetVisualDescendants()
            .OfType<Button>().ToArray();
        for (int i = 0; i < timesPlayed; i++)
        {
            buttons[0].Command?.Execute(null);
            for (int j = 0; j < 25 && editorVm.VcePlayer.StopButtonEnabled; j++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200));
            }

            window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
                TestContext.CurrentContext.Test.Name, ref currentFrame);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(editorVm.VcePlayer.PlayPauseImagePath, Does.EndWith("Play.svg"));
                Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
            }
        }

        editorVm.VcePlayer.Dispose();
    }

    [AvaloniaTest]
    public void VoicedLineEditor_MultipleSubtitleChangesAreSaved()
    {
        string[] names = ["NGT_NGTWIT00", "S1ED_06_KYN", "NGT_CMP00"];
        VoicedLineItem[] voicedLines =
            names.Select(n => (VoicedLineItem)_project.Items.First(i => i.Name == n)).ToArray();
        for (int i = 0; i < voicedLines.Length; i++)
        {
            VoicedLineEditorViewModel editorVm = new(voicedLines[i], _mainWindowViewModel, _log)
            {
                Subtitle = $"Saved subtitle {i}",
            };
            editorVm.VcePlayer.Dispose();
        }
        Assert.That(voicedLines.Select(v => v.UnsavedChanges), Has.All.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(voicedLines.Select(v => v.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "events", "24D.s"));
            using (Assert.EnterMultipleScope())
            {
                foreach (string name in names)
                {
                    Assert.That(savedSource, Does.Contain(GetVoiceMapEntry(name).Subtitle.EscapeShiftJIS()));
                }
                Assert.That(names.Select(n => GetVoiceMapEntry(n).Subtitle), Is.Unique);
                Assert.That(savedSource, Is.EqualTo(_project.VoiceMap.GetSource()));
            }
        }
    }
}
