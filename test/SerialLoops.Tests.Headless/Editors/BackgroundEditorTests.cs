using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Codeuctivity.ImageSharpCompare;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
using HaruhiChokuretsuLib.Util;
using Moq;
using NUnit.Framework;
using SerialLoops.Assets;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SkiaSharp;
using IO = SerialLoops.Lib.IO;
using Image = Avalonia.Controls.Image;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class BackgroundEditorTests
{
    private UiVals _uiVals;
    private TestConsoleLogger _log;
    private MainWindowViewModel _mainWindowViewModel;
    private Project _project;

    private BgTableFile _bgTableFile;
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

        _bgTableFile = new();
        _bgTableFile.Initialize(await File.ReadAllBytesAsync(Path.Combine(_uiVals.AssetsDirectory, "BGTBL.bin")), 1, _log);
    }

    [SetUp]
    public void Setup()
    {
        Mock<Project> projectMock = new();
        projectMock.SetupCommonMocks();
        _project = projectMock.Object;
        _project.SetupMockedProperties(_uiVals);
        _project.Extra = _extra;
        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        grpMock.SetupGrpMock(_uiVals.AssetsDirectory, _log);
        _project.Grp = grpMock.Object;

        Mock<MainWindowViewModel> windowMock = new();
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);
    }

    [AvaloniaTest, Parallelizable(ParallelScope.All)]
    [TestCase("KBG00", 0xB6, "KINETIC_SCREEN")]
    [TestCase("BG_ROUD2", 0x4C, "TEX_BG")]
    [TestCase("BG_OKUD0", 0x2F, "TEX_BG")]
    [TestCase("EV352", 0x11B, "TEX_CG")]
    [TestCase("EV150_D", 0xE2, "TEX_CG_DUAL_SCREEN")]
    [TestCase("EV285", 0x106, "TEX_CG_WIDE")]
    [TestCase("EV381", 0x125, "TEX_CG_SINGLE")]
    public void BackgroundEditor_ReplacementIsApproximatelyIdempotent(string name, int bgTableIndex, string type)
    {
        BackgroundItem bgItem = new(name, bgTableIndex, _bgTableFile.BgTableEntries[bgTableIndex], _project);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        using MemoryStream initialBg = new();
        editorVm.BgBitmap.Encode(initialBg, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        string filePath = $"{name}.png";
        File.WriteAllBytes(filePath, initialBg.ToArray());
        initialBg.Seek(0, SeekOrigin.Begin);

        Assert.That(bgItem.SetBackground(SKBitmap.Decode(File.ReadAllBytes(filePath)),
            new TestProgressTracker(), _log, _project.Localize), Is.True);
        using MemoryStream finalBg = new();
        editorVm.BgBitmap.Encode(finalBg, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalBg.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.BgBitmap.Width, editorVm.BgBitmap.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalBg, initialBg, maskImage);
        maskImage.Save($"{name}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_diff.png", "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(0.5));

        File.Delete(filePath);
    }

    [AvaloniaTest, Parallelizable(ParallelScope.Self)]
    [TestCase("colorful.jpg", "BG_ROUD2", 0x4C, 10, "TEX_BG")]
    [TestCase("too-colorful.jpg", "BG_ROUD2", 0x4C, 25, "TEX_BG")]
    [TestCase("colorful.jpg", "EV352", 0x4C, 10, "TEX_CG")]
    [TestCase("too-colorful.jpg", "EV352", 0x4C, 25, "TEX_CG")]
    [TestCase("pattern.png", "KBG00", 0xB6, 10, "KINETIC_SCREEN")]
    public void BackgroundEditor_ReplacementIsAccurate(string replacementImage, string name, int bgTableIndex, int threshold, string type)
    {
        BackgroundItem bgItem = new(name, bgTableIndex, _bgTableFile.BgTableEntries[bgTableIndex], _project);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, replacementImage));
        using MemoryStream initialBg = new(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, replacementImage)));
        bgItem.SetBackground(SKBitmap.Decode(fs), new ProgressDialogViewModel("Test"), _log, _project.Localize);

        using MemoryStream finalBg = new();
        editorVm.Bg.GetBackground().Encode(finalBg, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalBg.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.BgBitmap.Width, editorVm.BgBitmap.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalBg, initialBg, maskImage);
        maskImage.Save($"{name}_{replacementImage}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_{replacementImage}_diff.png", "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(threshold));
    }

    [AvaloniaTest]
    public void BackgroundEditor_KbgReplacementFailsOnComplexImageButDoesntThrow()
    {
        BackgroundItem bgItem = new("KBG00", 0xB6, _bgTableFile.BgTableEntries[0xB6], _project);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, "too-colorful.jpg"));
        using MemoryStream initialBg = new();
        editorVm.BgBitmap.Encode(initialBg, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialBg.Seek(0, SeekOrigin.Begin);
        Assert.DoesNotThrow(() => bgItem.SetBackground(SKBitmap.Decode(fs), new ProgressDialogViewModel("Test"), _log, _project.Localize));

        using MemoryStream finalBg = new();
        editorVm.BgBitmap.Encode(finalBg, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalBg.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.BgBitmap.Width, editorVm.BgBitmap.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalBg, initialBg, maskImage);
        maskImage.Save("KBG00_failed_replacement_diff.png", new PngEncoder());
        TestContext.AddTestAttachment("KBG00_failed_replacement_diff.png", "Diff mask of original image and itself (as replacement should have failed)");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.Zero);
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2, "TEX_CG_DUAL_SCREEN")]
    [TestCase("EV285", 0x106, "TEX_CG_WIDE")]
    [TestCase("EV381", 0x125, "TEX_CG_SINGLE")]
    public void BackgroundEditor_CgNameCanBeChanged(string name, int bgTableIndex, string type)
    {
        BackgroundItem bgItem = new(name, bgTableIndex, _bgTableFile.BgTableEntries[bgTableIndex], _project);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        BackgroundEditorView editor = new() { DataContext = editorVm };
        string newCgName = "Test CG";

        Window window = new() { Content = editor };
        window.Show();

        Assert.That(editor.CgBox.Focus(), Is.True);
        editor.CgBox.SelectAll();
        window.KeyTextInput(newCgName);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.Multiple(() =>
        {
            Assert.That(editor.CgBox.Text, Is.EqualTo(newCgName));
            Assert.That(_extra.Cgs.First(c => c.BgId == bgTableIndex).Name, Is.EqualTo(newCgName.GetOriginalString(_project)));
        });
    }

    [AvaloniaTest]
    [TestCase("KBG00", 0xB6, "KINETIC_SCREEN")]
    [TestCase("BG_ROUD2", 0x4C, "TEX_BG")]
    [TestCase("BG_OKUD0", 0x2F, "TEX_BG")]
    public void BackgroundEditor_CgBoxNotVisibleOnNonCg(string name, int bgTableIndex, string type)
    {
        BackgroundItem bgItem = new(name, bgTableIndex, _bgTableFile.BgTableEntries[bgTableIndex], _project);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        BackgroundEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"), TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(editor.CgPanel.IsVisible, Is.False);
    }

    private void SetupProjectFiles()
    {
        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.CurrentConfig = configFactory.LoadConfig(s => s, _log);
        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(BackgroundEditorTests);

        _project.Extra = new() { Index = 0x06F };
        _project.Extra.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "EXTRA.bin")), 0, _log);

        Mock<ArchiveFile<GraphicsFile>> grpMock = Mock.Get(_project.Grp);
        int offset = 0;
        grpMock.SetupMockedFile("THM150.DNX", _uiVals.AssetsDirectory, 0xD29, _log, ref offset);
        grpMock.SetupMockedFile("THM285.DNX", _uiVals.AssetsDirectory, 0xD4D, _log, ref offset);
        grpMock.SetupMockedFile("THM381.DNX", _uiVals.AssetsDirectory, 0xD6C, _log, ref offset);
    }

    private BackgroundItem GetBackgroundItem(string name, int bgTableIndex)
    {
        return new(name, bgTableIndex, _bgTableFile.BgTableEntries[bgTableIndex], _project);
    }

    private SKBitmap GetReplacement(BackgroundItem bgItem, string replacementImage)
    {
        SKBitmap background = bgItem.GetBackground();
        return SKBitmap.Decode(Path.Combine(_uiVals.AssetsDirectory, replacementImage))
            .Resize(new SKSizeI(background.Width, background.Height), SKSamplingOptions.Default);
    }

    [AvaloniaTest]
    [TestCase("KBG00", 0xB6, "KINETIC_SCREEN", 256, 192)]
    [TestCase("BG_ROUD2", 0x4C, "TEX_BG", 256, 192)]
    [TestCase("BG_OKUD0", 0x2F, "TEX_BG", 256, 192)]
    [TestCase("EV150_D", 0xE2, "TEX_CG_DUAL_SCREEN", 256, 512)]
    [TestCase("EV285", 0x106, "TEX_CG_WIDE", 512, 192)]
    [TestCase("EV381", 0x125, "TEX_CG_SINGLE", 256, 256)]
    public void BackgroundEditor_BackgroundIsDisplayed(string name, int bgTableIndex, string type, int width,
        int height)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        BackgroundEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Image bgImage = editor.FindDescendantOfType<Image>();
        Assert.That(bgImage?.Source, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bgImage.Source.Size.Width, Is.EqualTo(width));
            Assert.That(bgImage.Source.Size.Height, Is.EqualTo(height));
            Assert.That(editor.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text),
                Does.Contain($"{bgTableIndex} (0x{bgTableIndex:X3}); {type}"));
            Assert.That(editorVm.DescriptionToolTip, Is.Not.Empty);
            Assert.That(bgItem.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2, 888, 96, 128)]
    [TestCase("EV285", 0x106, 960, 192, 96)]
    [TestCase("EV381", 0x125, 983, 96, 96)]
    public void BackgroundEditor_CgExtrasAreDisplayed(string name, int bgTableIndex, int flag, int thumbnailWidth,
        int thumbnailHeight)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);

        BackgroundEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor, Width = 800, Height = 900 };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        CgExtraData cg = _project.Extra.Cgs.First(c => c.BgId == bgTableIndex);
        Image thumbnailImage = editor.CgPanel.FindDescendantOfType<Image>();
        Assert.That(thumbnailImage?.Source, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editor.CgPanel.IsVisible, Is.True);
            Assert.That(editor.CgBox.Text, Is.EqualTo(cg.Name.GetSubstitutedString(_project)));
            Assert.That(editor.CgPanel.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text),
                Does.Contain(string.Format(Strings.EditorFlagIdLabel, flag - 1)));
            Assert.That(thumbnailImage.Source.Size.Width, Is.EqualTo(thumbnailWidth));
            Assert.That(thumbnailImage.Source.Size.Height, Is.EqualTo(thumbnailHeight));
            Assert.That(bgItem.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2)]
    [TestCase("EV381", 0x125)]
    public void BackgroundEditor_EmptyCgNameIsIgnored(string name, int bgTableIndex)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);
        string initialName = bgItem.CgName;
        string initialSource = _project.Extra.GetSource([]);

        editorVm.CgNameChangeCommand.Execute(string.Empty);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bgItem.CgName, Is.EqualTo(initialName));
            Assert.That(_project.Extra.GetSource([]), Is.EqualTo(initialSource));
            Assert.That(bgItem.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase("EV285", 0x106, 0xE2)]
    [TestCase("EV381", 0x125, 0x106)]
    public void BackgroundEditor_CgNameCanBeChangedAfterMatchingAnotherCg(string name, int bgTableIndex,
        int otherBgTableIndex)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);
        CgExtraData cg = _project.Extra.Cgs.First(c => c.BgId == bgTableIndex);
        CgExtraData otherCg = _project.Extra.Cgs.First(c => c.BgId == otherBgTableIndex);
        string otherName = otherCg.Name;

        editorVm.CgNameChangeCommand.Execute(otherName.GetSubstitutedString(_project));
        editorVm.CgNameChangeCommand.Execute("Test CG");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(cg.Name.GetSubstitutedString(_project), Is.EqualTo("Test CG"));
            Assert.That(otherCg.Name, Is.EqualTo(otherName));
        }
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2, 100)]
    [TestCase("EV285", 0x106, 30)]
    [TestCase("EV381", 0x125, 30)]
    public void BackgroundEditor_ThumbnailReplacementIsApproximatelyIdempotent(string name, int bgTableIndex, int threshold)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);

        using MemoryStream initialThumbnail = new();
        bgItem.GetThumbnail().Encode(initialThumbnail, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialThumbnail.Seek(0, SeekOrigin.Begin);

        Assert.That(bgItem.SetBackground(bgItem.GetBackground(), new TestProgressTracker(), _log, _project.Localize),
            Is.True);
        using MemoryStream finalThumbnail = new();
        bgItem.GetThumbnail().Encode(finalThumbnail, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalThumbnail.Seek(0, SeekOrigin.Begin);
        File.WriteAllBytes($"{name}_thumbnail.png", finalThumbnail.ToArray());
        TestContext.AddTestAttachment($"{name}_thumbnail.png", "Replaced thumbnail");

        ICompareResult diff = ImageSharpCompare.CalcDiff(finalThumbnail, initialThumbnail);
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(threshold));
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2)]
    [TestCase("EV285", 0x106)]
    [TestCase("EV381", 0x125)]
    public void BackgroundEditor_ReplacedThumbnailIsCentered(string name, int bgTableIndex)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);

        Assert.That(bgItem.SetBackground(GetReplacement(bgItem, "colorful.jpg"), new TestProgressTracker(), _log,
            _project.Localize), Is.True);
        SKBitmap thumbnail = bgItem.GetThumbnail();
        int[] visibleColumns = Enumerable.Range(0, thumbnail.Width).Where(x =>
            Enumerable.Range(0, thumbnail.Height).Any(y => thumbnail.GetPixel(x, y).Alpha > 0)).ToArray();
        Assert.That(visibleColumns[0], Is.EqualTo(thumbnail.Width - 1 - visibleColumns[^1]));
    }

    [AvaloniaTest]
    [TestCase("EV150_D", 0xE2)]
    [TestCase("EV285", 0x106)]
    [TestCase("EV381", 0x125)]
    public void BackgroundEditor_CgNameChangesAreSaved(string name, int bgTableIndex)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        _project.Items = [bgItem];
        BackgroundEditorViewModel editorVm = new(bgItem, _mainWindowViewModel, _project, _log);
        string initialSource = _project.Extra.GetSource([]);

        editorVm.CgNameChangeCommand.Execute("Test CG");
        Assert.That(bgItem.UnsavedChanges, Is.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(bgItem.UnsavedChanges, Is.False);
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

        Directory.Delete(_project.MainDirectory, true);
    }

    [AvaloniaTest]
    [TestCase("pattern.png", "KBG00", 0xB6, new[] { 0x50E })]
    [TestCase("colorful.jpg", "BG_ROUD2", 0x4C, new[] { 0x0B3, 0x0B4 })]
    [TestCase("colorful.jpg", "EV352", 0x11B, new[] { 0x387, 0x388 })]
    [TestCase("colorful.jpg", "EV150_D", 0xE2, new[] { 0x317, 0x318, 0xD29 })]
    [TestCase("colorful.jpg", "EV285", 0x106, new[] { 0x35D, 0x35E, 0xD4D })]
    [TestCase("colorful.jpg", "EV381", 0x125, new[] { 0x397, 0xD6C })]
    public void BackgroundEditor_ReplacementIsSaved(string replacementImage, string name, int bgTableIndex,
        int[] graphicIndices)
    {
        SetupProjectFiles();
        BackgroundItem bgItem = GetBackgroundItem(name, bgTableIndex);
        _project.Items = [bgItem];

        Assert.That(bgItem.SetBackground(GetReplacement(bgItem, replacementImage), new TestProgressTracker(), _log,
            _project.Localize), Is.True);
        bgItem.UnsavedChanges = true;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(bgItem.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string graphicsDirectory = Path.Combine(directory, "assets", "graphics");
            foreach (int index in graphicIndices)
            {
                GraphicsFile graphic = _project.Grp.GetFileByIndex(index);
                string pngFile = Path.Combine(graphicsDirectory, $"{index:X3}.png");
                string giFile = Path.Combine(graphicsDirectory, $"{index:X3}.gi");
                Assert.That(File.Exists(pngFile), Is.True);
                Assert.That(File.Exists(giFile), Is.True);
                using SKBitmap savedGraphic = SKBitmap.Decode(pngFile);
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(savedGraphic.Pixels.SequenceEqual(graphic.GetImage().Pixels), Is.True, $"{index:X3}");
                    Assert.That(File.ReadAllText(giFile), Is.EqualTo(graphic.GetGraphicInfoFile()), $"{index:X3}");
                }
            }

            if (bgItem.BackgroundType == BgType.KINETIC_SCREEN)
            {
                Assert.That(File.ReadAllText(Path.Combine(graphicsDirectory, "50D.scr")),
                    Is.EqualTo(JsonSerializer.Serialize(bgItem.Graphic2.ScreenData)));
            }
        }

        Directory.Delete(_project.MainDirectory, true);
    }

    [AvaloniaTest]
    public void BackgroundEditor_CgAndBgmNameChangesAreSavedTogether()
    {
        SetupProjectFiles();
        string bgmFile = Path.Combine("rom", "data", "bgm", "BGM027.bin");
        IO.CopyFileToDirectories(_project, Path.Combine(_uiVals.AssetsDirectory, "BGM027.bin"), bgmFile, _log);
        BackgroundItem bgItem = GetBackgroundItem("EV381", 0x125);
        BackgroundMusicItem bgm = new(Path.Combine(_project.IterativeDirectory, bgmFile), 19, _project);
        _project.Items = [bgm, bgItem];

        BackgroundEditorViewModel bgEditorVm = new(bgItem, _mainWindowViewModel, _project, _log);
        bgEditorVm.CgNameChangeCommand.Execute("Test CG");
        BackgroundMusicEditorViewModel bgmEditorVm =
            new(bgm, _mainWindowViewModel, _project, _log, initializePlayer: false);
        bgmEditorVm.BgmPlayer.TrackNameCommand.Execute("Test BGM");
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(_project.Items.Select(i => i.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "data", "06F.s"));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Does.Contain("Test CG".GetOriginalString(_project).EscapeShiftJIS()));
                Assert.That(savedSource, Does.Contain("Test BGM".GetOriginalString(_project).EscapeShiftJIS()));
            }
        }

        Directory.Delete(_project.MainDirectory, true);
    }

    [AvaloniaTest]
    public void BackgroundEditor_MultipleBackgroundsAreSaved()
    {
        SetupProjectFiles();
        BackgroundItem[] bgItems =
            [GetBackgroundItem("EV150_D", 0xE2), GetBackgroundItem("EV381", 0x125), GetBackgroundItem("EV285", 0x106)];
        _project.Items = [.. bgItems];

        string[] newNames = ["First CG", "Second CG"];
        for (int i = 0; i < newNames.Length; i++)
        {
            BackgroundEditorViewModel editorVm = new(bgItems[i], _mainWindowViewModel, _project, _log);
            editorVm.CgNameChangeCommand.Execute(newNames[i]);
        }
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(bgItems.Select(b => b.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "data", "06F.s"));
            using (Assert.EnterMultipleScope())
            {
                foreach (string newName in newNames)
                {
                    Assert.That(savedSource, Does.Contain(newName.GetOriginalString(_project).EscapeShiftJIS()));
                }
                Assert.That(File.Exists(Path.Combine(directory, "assets", "graphics", "317.png")), Is.True);
                Assert.That(File.Exists(Path.Combine(directory, "assets", "graphics", "397.png")), Is.True);
                Assert.That(File.Exists(Path.Combine(directory, "assets", "graphics", "35D.png")), Is.False);
            }
        }

        Directory.Delete(_project.MainDirectory, true);
    }
}
