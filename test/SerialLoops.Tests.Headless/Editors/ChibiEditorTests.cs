using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Codeuctivity.ImageSharpCompare;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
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
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SkiaSharp;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class ChibiEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;
    private ChibiItem _chibi;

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
        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        int offset = 0;
        grpMock.SetupMockedFile("KYN_00_BL.BNA", _uiVals.AssetsDirectory, 0x5ED, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_BL.DNX", _uiVals.AssetsDirectory, 0x5EE, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_BR.BNA", _uiVals.AssetsDirectory, 0x5EF, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_BR.DNX", _uiVals.AssetsDirectory, 0x5F0, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_UL.BNA", _uiVals.AssetsDirectory, 0x5F1, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_UL.DNX", _uiVals.AssetsDirectory, 0x5F2, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_UR.BNA", _uiVals.AssetsDirectory, 0x5F3, _log, ref offset);
        grpMock.SetupMockedFile("KYN_00_UR.DNX", _uiVals.AssetsDirectory, 0x5F4, _log, ref offset);
        grpMock.SetupMockedFile("KYN_04_BL.BNA", _uiVals.AssetsDirectory, 0x60D, _log, ref offset);
        grpMock.SetupMockedFile("KYN_04_BL.DNX", _uiVals.AssetsDirectory, 0x60E, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files = [];
        _project.Evt = new() { Files = [] };
        _project.Dat = new() { Files = [] };
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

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
        _project.Name = nameof(ChibiEditorTests);

        Chibi chibi = new()
        {
            ChibiEntries =
            [
                new() { Animation = 0x5ED, Texture = 0x5EE },
                new() { Animation = 0x5EF, Texture = 0x5F0 },
                new() { Animation = 0x5F1, Texture = 0x5F2 },
                new() { Animation = 0x5F3, Texture = 0x5F4 },
                new() { Animation = 0x60D, Texture = 0x60E },
            ],
        };
        _chibi = new(chibi, 0, _project);
        _project.Items = [_chibi];
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    [AvaloniaTest]
    public void ChibiEditor_AnimationCanBeChanged()
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        ChibiEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ComboBox animationBox = editor.FindDescendantOfType<ComboBox>();
        Assert.That(animationBox, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.ChibiAnimationNames, Is.EqualTo(new[] { "KYN_00", "KYN_04" }));
            Assert.That(animationBox.SelectedItem, Is.EqualTo("KYN_00"));
            Assert.That(editorVm.ChibiFrames.Select(f => f.Frame),
                Is.EqualTo(_chibi.ChibiAnimations["KYN_00_BL"].Select(f => f.Frame)));
        }

        string initialToolTip = editorVm.SelectedAnimToolTip;
        animationBox.SelectedItem = "KYN_04";
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SelectedAnimation, Is.EqualTo("KYN_04"));
            Assert.That(editorVm.SelectedAnimToolTip, Is.Not.EqualTo(initialToolTip));
            Assert.That(editorVm.ChibiFrames.Select(f => f.Frame),
                Is.EqualTo(_chibi.ChibiAnimations["KYN_04_BL"].Select(f => f.Frame)));
            Assert.That(_chibi.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase(ChibiItem.Direction.DOWN_RIGHT, "KYN_00_BR")]
    [TestCase(ChibiItem.Direction.UP_LEFT, "KYN_00_UL")]
    [TestCase(ChibiItem.Direction.UP_RIGHT, "KYN_00_UR")]
    public void ChibiEditor_DirectionCanBeChanged(ChibiItem.Direction direction, string animationName)
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        ChibiEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        ListBox directionBox = editor.FindDescendantOfType<ChibiDirectionSelector>()!.FindDescendantOfType<ListBox>();
        Assert.That(directionBox, Is.Not.Null);
        directionBox.SelectedItem = editorVm.DirectionSelector.Directions.First(d => d.Direction == direction);

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.ChibiFrames.Select(f => f.Frame),
                Is.EqualTo(_chibi.ChibiAnimations[animationName].Select(f => f.Frame)));
            Assert.That(editorVm.ChibiFrames.Select(f => f.Timing),
                Is.EqualTo(_chibi.ChibiAnimations[animationName].Select(f => (int)f.Timing)));
            Assert.That(_chibi.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    public void ChibiEditor_UnavailableDirectionsAreDisabled()
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        ChibiEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        Assert.That(editorVm.DirectionSelector.Directions.All(d => d.Enabled), Is.True);
        editorVm.DirectionSelector.SelectedDirection =
            editorVm.DirectionSelector.Directions.First(d => d.Direction == ChibiItem.Direction.UP_RIGHT);

        editorVm.SelectedAnimation = "KYN_04";
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ListBox directionBox = editor.FindDescendantOfType<ChibiDirectionSelector>()!.FindDescendantOfType<ListBox>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.DirectionSelector.SelectedDirection.Direction,
                Is.EqualTo(ChibiItem.Direction.DOWN_LEFT));
            for (int i = 0; i < editorVm.DirectionSelector.Directions.Count; i++)
            {
                Assert.That(directionBox!.ContainerFromIndex(i)!.IsEnabled,
                    Is.EqualTo(editorVm.DirectionSelector.Directions[i].Direction == ChibiItem.Direction.DOWN_LEFT));
            }
        }
    }

    [AvaloniaTest]
    public void ChibiEditor_FrameTimingCanBeChanged()
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        ChibiEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        NumericUpDown timingBox = editor.FindDescendantOfType<NumericUpDown>();
        Assert.That(timingBox, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(timingBox.Value, Is.EqualTo(_chibi.ChibiAnimations["KYN_00_BL"][0].Timing));
            Assert.That(_chibi.UnsavedChanges, Is.False);
        }

        const int newTiming = 60;
        timingBox.Value = newTiming;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.ChibiFrames[0].Timing, Is.EqualTo(newTiming));
            Assert.That(editorVm.AnimatedChibi.FramesWithTimings[0].Timing, Is.EqualTo(newTiming));
            Assert.That(_chibi.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase("KYN_00_BL")]
    [TestCase("KYN_00_UR")]
    [TestCase("KYN_04_BL")]
    public void ChibiEditor_ReplacementIsApproximatelyIdempotent(string animationName)
    {
        List<(SKBitmap Frame, short Timing)> initialFrames = _chibi.ChibiAnimations[animationName];
        _chibi.SetChibiAnimation(animationName, initialFrames, _log);
        _chibi.Refresh(_project, _log);
        List<(SKBitmap Frame, short Timing)> finalFrames = _chibi.ChibiAnimations[animationName];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_chibi.ChibiEntryModifications[animationName], Is.True);
            Assert.That(finalFrames.Select(f => f.Timing), Is.EqualTo(initialFrames.Select(f => f.Timing)));
        }

        for (int i = 0; i < initialFrames.Count; i++)
        {
            using MemoryStream initialFrame = new();
            initialFrames[i].Frame.Encode(initialFrame, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
            initialFrame.Seek(0, SeekOrigin.Begin);
            using MemoryStream finalFrame = new();
            finalFrames[i].Frame.Encode(finalFrame, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
            finalFrame.Seek(0, SeekOrigin.Begin);

            Image<Rgb24> maskImage = new(new(), initialFrames[i].Frame.Width, initialFrames[i].Frame.Height);
            ICompareResult diff = ImageSharpCompare.CalcDiff(finalFrame, initialFrame, maskImage);
            maskImage.Save($"{animationName}_{i}_diff.png", new PngEncoder());
            TestContext.AddTestAttachment($"{animationName}_{i}_diff.png",
                "Diff mask of original and replaced frames");
            _log.Log($"Mean error: {diff.MeanError}");
            Assert.That(diff.MeanError, Is.LessThan(0.5));
        }
    }

    [AvaloniaTest]
    [TestCase(ChibiItem.Direction.DOWN_LEFT, "5ED")]
    [TestCase(ChibiItem.Direction.UP_RIGHT, "5F3")]
    public void ChibiEditor_TimingChangesAreSaved(ChibiItem.Direction direction, string animationIndex)
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        if (editorVm.DirectionSelector.SelectedDirection.Direction != direction)
        {
            editorVm.DirectionSelector.SelectedDirection =
                editorVm.DirectionSelector.Directions.First(d => d.Direction == direction);
        }

        const int newTiming = 60;
        editorVm.ChibiFrames[0].Timing = newTiming;
        int[] timings = editorVm.ChibiFrames.Select(f => f.Timing).ToArray();
        Assert.That(_chibi.UnsavedChanges, Is.True);

        _mainWindowViewModel.SaveProjectCommand.Execute(null);
        Assert.That(_chibi.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string bnaFile = Path.Combine(directory, "assets", "graphics", $"{animationIndex}.bna");
            Assert.That(File.Exists(bnaFile), Is.True);

            GraphicsFile savedAnimation = new() { Name = "SAVEDBNA" };
            savedAnimation.Initialize(File.ReadAllBytes(bnaFile), 0, _log);
            Assert.That(savedAnimation.AnimationEntries.Select(a => (int)((FrameAnimationEntry)a).Time),
                Is.EqualTo(timings));
        }
    }

    [AvaloniaTest]
    [TestCase(ChibiItem.Direction.DOWN_LEFT, "KYN_00_BL")]
    [TestCase(ChibiItem.Direction.UP_RIGHT, "KYN_00_UR")]
    public void ChibiEditor_TimingChangesPersistAfterReopening(ChibiItem.Direction direction, string animationName)
    {
        ChibiEditorViewModel editorVm = new(_chibi, _mainWindowViewModel, _log);
        if (editorVm.DirectionSelector.SelectedDirection.Direction != direction)
        {
            editorVm.DirectionSelector.SelectedDirection =
                editorVm.DirectionSelector.Directions.First(d => d.Direction == direction);
        }

        const int newTiming = 60;
        editorVm.ChibiFrames[0].Timing = newTiming;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        ChibiEditorViewModel newEditorVm = new(_chibi, _mainWindowViewModel, _log);
        if (newEditorVm.DirectionSelector.SelectedDirection.Direction != direction)
        {
            newEditorVm.DirectionSelector.SelectedDirection =
                newEditorVm.DirectionSelector.Directions.First(d => d.Direction == direction);
        }
        using (Assert.EnterMultipleScope())
        {
            Assert.That(newEditorVm.ChibiFrames[0].Timing, Is.EqualTo(newTiming));
            Assert.That(_chibi.ChibiAnimations[animationName][0].Timing, Is.EqualTo(newTiming));
        }
    }

    [AvaloniaTest]
    [TestCase("KYN_00_BL", 0x5EE)]
    [TestCase("KYN_00_UR", 0x5F4)]
    [TestCase("KYN_04_BL", 0x60E)]
    public void ChibiEditor_SavedTextureMatchesOriginal(string animationName, int textureIndex)
    {
        GraphicsFile originalTexture = new() { Index = textureIndex, Name = $"{animationName}DNX" };
        originalTexture.Initialize(
            File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{animationName}.DNX")), 0, _log);

        _chibi.SetChibiAnimation(animationName,
            [.. _chibi.ChibiAnimations[animationName].Select(f => (f.Frame, (short)60))], _log);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", $"{textureIndex:X3}.png");
            string giFile = Path.Combine(directory, "assets", "graphics", $"{textureIndex:X3}.gi");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(File.Exists(pngFile), Is.True);
                Assert.That(File.Exists(giFile), Is.True);
            }

            GraphicsFile savedTexture = new() { Index = textureIndex, Name = $"{animationName}DNX" };
            savedTexture.Initialize(
                File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{animationName}.DNX")), 0, _log);
            JsonSerializer.Deserialize<GraphicInfo>(File.ReadAllText(giFile)).Set(savedTexture);
            savedTexture.SetImage(pngFile);
            Assert.That(savedTexture.GetBytes().Take(0x14), Is.EqualTo(originalTexture.GetBytes().Take(0x14)));
        }
    }
}
