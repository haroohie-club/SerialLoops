using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.VisualTree;
using Codeuctivity.ImageSharpCompare;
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

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class PlaceEditorTests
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

        Mock<MainWindowViewModel> windowMock = new();
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);
    }

    private PlaceItem GetPlaceItem(string name, int grpIndex, string displayName)
    {
        GraphicsFile placeGrp = new() { Index = grpIndex, Name = $"{name}DNX" };
        placeGrp.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{name}.DNX")), 0, _log);
        return new(0, placeGrp) { DisplayName = displayName };
    }

    [AvaloniaTest]
    [TestCase("SYS_CMN_T_BUN", 0xBCB, "PLC_Literary Clubroom")]
    [TestCase("SYS_CMN_T_GRO", 0xBCF, "PLC_Sports Field")]
    public void PlaceEditor_PlaceNameIsTakenFromDisplayName(string name, int grpIndex, string displayName)
    {
        PlaceItem place = GetPlaceItem(name, grpIndex, displayName);
        PlaceEditorViewModel editorVm = new(place, _mainWindowViewModel, _log);

        PlaceEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.Multiple(() =>
        {
            Assert.That(editor.FindDescendantOfType<TextBox>()!.Text, Is.EqualTo(displayName[4..]));
            Assert.That(place.UnsavedChanges, Is.False);
        });
    }

    [AvaloniaTest]
    [TestCase("SYS_CMN_T_BUN", 0xBCB, "PLC_Literary Clubroom")]
    [TestCase("SYS_CMN_T_GRO", 0xBCF, "PLC_Sports Field")]
    public void PlaceEditor_PlaceNameCanBeChanged(string name, int grpIndex, string displayName)
    {
        PlaceItem place = GetPlaceItem(name, grpIndex, displayName);
        PlaceEditorViewModel editorVm = new(place, _mainWindowViewModel, _log);

        PlaceEditorView editor = new() { DataContext = editorVm };
        string newPlaceName = "Test Place";

        Window window = new() { Content = editor };
        window.Show();

        TextBox placeNameBox = editor.FindDescendantOfType<TextBox>();
        Assert.That(placeNameBox, Is.Not.Null);
        Assert.That(placeNameBox.Focus(), Is.True);
        placeNameBox.SelectAll();
        window.KeyTextInput(newPlaceName);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.Multiple(() =>
        {
            Assert.That(placeNameBox.Text, Is.EqualTo(newPlaceName));
            Assert.That(place.PlaceName, Is.EqualTo(newPlaceName));
            Assert.That(place.UnsavedChanges, Is.True);
        });
    }

    [AvaloniaTest]
    [TestCase("SYS_CMN_T_BUN", 0xBCB, "PLC_Literary Clubroom")]
    [TestCase("SYS_CMN_T_GRO", 0xBCF, "PLC_Sports Field")]
    public void PlaceEditor_PreviewChangesWithPlaceName(string name, int grpIndex, string displayName)
    {
        PlaceItem place = GetPlaceItem(name, grpIndex, displayName);
        PlaceEditorViewModel editorVm = new(place, _mainWindowViewModel, _log) { PlaceName = displayName[4..] };

        using MemoryStream initialPreview = new();
        editorVm.Preview.Encode(initialPreview, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialPreview.Seek(0, SeekOrigin.Begin);

        editorVm.PlaceName = "Test Place";
        using MemoryStream finalPreview = new();
        editorVm.Preview.Encode(finalPreview, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalPreview.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.Preview.Width, editorVm.Preview.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalPreview, initialPreview, maskImage);
        maskImage.Save($"{name}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_diff.png", "Diff mask of original and changed place graphics");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.Not.Zero);
    }

    [AvaloniaTest]
    [TestCase("SYS_CMN_T_BUN", 0xBCB, "PLC_Literary Clubroom")]
    [TestCase("SYS_CMN_T_GRO", 0xBCF, "PLC_Sports Field")]
    public void PlaceEditor_PreviewIsTheSameAfterReopening(string name, int grpIndex, string displayName)
    {
        PlaceItem place = GetPlaceItem(name, grpIndex, displayName);
        PlaceEditorViewModel editorVm = new(place, _mainWindowViewModel, _log);

        SKBitmap transparentPreview = editorVm.Preview.Copy();
        for (int y = 0; y < transparentPreview.Height; y++)
        {
            for (int x = 0; x < transparentPreview.Width; x++)
            {
                if (transparentPreview.GetPixel(x, y) == new SKColor(0, 249, 0))
                {
                    transparentPreview.SetPixel(x, y, SKColors.Transparent);
                }
            }
        }

        editorVm.PlaceName = "Test Place";

        using MemoryStream changedPreview = new();
        transparentPreview.Encode(changedPreview, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        changedPreview.Seek(0, SeekOrigin.Begin);

        PlaceEditorViewModel newEditorVm = new(place, _mainWindowViewModel, _log);
        using MemoryStream reopenedPreview = new();
        newEditorVm.Preview.Encode(reopenedPreview, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        reopenedPreview.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), editorVm.Preview.Width, editorVm.Preview.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(reopenedPreview, changedPreview, maskImage);
        maskImage.Save($"{name}_reopened_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_reopened_diff.png", "Diff mask of changed and reopened place graphics");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(10));
    }

    [AvaloniaTest]
    [TestCase("SYS_CMN_T_BUN", 0xBCB, "PLC_Literary Clubroom", "Test Place")]
    [TestCase("SYS_CMN_T_GRO", 0xBCF, "PLC_Sports Field", "Sports Field")]
    public void PlaceEditor_ChangesAreSaved(string name, int grpIndex, string displayName, string newPlaceName)
    {
        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.CurrentConfig = configFactory.LoadConfig(s => s, _log);
        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(PlaceEditorTests);

        PlaceItem place = GetPlaceItem(name, grpIndex, displayName);
        _project.Items = [place];
        _project.ItemNames = new() { { place.Name, displayName } };
        PlaceEditorViewModel editorVm = new(place, _mainWindowViewModel, _log) { PlaceName = newPlaceName };
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(place.UnsavedChanges, Is.False);
            Assert.That(place.DisplayName, Is.EqualTo($"PLC_{newPlaceName}"));
            Assert.That(_project.ItemNames[place.Name], Is.EqualTo($"PLC_{newPlaceName}"));
        }
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.png");
            string giFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.gi");
            Assert.That(File.Exists(pngFile), Is.True);
            using SKBitmap savedPlace = SKBitmap.Decode(pngFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(PlaceItem.Unscramble(savedPlace).Pixels.SequenceEqual(editorVm.Preview.Pixels), Is.True);
                Assert.That(File.ReadAllText(giFile), Is.EqualTo(place.PlaceGraphic.GetGraphicInfoFile()));
            }
        }

        Directory.Delete(_project.MainDirectory, true);
    }
}
