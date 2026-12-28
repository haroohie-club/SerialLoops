using System;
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
using SerialLoops.Assets;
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
public class SystemTextureEditorTests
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
        grpMock.SetupMockedFile("SYS_ADV_T08.DNX", _uiVals.AssetsDirectory, 0xB68, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B09.DNX", _uiVals.AssetsDirectory, 0xB82, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B36.DNX", _uiVals.AssetsDirectory, 0xBAA, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_T60.DNX", _uiVals.AssetsDirectory, 0xC14, _log, ref offset);
        grpMock.SetupMockedFile("XTR_ALB_B02.DNX", _uiVals.AssetsDirectory, 0xDE9, _log, ref offset);
        grpMock.SetupMockedFile("XTR_CHS_B01.DNX", _uiVals.AssetsDirectory, 0xDF6, _log, ref offset);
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
        _project.Name = nameof(SystemTextureEditorTests);

        _project.Items =
        [
            new SystemTextureItem(
                new() { Screen = SysTexScreen.TOP_SCREEN, GrpIndex = 0xB68, TileWidth = 32, TileHeight = 32 },
                _project, "SYSTEX_SYS_ADV_T08"),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xB82 },
                _project, "SYSTEX_SYS_CMN_B09"),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xBAA },
                _project, "SYSTEX_SYS_CMN_B36"),
            new SystemTextureItem(
                new() { Screen = SysTexScreen.TOP_SCREEN, GrpIndex = 0xC14, TileWidth = 64, TileHeight = 64 },
                _project, "SYSTEX_SYS_CMN_T60", height: 192),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xDE9 },
                _project, "SYSTEX_XTR_ALB_B02"),
            new SystemTextureItem(new() { Screen = SysTexScreen.BOTTOM_SCREEN, GrpIndex = 0xDF6 },
                _project, "SYSTEX_XTR_CHS_B01"),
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

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_ADV_T08", 128, 64)]
    [TestCase("SYSTEX_SYS_CMN_B09", 128, 32)]
    [TestCase("SYSTEX_SYS_CMN_B36", 128, 128)]
    [TestCase("SYSTEX_SYS_CMN_T60", 256, 192)]
    public void SystemTextureEditor_TextureIsDisplayed(string name, int width, int height)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);
        SystemTextureEditorViewModel editorVm = new(sysTex, _mainWindowViewModel, _project, _log);

        SystemTextureEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Image sysTexImage = editor.FindDescendantOfType<Image>();
        Assert.That(sysTexImage, Is.Not.Null);
        Assert.That(sysTexImage.Source, Is.Not.Null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sysTexImage.Source.Size.Width, Is.EqualTo(width));
            Assert.That(sysTexImage.Source.Size.Height, Is.EqualTo(height));
        }
    }

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_CMN_B09", true, false, false)]
    [TestCase("SYSTEX_XTR_ALB_B02", false, true, false)]
    [TestCase("SYSTEX_XTR_CHS_B01", false, false, true)]
    [TestCase("SYSTEX_SYS_CMN_B36", false, false, false)]
    public void SystemTextureEditor_PaletteReplacementIsDisabledForCommonPalettes(string name, bool mainPalette,
        bool extraPalette, bool chessPalette)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);
        SystemTextureEditorViewModel editorVm = new(sysTex, _mainWindowViewModel, _project, _log);

        SystemTextureEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button replaceButton = editor.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == editorVm.ReplaceCommand);
        Button replaceWithPaletteButton = editor.GetVisualDescendants().OfType<Button>()
            .First(b => b.Command == editorVm.ReplaceWithPaletteCommand);
        TextBlock[] textBlocks = editor.GetVisualDescendants().OfType<TextBlock>().ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(replaceButton.IsEnabled, Is.True);
            Assert.That(replaceWithPaletteButton.IsEnabled, Is.EqualTo(!(mainPalette || extraPalette || chessPalette)));
            Assert.That(textBlocks.First(t => t.Text == Strings.SystemTexturePaletteReplacementDisabled).IsVisible,
                Is.EqualTo(mainPalette));
            Assert.That(textBlocks.First(t => t.Text == Strings.SystemTexturePaletteReplacementDisabledExtra).IsVisible,
                Is.EqualTo(extraPalette));
            Assert.That(textBlocks.First(t => t.Text == Strings.SystemTexturePaletteReplacementDisabledChess).IsVisible,
                Is.EqualTo(chessPalette));
        }
    }

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_ADV_T08", false)]
    [TestCase("SYSTEX_SYS_CMN_B09", false)]
    [TestCase("SYSTEX_SYS_CMN_B36", false)]
    [TestCase("SYSTEX_SYS_CMN_B36", true)]
    [TestCase("SYSTEX_SYS_CMN_T60", false)]
    [TestCase("SYSTEX_SYS_CMN_T60", true)]
    public void SystemTextureEditor_ReplacementIsApproximatelyIdempotent(string name, bool replacePalette)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);

        using MemoryStream initialTexture = new();
        sysTex.GetTexture().Encode(initialTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialTexture.Seek(0, SeekOrigin.Begin);

        sysTex.SetTexture(SKBitmap.Decode(initialTexture.ToArray()), replacePalette, _log);
        using MemoryStream finalTexture = new();
        sysTex.GetTexture().Encode(finalTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalTexture.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), sysTex.Width, sysTex.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalTexture, initialTexture, maskImage);
        maskImage.Save($"{name}_{replacePalette}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_{replacePalette}_diff.png",
            "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(0.5));
    }

    [AvaloniaTest]
    [TestCase("colorful.jpg", "SYSTEX_SYS_CMN_B36", 10)]
    [TestCase("too-colorful.jpg", "SYSTEX_SYS_CMN_B36", 25)]
    [TestCase("colorful.jpg", "SYSTEX_SYS_CMN_T60", 10)]
    [TestCase("too-colorful.jpg", "SYSTEX_SYS_CMN_T60", 25)]
    public void SystemTextureEditor_ReplacementIsAccurate(string replacementImage, string name, int threshold)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, replacementImage));
        SKBitmap replacement = SKBitmap.Decode(fs)
            .Resize(new SKSizeI(sysTex.Width, sysTex.Height), SKSamplingOptions.Default);
        using MemoryStream initialTexture = new();
        replacement.Encode(initialTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        initialTexture.Seek(0, SeekOrigin.Begin);
        sysTex.SetTexture(replacement, true, _log);

        using MemoryStream finalTexture = new();
        sysTex.GetTexture().Encode(finalTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        finalTexture.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), sysTex.Width, sysTex.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(finalTexture, initialTexture, maskImage);
        maskImage.Save($"{name}_{replacementImage}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_{replacementImage}_diff.png",
            "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(threshold));
    }

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_ADV_T08")]
    [TestCase("SYSTEX_SYS_CMN_B09")]
    [TestCase("SYSTEX_XTR_ALB_B02")]
    [TestCase("SYSTEX_XTR_CHS_B01")]
    public void SystemTextureEditor_ReplacementWithoutPaletteKeepsPalette(string name)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);
        SKColor[] initialPalette = sysTex.Grp.Palette.ToArray();
        Assert.That(sysTex.UsesCommonPalette(), Is.True);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, "colorful.jpg"));
        SKBitmap replacement = SKBitmap.Decode(fs)
            .Resize(new SKSizeI(sysTex.Width, sysTex.Height), SKSamplingOptions.Default);
        sysTex.SetTexture(replacement, false, _log);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sysTex.Grp.Palette, Is.EqualTo(initialPalette));
            Assert.That(sysTex.UsesCommonPalette(), Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_ADV_T08", "SYS_ADV_T08", 0xB68, false)]
    [TestCase("SYSTEX_SYS_CMN_B09", "SYS_CMN_B09", 0xB82, false)]
    [TestCase("SYSTEX_SYS_CMN_B36", "SYS_CMN_B36", 0xBAA, true)]
    [TestCase("SYSTEX_SYS_CMN_T60", "SYS_CMN_T60", 0xC14, true)]
    public void SystemTextureEditor_ReplacementIsWrittenToProject(string name, string grpName, int grpIndex,
        bool replacePalette)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);

        using FileStream fs = File.OpenRead(Path.Combine(_uiVals.AssetsDirectory, "colorful.jpg"));
        SKBitmap replacement = SKBitmap.Decode(fs)
            .Resize(new SKSizeI(sysTex.Width, sysTex.Height), SKSamplingOptions.Default);
        sysTex.SetTexture(replacement, replacePalette, _log);
        sysTex.Write(_project, _log);

        using MemoryStream replacedTexture = new();
        sysTex.GetTexture().Encode(replacedTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);

        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string pngFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.png");
            string giFile = Path.Combine(directory, "assets", "graphics", $"{grpIndex:X3}.gi");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(File.Exists(pngFile), Is.True);
                Assert.That(File.Exists(giFile), Is.True);
            }

            GraphicsFile writtenGrp = new()
            {
                Index = grpIndex, Name = $"{grpName}DNX", ImageForm = sysTex.Grp.ImageForm,
            };
            writtenGrp.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{grpName}.DNX")), 0, _log);
            JsonSerializer.Deserialize<GraphicInfo>(File.ReadAllText(giFile)).Set(writtenGrp);
            writtenGrp.SetImage(pngFile, newSize: true);
            sysTex.Grp = writtenGrp;

            using MemoryStream writtenTexture = new();
            sysTex.GetTexture().Encode(writtenTexture, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
            replacedTexture.Seek(0, SeekOrigin.Begin);
            writtenTexture.Seek(0, SeekOrigin.Begin);
            ICompareResult diff = ImageSharpCompare.CalcDiff(writtenTexture, replacedTexture);
            _log.Log($"Mean error: {diff.MeanError}");
            Assert.That(diff.MeanError, Is.LessThan(0.5));
        }
    }

    [AvaloniaTest]
    [TestCase("SYSTEX_SYS_ADV_T08", 0xB68, false)]
    [TestCase("SYSTEX_SYS_CMN_B09", 0xB82, false)]
    [TestCase("SYSTEX_SYS_CMN_B36", 0xBAA, true)]
    [TestCase("SYSTEX_SYS_CMN_T60", 0xC14, true)]
    public void SystemTextureEditor_ChangesAreSaved(string name, int grpIndex, bool replacePalette)
    {
        SystemTextureItem sysTex = (SystemTextureItem)_project.Items.First(i => i.Name == name);

        SKBitmap replacement = SKBitmap.Decode(Path.Combine(_uiVals.AssetsDirectory, "colorful.jpg"))
            .Resize(new SKSizeI(sysTex.Width, sysTex.Height), SKSamplingOptions.Default);
        sysTex.SetTexture(replacement, replacePalette, _log);
        sysTex.UnsavedChanges = true;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(sysTex.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string graphicsDirectory = Path.Combine(directory, "assets", "graphics");
            Assert.That(Directory.GetFiles(graphicsDirectory).Select(Path.GetFileName),
                Is.EquivalentTo(new[] { $"{grpIndex:X3}.png", $"{grpIndex:X3}.gi" }));
            using SKBitmap savedTexture = SKBitmap.Decode(Path.Combine(graphicsDirectory, $"{grpIndex:X3}.png"));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedTexture.Pixels.SequenceEqual(sysTex.Grp.GetImage().Pixels), Is.True);
                Assert.That(File.ReadAllText(Path.Combine(graphicsDirectory, $"{grpIndex:X3}.gi")),
                    Is.EqualTo(sysTex.Grp.GetGraphicInfoFile()));
            }
        }
    }
}
