using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Codeuctivity.ImageSharpCompare;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Audio.ADX;
using HaruhiChokuretsuLib.Util;
using Moq;
using NAudio.Wave;
using NUnit.Framework;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Lib.Util.WaveformRenderer;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Controls;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Dialogs;
using SerialLoops.Views.Editors;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SkiaSharp;
using IO = SerialLoops.Lib.IO;
using Image = SixLabors.ImageSharp.Image;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class BackgroundMusicEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private ExtraFile _extra;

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

        _extra = new();
        _extra.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "EXTRA.bin")), 0, _log);
    }

    [SetUp]
    public void Setup()
    {
        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        _project = projectMock.Object;
        _project.SetupMockedProperties(_uiVals);
        _project.Extra = _extra;

        Mock<MainWindowViewModel> windowMock = new() { CallBase = true };
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.CurrentConfig = configFactory.LoadConfig(s => s, _log);
        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(BackgroundMusicEditorTests);

        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM027.bin"), Path.Combine("original", "bgm", "BGM027.bin"), _log);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM030.bin"), Path.Combine("original", "bgm", "BGM030.bin"), _log);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM031.bin"), Path.Combine("original", "bgm", "BGM031.bin"), _log);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM027.bin"), Path.Combine("rom", "data", "bgm", "BGM027.bin"), _log);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM030.bin"), Path.Combine("rom", "data", "bgm", "BGM030.bin"), _log);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM031.bin"), Path.Combine("rom", "data", "bgm", "BGM031.bin"), _log);

        _project.Items =
        [
            new BackgroundMusicItem(Path.Combine(_project.IterativeDirectory, "rom", "data", "bgm", "BGM027.bin"), 19, _project),
            new BackgroundMusicItem(Path.Combine(_project.IterativeDirectory, "rom", "data", "bgm", "BGM030.bin"), 22, _project),
            new BackgroundMusicItem(Path.Combine(_project.IterativeDirectory, "rom", "data", "bgm", "BGM031.bin"), 23, _project),
        ];
    }

    [OneTimeTearDown]
    public void TearDown()
    {
        Directory.Delete(_project.MainDirectory, true);
    }

    [AvaloniaTest]
    [TestCase("BGM027", "Looping")]
    [TestCase("BGM030", "Non-Looping")]
    [TestCase("BGM031", "No Title")]
    public void BackgroundMusicEditor_ReplacementIsIdempotent(string bgmName, string loopingType)
    {
        BackgroundMusicItem bgm = (BackgroundMusicItem)_project.Items.First(i => i.Name == bgmName);
        Assert.That(bgm, Is.Not.Null);

        using MemoryStream originalStream = new();
        string wavFile = $"{bgmName}.wav";
        WaveFileWriter.CreateWaveFile(wavFile, bgm.GetWaveProvider(_log, false));
        Assert.That(File.Exists(wavFile), Is.True);
        using WaveFileReader originalWaveStream = new(wavFile);
        WaveformRenderer.Render(originalWaveStream, WaveFormRendererSettings.StandardSettings).Encode(originalStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        originalStream.Seek(0, SeekOrigin.Begin);
        Image originalWaveform = Image.Load(originalStream);
        originalWaveStream.Close();

        string replacedFile = $"{bgmName}_replaced.wav";
        bgm.Replace(wavFile, _project, replacedFile, false, 0, 0, _log, new TestProgressTracker(), new());
        using MemoryStream replacedStream = new();
        using WaveFileReader replacedWaveStream = new(replacedFile);
        Assert.That(File.Exists(replacedFile), Is.True);
        WaveformRenderer.Render(replacedWaveStream, WaveFormRendererSettings.StandardSettings).Encode(replacedStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        replacedStream.Seek(0, SeekOrigin.Begin);
        Image replacedWaveform = Image.Load(replacedStream);

        Image<Rgb24> maskImage = new(new(), originalWaveform.Width, originalWaveform.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(replacedWaveform, originalWaveform, maskImage);
        maskImage.Save($"{bgmName}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{bgmName}_diff.png", "Diff mask of original and replaced waveforms");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.Zero);
    }

    [AvaloniaTest]
    [TestCase("BGM027", "Looping")]
    [TestCase("BGM030", "Non-Looping")]
    [TestCase("BGM031", "No Title")]
    public void BackgroundMusicEditor_ReplacementAndRestoreWork(string bgmName, string loopingType)
    {
        BackgroundMusicItem bgm = (BackgroundMusicItem)_project.Items.First(i => i.Name == bgmName);
        Assert.That(bgm, Is.Not.Null);

        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);

        using MemoryStream originalStream = new();
        string wavFile = $"{bgmName}.wav";
        WaveFileWriter.CreateWaveFile(wavFile, bgm.GetWaveProvider(_log, false));
        Assert.That(File.Exists(wavFile), Is.True);
        using WaveFileReader originalWaveStream = new(wavFile);
        WaveformRenderer.Render(originalWaveStream, WaveFormRendererSettings.StandardSettings).Encode(originalStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        originalStream.Seek(0, SeekOrigin.Begin);
        Image originalWaveform = Image.Load(originalStream);
        originalWaveStream.Close();

        string replacedFile = $"{bgmName}_replaced.wav";
        bgm.Replace(Path.Combine(_uiVals.AssetsDirectory, "music.wav"), _project, replacedFile, false, 0, 0, _log, new TestProgressTracker(), CancellationToken.None);
        using MemoryStream replacedStream = new();
        using WaveFileReader replacedWaveStream = new(replacedFile);
        Assert.That(File.Exists(replacedFile), Is.True);
        WaveformRenderer.Render(replacedWaveStream, WaveFormRendererSettings.StandardSettings).Encode(replacedStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        replacedStream.Seek(0, SeekOrigin.Begin);
        Image replacedWaveform = Image.Load(replacedStream);
        replacedWaveStream.Close();

        Image<Rgb24> replacedMaskImage = new(new(), originalWaveform.Width, originalWaveform.Height);
        ICompareResult replacedDiff = ImageSharpCompare.CalcDiff(replacedWaveform, originalWaveform, replacedMaskImage);
        replacedMaskImage.Save($"{bgmName}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{bgmName}_diff.png", "Diff mask of original and replaced waveforms");
        _log.Log($"Mean error: {replacedDiff.MeanError}");
        Assert.That(replacedDiff.MeanError, Is.Not.Zero);

        editorVm.RestoreCommand.Execute(null);
        string restoredFile = $"{bgmName}_restored.wav";
        WaveFileWriter.CreateWaveFile(restoredFile, editorVm.Bgm.GetWaveProvider(_log, false));
        using MemoryStream restoredStream = new();
        using WaveFileReader restoredWaveStream = new(restoredFile);
        Assert.That(File.Exists(restoredFile), Is.True);
        WaveformRenderer.Render(restoredWaveStream, WaveFormRendererSettings.StandardSettings).Encode(restoredStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        restoredStream.Seek(0, SeekOrigin.Begin);
        Image restoredWaveform = Image.Load(restoredStream);

        Image<Rgb24> restoredMaskImage = new(new(), originalWaveform.Width, originalWaveform.Height);
        ICompareResult restoredDiff = ImageSharpCompare.CalcDiff(restoredWaveform, originalWaveform, restoredMaskImage);
        restoredMaskImage.Save($"{bgmName}_restore_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{bgmName}_restore_diff.png", "Diff mask of original and restored waveforms");
        _log.Log($"Mean error: {restoredDiff.MeanError}");
        Assert.That(restoredDiff.MeanError, Is.Zero);
    }

    [AvaloniaTest]
    [TestCase("BGM027")]
    [TestCase("BGM030")]
    public void BackgroundMusicEditor_CanChangeTitle(string bgmName)
    {
        BackgroundMusicItem bgm = (BackgroundMusicItem)_project.Items.First(i => i.Name == bgmName);
        Assert.That(bgm, Is.Not.Null);

        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        BackgroundMusicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        TextBox titleBox = editor.Player.Get<TextBox>("TrackNameBox");
        Assert.That(titleBox, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(titleBox.IsVisible, Is.True);
            Assert.That(titleBox.Text, Is.EqualTo(_extra.Bgms.First(b => b.Index == bgm.Index).Name.GetSubstitutedString(_project)));
        });

        const string newTitle = "BGM Title";
        titleBox.Focus();
        titleBox.SelectAll();
        window.KeyTextInput(newTitle);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.Multiple(() =>
        {
            Assert.That(_extra.Bgms.First(b => b.Index == bgm.Index).Name.GetSubstitutedString(_project), Is.EqualTo(newTitle));
            Assert.That(bgm.DisplayName, Does.EndWith(newTitle));
        });
    }

    [AvaloniaTest]
    public void BackgroundMusicEditor_TitleBoxNotVisibleWhenTrackHasNoTitle()
    {
        BackgroundMusicItem bgm = (BackgroundMusicItem)_project.Items.First(i => i.Name == "BGM031");
        Assert.That(bgm, Is.Not.Null);

        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        BackgroundMusicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox titleBox = editor.Player.Get<TextBox>("TrackNameBox");
        Assert.That(titleBox, Is.Not.Null);
        Assert.That(titleBox.IsVisible, Is.False);
    }

    [AvaloniaTest]
    public void BackgroundMusicEditor_CanOpenAfterProjectRename()
    {
        BackgroundMusicItem bgm = (BackgroundMusicItem)_project.Items.First(i => i.Name == "BGM031");
        Assert.That(bgm, Is.Not.Null);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };

        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        Mock<MainWindowViewModel> windowMock = new();
        MainWindowViewModel mainWindowVm = windowMock.Object;
        mainWindowVm.Window = new() { DataContext = mainWindowVm, ConfigurationFactory = configFactory };
        mainWindowVm.Window.Show();
        Directory.CreateDirectory(mainWindowVm.CurrentConfig.ProjectsDirectory);

        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        Project project = projectMock.Object;
        project.SetupMockedProperties(_uiVals);
        project.Extra = _extra;
        project.ConfigUser = mainWindowVm.CurrentConfig;
        mainWindowVm.OpenProject = project;
        Directory.CreateDirectory(Path.Combine(mainWindowVm.CurrentConfig.ProjectsDirectory, project.Name));
        project.Save(_log);

        mainWindowVm.RenameProjectCommand.Execute(null);
        mainWindowVm.Window.KeyTextInput("RenameTest");
        mainWindowVm.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "Enter");

        Assert.That(project.Name, Is.EqualTo("RenameTest"));
        BackgroundMusicEditorViewModel editorVm = new(bgm, mainWindowVm, _project, _log, initializePlayer: false);
        BackgroundMusicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        Assert.DoesNotThrow(window.Show);

        mainWindowVm.RenameProjectCommand.Execute(null);
        mainWindowVm.Window.KeyTextInput(nameof(BackgroundEditorTests));
        mainWindowVm.Window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "Enter");
    }

    private BackgroundMusicItem GetBackgroundMusicItem(string bgmName)
    {
        _project.Extra = new() { Index = 0x06F };
        _project.Extra.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "EXTRA.bin")), 0, _log);
        _project.Items =
        [
            .. _project.Items.Cast<BackgroundMusicItem>().Select(b => new BackgroundMusicItem(
                Path.Combine(_project.IterativeDirectory, b.BgmFile), b.Index, _project)),
        ];
        return (BackgroundMusicItem)_project.Items.First(i => i.Name == bgmName);
    }

    private async Task<T> GetDialog<T>() where T : Window
    {
        for (int i = 0; i < 50 && !_mainWindowViewModel.Window.OwnedWindows.OfType<T>().Any(); i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
        return _mainWindowViewModel.Window.OwnedWindows.OfType<T>().FirstOrDefault();
    }

    private static async Task WaitForReplacement(BackgroundMusicEditorViewModel editorVm, SoundPlayerPanelViewModel initialPlayer)
    {
        for (int i = 0; i < 50 && editorVm.BgmPlayer == initialPlayer; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }
        Assert.That(editorVm.BgmPlayer, Is.Not.EqualTo(initialPlayer));
    }

    [AvaloniaTest]
    [TestCase("BGM027", 19, 847)]
    [TestCase("BGM030", 22, 850)]
    public void BackgroundMusicEditor_BgmIsDisplayed(string bgmName, int index, int flag)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        BackgroundMusicEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        string[] text = editor.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        string title = _project.Extra.Bgms.First(b => b.Index == index).Name.GetSubstitutedString(_project);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.Player.Get<TextBox>("TrackNameBox").Text, Is.EqualTo(title));
            Assert.That(text, Does.Contain(bgmName));
            Assert.That(text, Does.Contain($"{flag - 1}"));
            Assert.That(bgm.DisplayName, Is.EqualTo($"{bgmName} - {title}"));
            Assert.That(bgm.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("BGM027")]
    [TestCase("BGM030")]
    public void BackgroundMusicEditor_EmptyTitleIsIgnored(string bgmName)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        string initialTitle = bgm.BgmName;
        string initialSource = _project.Extra.GetSource([]);

        editorVm.BgmPlayer.TrackNameCommand.Execute(string.Empty);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bgm.BgmName, Is.EqualTo(initialTitle));
            Assert.That(_project.Extra.GetSource([]), Is.EqualTo(initialSource));
            Assert.That(bgm.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("BGM027", 19, 22)]
    [TestCase("BGM030", 22, 19)]
    public void BackgroundMusicEditor_TitleCanBeChangedAfterMatchingAnotherTrack(string bgmName, int index, int otherIndex)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        BgmExtraData track = _project.Extra.Bgms.First(b => b.Index == index);
        BgmExtraData otherTrack = _project.Extra.Bgms.First(b => b.Index == otherIndex);
        string otherTitle = otherTrack.Name;

        editorVm.BgmPlayer.TrackNameCommand.Execute(otherTitle.GetSubstitutedString(_project));
        editorVm.BgmPlayer.TrackNameCommand.Execute("BGM Title");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(track.Name.GetSubstitutedString(_project), Is.EqualTo("BGM Title"));
            Assert.That(otherTrack.Name, Is.EqualTo(otherTitle));
        }
    }

    [AvaloniaTest]
    [TestCase("BGM027")]
    [TestCase("BGM030")]
    public void BackgroundMusicEditor_TitleChangesAreSaved(string bgmName)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        string initialSource = _project.Extra.GetSource([]);

        editorVm.BgmPlayer.TrackNameCommand.Execute("BGM Title");
        Assert.That(bgm.UnsavedChanges, Is.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(bgm.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "data", "06F.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(_project.Extra.GetSource([])));
            }
        }
    }

    [AvaloniaTest]
    [TestCase("BGM027", false, 0u, 0u)]
    [TestCase("BGM030", true, 32000u, 96000u)]
    public void BackgroundMusicEditor_ReplacementKeepsLoopSettings(string bgmName, bool loopEnabled, uint loopStart, uint loopEnd)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        byte[] initialBytes = File.ReadAllBytes(Path.Combine(_project.BaseDirectory, bgm.BgmFile));

        bgm.Replace(Path.Combine(_uiVals.AssetsDirectory, "music.wav"), _project, $"{bgmName}_loop.wav", loopEnabled, loopStart, loopEnd, _log, new TestProgressTracker(), CancellationToken.None);
        AdxWaveProvider provider = (AdxWaveProvider)bgm.GetWaveProvider(_log, false);
        byte[] replacedBytes = File.ReadAllBytes(Path.Combine(_project.BaseDirectory, bgm.BgmFile));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.LoopEnabled, Is.EqualTo(loopEnabled));
            if (loopEnabled)
            {
                Assert.That(provider.LoopStartSample, Is.EqualTo(loopStart));
                Assert.That(provider.LoopEndSample, Is.EqualTo(loopEnd));
            }
            Assert.That(replacedBytes.SequenceEqual(initialBytes), Is.False);
            Assert.That(replacedBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(_project.IterativeDirectory, bgm.BgmFile))), Is.True);
        }
    }

    private BackgroundMusicEditorViewModel OpenEditorWithPlayer(BackgroundMusicItem bgm)
    {
        _mainWindowViewModel.Window.Show();
        Directory.CreateDirectory(Path.Combine(_project.ConfigUser.CachesDirectory, "bgm"));
        File.Delete(Path.Combine(_project.ConfigUser.CachesDirectory, "bgm", $"{bgm.Name}.wav"));
        return new(bgm, _mainWindowViewModel, _project, _log);
    }

    [AvaloniaTest]
    [TestCase("BGM027")]
    [TestCase("BGM030")]
    public async Task BackgroundMusicEditor_LoopCanBeChanged(string bgmName)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = OpenEditorWithPlayer(bgm);
        SoundPlayerPanelViewModel initialPlayer = editorVm.BgmPlayer;
        bool initiallyEnabled = ((AdxWaveProvider)initialPlayer.Sound).LoopEnabled;

        editorVm.ManageLoopCommand.Execute(null);
        BgmLoopPropertiesDialog dialog = await GetDialog<BgmLoopPropertiesDialog>();
        Assert.That(dialog, Is.Not.Null);
        BgmLoopPropertiesDialogViewModel dialogVm = (BgmLoopPropertiesDialogViewModel)dialog.DataContext!;
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialogVm.LoopPreview.LoopEnabled, Is.EqualTo(initiallyEnabled));

        dialog.FindDescendantOfType<CheckBox>()!.IsChecked = true;
        dialog.StartSampleBox.Value = 2;
        dialog.EndSampleBox.Value = 6;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        uint startSample = dialogVm.LoopPreview.StartSample;
        uint endSample = dialogVm.LoopPreview.EndSample;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(startSample, Is.EqualTo(dialogVm.LoopPreview.GetSampleFromTimestamp(2)));
            Assert.That(endSample, Is.EqualTo(dialogVm.LoopPreview.GetSampleFromTimestamp(6)));
        }
        dialogVm.SaveCommand.Execute(dialog);
        await WaitForReplacement(editorVm, initialPlayer);

        AdxWaveProvider provider = (AdxWaveProvider)bgm.GetWaveProvider(_log, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.LoopEnabled, Is.True);
            Assert.That(provider.LoopStartSample, Is.EqualTo(startSample));
            Assert.That(provider.LoopEndSample, Is.EqualTo(endSample));
        }

        editorVm.BgmPlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("BGM030")]
    public async Task BackgroundMusicEditor_LoopCannotEndBeforeItStarts(string bgmName)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = OpenEditorWithPlayer(bgm);

        editorVm.ManageLoopCommand.Execute(null);
        BgmLoopPropertiesDialog dialog = await GetDialog<BgmLoopPropertiesDialog>();
        Assert.That(dialog, Is.Not.Null);
        BgmLoopPropertiesDialogViewModel dialogVm = (BgmLoopPropertiesDialogViewModel)dialog.DataContext!;

        dialog.EndSampleBox.Value = 1;
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(dialog.EndSampleBox.Value, Is.EqualTo(dialog.StartSampleBox.Value).Within(0.001m));
            Assert.That(dialogVm.LoopPreview.GetTimestampFromSample(dialogVm.LoopPreview.EndSample), Is.EqualTo((double)dialog.EndSampleBox.Value!).Within(0.001));
        }

        dialogVm.CancelCommand.Execute(dialog);
        editorVm.BgmPlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("BGM027", 50)]
    [TestCase("BGM030", 25)]
    public async Task BackgroundMusicEditor_VolumeCanBeAdjusted(string bgmName, int volume)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        BackgroundMusicEditorViewModel editorVm = OpenEditorWithPlayer(bgm);
        SoundPlayerPanelViewModel initialPlayer = editorVm.BgmPlayer;
        float initialAmplitude = bgm.GetWaveProvider(_log, false).GetMaxAmplitude(_log);

        editorVm.AdjustVolumeCommand.Execute(null);
        BgmVolumePropertiesDialog dialog = await GetDialog<BgmVolumePropertiesDialog>();
        Assert.That(dialog, Is.Not.Null);
        BgmVolumePropertiesDialogViewModel dialogVm = (BgmVolumePropertiesDialogViewModel)dialog.DataContext!;
        dialog.VolumeSlider.Value = volume;
        int currentFrame = 0;
        dialog.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(dialogVm.Volume, Is.EqualTo(volume));
        dialogVm.SaveCommand.Execute(dialog);
        await WaitForReplacement(editorVm, initialPlayer);

        Assert.That(bgm.GetWaveProvider(_log, false).GetMaxAmplitude(_log), Is.EqualTo(initialAmplitude * volume / 100).Within(0.05));

        editorVm.BgmPlayer.Dispose();
    }

    [AvaloniaTest]
    [TestCase("BGM030")]
    public async Task BackgroundMusicEditor_VolumeAdjustmentKeepsLoop(string bgmName)
    {
        BackgroundMusicItem bgm = GetBackgroundMusicItem(bgmName);
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, $"{bgmName}.bin"), bgm.BgmFile, _log);
        BackgroundMusicEditorViewModel editorVm = OpenEditorWithPlayer(bgm);
        SoundPlayerPanelViewModel initialPlayer = editorVm.BgmPlayer;
        AdxWaveProvider initialProvider = (AdxWaveProvider)initialPlayer.Sound;
        Assert.That(initialProvider.LoopEnabled, Is.True);

        editorVm.AdjustVolumeCommand.Execute(null);
        BgmVolumePropertiesDialog dialog = await GetDialog<BgmVolumePropertiesDialog>();
        Assert.That(dialog, Is.Not.Null);
        dialog.VolumeSlider.Value = 80;
        ((BgmVolumePropertiesDialogViewModel)dialog.DataContext!).SaveCommand.Execute(dialog);
        await WaitForReplacement(editorVm, initialPlayer);

        AdxWaveProvider provider = (AdxWaveProvider)bgm.GetWaveProvider(_log, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(provider.LoopEnabled, Is.True);
            Assert.That(provider.LoopStartSample, Is.EqualTo(initialProvider.LoopStartSample));
            Assert.That(provider.LoopEndSample, Is.EqualTo(initialProvider.LoopEndSample));
        }

        editorVm.BgmPlayer.Dispose();
    }

    [AvaloniaTest]
    public void BackgroundMusicEditor_MultipleTitleChangesAreSaved()
    {
        GetBackgroundMusicItem("BGM027");
        BackgroundMusicItem[] bgms = _project.Items.Cast<BackgroundMusicItem>().Where(b => b.Name != "BGM031").ToArray();
        string[] newTitles = ["First Title", "Second Title"];

        for (int i = 0; i < bgms.Length; i++)
        {
            BackgroundMusicEditorViewModel editorVm = new(bgms[i], _mainWindowViewModel, _project, _log, initializePlayer: false);
            editorVm.BgmPlayer.TrackNameCommand.Execute(newTitles[i]);
        }
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(bgms.Select(b => b.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "data", "06F.s"));
            foreach (string newTitle in newTitles)
            {
                Assert.That(savedSource, Does.Contain(newTitle.GetOriginalString(_project).EscapeShiftJIS()));
            }
        }
    }
}
