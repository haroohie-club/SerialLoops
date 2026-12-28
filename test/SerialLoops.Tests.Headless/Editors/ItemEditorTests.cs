using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Codeuctivity.ImageSharpCompare;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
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
using Image = Avalonia.Controls.Image;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class ItemEditorTests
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
        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        int offset = 0;
        grpMock.SetupMockedFile("ITM01.DNX", _uiVals.AssetsDirectory, 0x4F0, _log, ref offset);
        grpMock.SetupMockedFile("ITM11.DNX", _uiVals.AssetsDirectory, 0x4FA, _log, ref offset);
        _project.Grp = grpMock.Object;

        Mock<MainWindowViewModel> windowMock = new();
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.CurrentConfig = configFactory.LoadConfig(s => s, _log);
        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(ItemEditorTests);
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
    [TestCase("ITM01DNX", 1, 0x4F0)]
    [TestCase("ITM11DNX", 11, 0x4FA)]
    public void ItemEditor_ItemGraphicIsDisplayed(string name, int itemIndex, short grpIndex)
    {
        ItemItem item = new(name, itemIndex, grpIndex, _project);
        ItemEditorViewModel editorVm = new(item, _mainWindowViewModel, _log);

        ItemEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Image itemImage = editor.FindDescendantOfType<Image>();
        Assert.That(itemImage, Is.Not.Null);
        Assert.That(itemImage.Source, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(itemImage.Source.Size.Width, Is.EqualTo(item.ItemGraphic.Width));
            Assert.That(itemImage.Source.Size.Height, Is.EqualTo(item.ItemGraphic.Height));
        }
    }

    [AvaloniaTest]
    [TestCase("ITM01DNX", 1, 0x4F0)]
    [TestCase("ITM11DNX", 11, 0x4FA)]
    public void ItemEditor_ReplacementIsApproximatelyIdempotent(string name, int itemIndex, short grpIndex)
    {
        ItemItem item = new(name, itemIndex, grpIndex, _project);
        ItemEditorViewModel editorVm = new(item, _mainWindowViewModel, _log);

        using MemoryStream initialItem = new();
        editorVm.ItemBitmap.Encode(initialItem, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialItem.Seek(0, SeekOrigin.Begin);

        item.SetImage(SKBitmap.Decode(initialItem.ToArray()), new TestProgressTracker(), _log, _project.Localize);
        using MemoryStream finalItem = new();
        editorVm.ItemBitmap.Encode(finalItem, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalItem.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.ItemBitmap.Width, editorVm.ItemBitmap.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalItem, initialItem, maskImage);
        maskImage.Save($"{name}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_diff.png", "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(0.5));
    }

    [AvaloniaTest]
    [TestCase("colorful.jpg", "ITM01DNX", 1, 0x4F0, 10)]
    [TestCase("too-colorful.jpg", "ITM01DNX", 1, 0x4F0, 25)]
    [TestCase("pattern.png", "ITM11DNX", 11, 0x4FA, 10)]
    public void ItemEditor_ReplacementIsAccurate(string replacementImage, string name, int itemIndex, short grpIndex,
        int threshold)
    {
        ItemItem item = new(name, itemIndex, grpIndex, _project);
        ItemEditorViewModel editorVm = new(item, _mainWindowViewModel, _log);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, replacementImage));
        SKBitmap replacement = SKBitmap.Decode(fs)
            .Resize(new SKSizeI(editorVm.ItemBitmap.Width, editorVm.ItemBitmap.Height), SKSamplingOptions.Default);
        using MemoryStream initialItem = new();
        replacement.Encode(initialItem, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialItem.Seek(0, SeekOrigin.Begin);
        item.SetImage(replacement, new TestProgressTracker(), _log, _project.Localize);

        using MemoryStream finalItem = new();
        editorVm.ItemBitmap.Encode(finalItem, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalItem.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.ItemBitmap.Width, editorVm.ItemBitmap.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalItem, initialItem, maskImage);
        maskImage.Save($"{name}_{replacementImage}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_{replacementImage}_diff.png",
            "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(threshold));
    }

    [AvaloniaTest]
    [TestCase("ITM01DNX", 1, 0x4F0)]
    [TestCase("ITM11DNX", 11, 0x4FA)]
    public void ItemEditor_ReplacementIsWrittenToProject(string name, int itemIndex, short grpIndex)
    {
        ItemItem item = new(name, itemIndex, grpIndex, _project);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, "colorful.jpg"));
        SKBitmap replacement = SKBitmap.Decode(fs).Resize(new SKSizeI(item.ItemGraphic.Width, item.ItemGraphic.Height),
            SKSamplingOptions.Default);
        item.SetImage(replacement, new TestProgressTracker(), _log, _project.Localize);
        item.Write(_project, _log);

        using MemoryStream itemStream = new();
        item.ItemGraphic.GetImage().Encode(itemStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);

        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.png");
            string giFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.gi");
            Assert.Multiple(() =>
            {
                Assert.That(File.Exists(pngFile), Is.True);
                Assert.That(File.Exists(giFile), Is.True);
            });

            itemStream.Seek(0, SeekOrigin.Begin);
            using MemoryStream writtenStream = new(File.ReadAllBytes(pngFile));
            ICompareResult diff = ImageSharpCompare.CalcDiff(writtenStream, itemStream);
            _log.Log($"Mean error: {diff.MeanError}");
            Assert.That(diff.MeanError, Is.Zero);
            Assert.That(File.ReadAllText(giFile), Is.EqualTo(item.ItemGraphic.GetGraphicInfoFile()));
        }
    }

    [AvaloniaTest]
    [TestCase("ITM01DNX", 1, 0x4F0)]
    [TestCase("ITM11DNX", 11, 0x4FA)]
    public void ItemEditor_ChangesAreSaved(string name, int itemIndex, short grpIndex)
    {
        ItemItem item = new(name, itemIndex, grpIndex, _project);
        _project.Items = [item];

        SKBitmap replacement = SKBitmap.Decode(Path.Combine(_uiVals.AssetsDirectory, "colorful.jpg"))
            .Resize(new SKSizeI(item.ItemGraphic.Width, item.ItemGraphic.Height), SKSamplingOptions.Default);
        item.SetImage(replacement, new TestProgressTracker(), _log, _project.Localize);
        item.UnsavedChanges = true;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(item.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.png");
            string giFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.gi");
            Assert.That(File.Exists(pngFile), Is.True);
            using SKBitmap savedItem = SKBitmap.Decode(pngFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedItem.Pixels.SequenceEqual(item.ItemGraphic.GetImage().Pixels), Is.True);
                Assert.That(File.ReadAllText(giFile), Is.EqualTo(item.ItemGraphic.GetGraphicInfoFile()));
            }
        }
    }
}
