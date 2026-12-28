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
using HaruhiChokuretsuLib.Archive.Event;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
using SerialLoops.Controls;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Models;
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
public class CharacterSpriteEditorTests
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
        grpMock.SetupMockedFile("IMO_00_01.BNL", _uiVals.AssetsDirectory, 0x4DA, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_128.DNX", _uiVals.AssetsDirectory, 0x4DB, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_32.DNX", _uiVals.AssetsDirectory, 0x4DC, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_A.DNX", _uiVals.AssetsDirectory, 0x4DD, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_A_E.BNA", _uiVals.AssetsDirectory, 0x4DE, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_A_E.DNX", _uiVals.AssetsDirectory, 0x4DF, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_A_M.BNA", _uiVals.AssetsDirectory, 0x4E0, _log, ref offset);
        grpMock.SetupMockedFile("IMO_00_01_A_M.DNX", _uiVals.AssetsDirectory, 0x4E1, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03.BNL", _uiVals.AssetsDirectory, 0x897, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_128.DNX", _uiVals.AssetsDirectory, 0x898, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_32.DNX", _uiVals.AssetsDirectory, 0x899, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_A.DNX", _uiVals.AssetsDirectory, 0x89A, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_A_E.BNA", _uiVals.AssetsDirectory, 0x89B, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_A_E.DNX", _uiVals.AssetsDirectory, 0x89C, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_A_M.BNA", _uiVals.AssetsDirectory, 0x89D, _log, ref offset);
        grpMock.SetupMockedFile("LNAG_00_03_A_M.DNX", _uiVals.AssetsDirectory, 0x89E, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files =
        [
            .. Enumerable.Range(0x4DA, 8).Select(i => _project.Grp.GetFileByIndex(i)),
            .. Enumerable.Range(0x897, 8).Select(i => _project.Grp.GetFileByIndex(i)),
        ];
        _project.Evt = new() { Files = [] };
        _project.Dat = new() { Files = [] };
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);
        _project.MessInfo = new();
        _project.MessInfo.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, "MESSINFO.bin")), 0, _log);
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
        _project.Name = nameof(CharacterSpriteEditorTests);

        _project.ChrData = new()
        {
            Index = 0x008,
            Name = "CHRDATAS",
            Sprites =
            [
                new()
                {
                    Unknown00 = 1, IsLarge = false, Character = Speaker.KYON_SIS, LayoutIndex = 0x4DA,
                    TextureIndex1 = 0x4DB, TextureIndex2 = 0x4DC, TextureIndex3 = 0x4DD,
                    EyeAnimationIndex = 0x4DE, EyeTextureIndex = 0x4DF,
                    MouthAnimationIndex = 0x4E0, MouthTextureIndex = 0x4E1,
                },
                new()
                {
                    Unknown00 = 1, IsLarge = true, Character = Speaker.NAGATO, LayoutIndex = 0x897,
                    TextureIndex1 = 0x898, TextureIndex2 = 0x899, TextureIndex3 = 0x89A,
                    EyeAnimationIndex = 0x89B, EyeTextureIndex = 0x89C,
                    MouthAnimationIndex = 0x89D, MouthTextureIndex = 0x89E,
                },
            ],
        };
        _project.Items =
        [
            .. _project.MessInfo.MessageInfos.Where(m => (int)m.Character > 0)
                .Select(m => new CharacterItem(m, _project.Characters[(int)m.Character], _project)),
            .. _project.ChrData.Sprites.Select(s => new CharacterSpriteItem(s, _project.ChrData, _project, _log)),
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

    private static SKBitmap GetMirroredImage(SKBitmap image)
    {
        SKBitmap mirroredImage = new(image.Width, image.Height);
        using SKCanvas canvas = new(mirroredImage);
        canvas.Scale(-1, 1, image.Width / 2f, 0);
        canvas.DrawBitmap(image, new SKPoint(0, 0), SKSamplingOptions.Default);
        canvas.Flush();
        return mirroredImage;
    }

    private CharacterSpriteItem GetSpriteItem(Speaker character)
    {
        return (CharacterSpriteItem)_project.Items.First(i =>
            i.Type == ItemDescription.ItemType.Character_Sprite &&
            ((CharacterSpriteItem)i).Sprite.Character == character);
    }

    private string GetSpriteSource()
    {
        return _project.ChrData.GetSource(new()
        {
            {
                "GRPBIN",
                _project.Grp.GetSourceInclude().Split('\n').Where(l => !string.IsNullOrWhiteSpace(l))
                    .Select(l => new IncludeEntry(l)).ToArray()
            },
        });
    }

    private static int[] GetRenderSizes(CharacterSpriteItem sprite)
    {
        return new[] { sprite.Graphics.BodyTextures[2], sprite.Graphics.EyeTexture, sprite.Graphics.MouthTexture }
            .SelectMany(t => new int[] { t.RenderWidth, t.RenderHeight }).ToArray();
    }

    private void CompareImages(SKBitmap expected, SKBitmap actual, string name)
    {
        using MemoryStream expectedStream = new();
        expected.Encode(expectedStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        expectedStream.Seek(0, SeekOrigin.Begin);
        using MemoryStream actualStream = new();
        actual.Encode(actualStream, SKEncodedImageFormat.Png, GraphicsFile.PNG_QUALITY);
        actualStream.Seek(0, SeekOrigin.Begin);

        Image<Rgb24> maskImage = new(new(), expected.Width, expected.Height);
        ICompareResult diff = ImageSharpCompare.CalcDiff(actualStream, expectedStream, maskImage);
        maskImage.Save($"{name}_diff.png", new PngEncoder());
        TestContext.AddTestAttachment($"{name}_diff.png", "Diff mask of original and replaced images");
        _log.Log($"Mean error: {diff.MeanError}");
        Assert.That(diff.MeanError, Is.LessThan(0.5));
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS, false)]
    [TestCase(Speaker.NAGATO, true)]
    public void CharacterSpriteEditor_SpriteIsDisplayed(Speaker character, bool isLarge)
    {
        string initialSource = GetSpriteSource();
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);

        CharacterSpriteEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(((CharacterItem)editor.FindDescendantOfType<ComboBox>().SelectedItem).MessageInfo.Character,
                Is.EqualTo(character));
            Assert.That(editor.FindDescendantOfType<CheckBox>().IsChecked, Is.EqualTo(isLarge));
            Assert.That(editor.FindDescendantOfType<AnimatedImage>()
                .FindDescendantOfType<Avalonia.Controls.Image>().Source, Is.Not.Null);
            Assert.That(editorVm.AnimatedImage.FramesWithTimings, Has.Count.GreaterThan(1));
            Assert.That(sprite.UnsavedChanges, Is.False);
            Assert.That(GetSpriteSource(), Is.EqualTo(initialSource));
        }

        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public async Task CharacterSpriteEditor_SpriteIsAnimated(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);

        CharacterSpriteEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        SKBitmap initialFrame = editorVm.AnimatedImage.CurrentFrame;
        for (int i = 0; i < 200 && editorVm.AnimatedImage.CurrentFrame == initialFrame; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50));
        }

        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.AnimatedImage.CurrentFrameIndex, Is.Not.Zero);
            Assert.That(editorVm.AnimatedImage.CurrentFrame.Bytes, Is.Not.EqualTo(initialFrame.Bytes));
        }

        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS, Speaker.HARUHI)]
    [TestCase(Speaker.NAGATO, Speaker.MIKURU)]
    public void CharacterSpriteEditor_CharacterCanBeChanged(Speaker character, Speaker newCharacter)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);

        CharacterSpriteEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        ComboBox characterBox = editor.FindDescendantOfType<ComboBox>();
        characterBox.SelectedItem = editorVm.Characters.First(c => c.MessageInfo.Character == newCharacter);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sprite.Sprite.Character, Is.EqualTo(newCharacter));
            Assert.That(sprite.UnsavedChanges, Is.True);
        }

        CharacterSpriteEditorViewModel newEditorVm = new(sprite, _mainWindowViewModel, _log);
        Assert.That(newEditorVm.Character.MessageInfo.Character, Is.EqualTo(newCharacter));

        newEditorVm.AnimatedImage.Stop();        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS, false)]
    [TestCase(Speaker.NAGATO, true)]
    public void CharacterSpriteEditor_SizeCanBeToggled(Speaker character, bool isLarge)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);

        CharacterSpriteEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        int[] initialSizes = GetRenderSizes(sprite);
        CheckBox largeBox = editor.FindDescendantOfType<CheckBox>();
        largeBox.IsChecked = !isLarge;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sprite.Sprite.IsLarge, Is.EqualTo(!isLarge));
            Assert.That(GetRenderSizes(sprite), Is.EqualTo(initialSizes.Select(s => isLarge ? s / 2 : s * 2)));
            Assert.That(sprite.UnsavedChanges, Is.True);
        }

        largeBox.IsChecked = isLarge;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(sprite.Sprite.IsLarge, Is.EqualTo(isLarge));
            Assert.That(GetRenderSizes(sprite), Is.EqualTo(initialSizes));
        }

        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public void CharacterSpriteEditor_ChangesCanBeUndoneAndRedone(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);
        string initialSource = GetSpriteSource();
        int[] initialSizes = GetRenderSizes(sprite);

        editorVm.Character = editorVm.Characters.First(c => c.MessageInfo.Character == Speaker.HARUHI);
        editorVm.IsLarge = !editorVm.IsLarge;
        string changedSource = GetSpriteSource();
        int[] changedSizes = GetRenderSizes(sprite);
        Assert.That(changedSource, Is.Not.EqualTo(initialSource));

        editorVm.UndoCommand.Execute(null);
        editorVm.UndoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetSpriteSource(), Is.EqualTo(initialSource));
            Assert.That(GetRenderSizes(sprite), Is.EqualTo(initialSizes));
        }

        editorVm.RedoCommand.Execute(null);
        editorVm.RedoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(GetSpriteSource(), Is.EqualTo(changedSource));
            Assert.That(GetRenderSizes(sprite), Is.EqualTo(changedSizes));
        }

        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public void CharacterSpriteEditor_ReplacementIsApproximatelyIdempotent(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        SKBitmap initialLayout = sprite.GetBaseLayout();
        List<(SKBitmap Frame, short Timing)> initialEyes = sprite.GetEyeFrames();
        List<(SKBitmap Frame, short Timing)> initialMouth = sprite.GetMouthFrames();
        List<(SKBitmap Frame, int Timing)> initialAnimation = sprite.GetLipFlapAnimation(_project);

        sprite.SetSprite(initialLayout, initialEyes, initialMouth,
            sprite.Graphics.EyeAnimation.AnimationX, sprite.Graphics.EyeAnimation.AnimationY,
            sprite.Graphics.MouthAnimation.AnimationX, sprite.Graphics.MouthAnimation.AnimationY);
        List<(SKBitmap Frame, short Timing)> finalEyes = sprite.GetEyeFrames();
        List<(SKBitmap Frame, short Timing)> finalMouth = sprite.GetMouthFrames();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(finalEyes.Select(f => f.Timing), Is.EqualTo(initialEyes.Select(f => f.Timing)));
            Assert.That(finalMouth.Select(f => f.Timing), Is.EqualTo(initialMouth.Select(f => f.Timing)));
            Assert.That(sprite.GetLipFlapAnimation(_project).Select(f => f.Timing),
                Is.EqualTo(initialAnimation.Select(f => f.Timing)));
        }
        CompareImages(initialLayout, sprite.GetBaseLayout(), $"{character}_layout");
        for (int i = 0; i < initialEyes.Count; i++)
        {
            CompareImages(initialEyes[i].Frame, finalEyes[i].Frame, $"{character}_eyes_{i}");
        }
        for (int i = 0; i < initialMouth.Count; i++)
        {
            CompareImages(initialMouth[i].Frame, finalMouth[i].Frame, $"{character}_mouth_{i}");
        }
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public void CharacterSpriteEditor_ReplacementIsAccurate(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        SKBitmap initialLayout = sprite.GetBaseLayout();
        List<(SKBitmap Frame, short Timing)> initialEyes = sprite.GetEyeFrames();
        List<(SKBitmap Frame, short Timing)> initialMouth = sprite.GetMouthFrames();
        SKBitmap newLayout = GetMirroredImage(initialLayout);
        List<(SKBitmap Frame, short Timing)> newEyes = [initialEyes[^1], initialEyes[0]];
        List<(SKBitmap Frame, short Timing)> newMouth = [initialMouth[^1], initialMouth[0]];

        sprite.SetSprite(newLayout, newEyes, newMouth, 10, 20, 30, 40);
        List<(SKBitmap Frame, short Timing)> replacedEyes = sprite.GetEyeFrames();
        List<(SKBitmap Frame, short Timing)> replacedMouth = sprite.GetMouthFrames();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(replacedEyes.Select(f => f.Timing), Is.EqualTo(newEyes.Select(f => f.Timing)));
            Assert.That(replacedMouth.Select(f => f.Timing), Is.EqualTo(newMouth.Select(f => f.Timing)));
            Assert.That(sprite.Graphics.EyeAnimation.AnimationX, Is.EqualTo(10));
            Assert.That(sprite.Graphics.EyeAnimation.AnimationY, Is.EqualTo(20));
            Assert.That(sprite.Graphics.MouthAnimation.AnimationX, Is.EqualTo(30));
            Assert.That(sprite.Graphics.MouthAnimation.AnimationY, Is.EqualTo(40));
        }
        SKBitmap replacedLayout = new(newLayout.Width, newLayout.Height);
        using (SKCanvas canvas = new(replacedLayout))
        {
            canvas.DrawBitmap(sprite.GetBaseLayout(), new SKPoint(0, 0), SKSamplingOptions.Default);
        }
        CompareImages(newLayout, replacedLayout, $"{character}_new_layout");
        for (int i = 0; i < newEyes.Count; i++)
        {
            CompareImages(newEyes[i].Frame, replacedEyes[i].Frame, $"{character}_new_eyes_{i}");
            CompareImages(newMouth[i].Frame, replacedMouth[i].Frame, $"{character}_new_mouth_{i}");
        }
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public void CharacterSpriteEditor_ReplacementStaysWithinImage(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        SKBitmap newLayout = GetMirroredImage(sprite.GetBaseLayout());
        sprite.SetSprite(newLayout, sprite.GetEyeFrames(), sprite.GetMouthFrames(), 0, 0, 0, 0);

        Assert.That(sprite.Graphics.BodyLayout.LayoutEntries.Where(l =>
            l.ScreenX >= newLayout.Width || l.ScreenY >= newLayout.Height), Is.Empty);
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS, 0x4DA)]
    [TestCase(Speaker.NAGATO, 0x897)]
    public void CharacterSpriteEditor_ReplacementIsWrittenToProject(Speaker character, int layoutIndex)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        SKBitmap initialLayout = sprite.GetBaseLayout();
        List<(SKBitmap Frame, short Timing)> initialEyes = sprite.GetEyeFrames();
        List<(SKBitmap Frame, short Timing)> initialMouth = sprite.GetMouthFrames();
        sprite.SetSprite(initialLayout, [initialEyes[0], initialEyes[^1]], [initialMouth[0]], 10, 20, 30, 40);
        sprite.UnsavedChanges = true;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(sprite.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string graphicsDirectory = Path.Combine(directory, "assets", "graphics");
            List<LayoutEntry> savedLayout = JsonSerializer.Deserialize<List<LayoutEntry>>(
                File.ReadAllText(Path.Combine(graphicsDirectory, $"{layoutIndex:X3}.lay")), Project.SERIALIZER_OPTIONS);
            GraphicsFile savedEyes = new() { Name = "SAVEDBNA" };
            savedEyes.Initialize(File.ReadAllBytes(
                Path.Combine(graphicsDirectory, $"{layoutIndex + 4:X3}.bna")), 0, _log);
            GraphicsFile savedMouth = new() { Name = "SAVEDBNA" };
            savedMouth.Initialize(File.ReadAllBytes(
                Path.Combine(graphicsDirectory, $"{layoutIndex + 6:X3}.bna")), 0, _log);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedLayout, Has.Count.EqualTo(sprite.Graphics.BodyLayout.LayoutEntries.Count));
                Assert.That(savedEyes.AnimationEntries.Select(a => ((FrameAnimationEntry)a).Time),
                    Is.EqualTo(new[] { initialEyes[0].Timing, initialEyes[^1].Timing }));
                Assert.That((savedEyes.AnimationX, savedEyes.AnimationY), Is.EqualTo(((short)10, (short)20)));
                Assert.That(savedMouth.AnimationEntries, Has.Count.EqualTo(1));
                Assert.That((savedMouth.AnimationX, savedMouth.AnimationY), Is.EqualTo(((short)30, (short)40)));
            }

            GraphicsFile[] textures =
                [.. sprite.Graphics.BodyTextures, sprite.Graphics.EyeTexture, sprite.Graphics.MouthTexture];
            foreach (GraphicsFile texture in textures)
            {
                using SKBitmap savedTexture = SKBitmap.Decode(
                    Path.Combine(graphicsDirectory, $"{texture.Index:X3}.png"));
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(savedTexture.Pixels, Is.EqualTo(texture.GetImage().Pixels));
                    Assert.That(File.Exists(Path.Combine(graphicsDirectory, $"{texture.Index:X3}.gi")), Is.True);
                }
            }
        }
    }

    [AvaloniaTest]
    [TestCase(Speaker.KYON_SIS)]
    [TestCase(Speaker.NAGATO)]
    public void CharacterSpriteEditor_ChangesAreSaved(Speaker character)
    {
        CharacterSpriteItem sprite = GetSpriteItem(character);
        CharacterSpriteEditorViewModel editorVm = new(sprite, _mainWindowViewModel, _log);
        string initialSource = GetSpriteSource();

        editorVm.Character = editorVm.Characters.First(c => c.MessageInfo.Character == Speaker.HARUHI);
        editorVm.IsLarge = !editorVm.IsLarge;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(sprite.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "data", "008.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(GetSpriteSource()));
                Assert.That(File.ReadAllText(Path.Combine(directory, "assets", "graphics",
                    $"{sprite.Graphics.EyeTexture.Index:X3}.gi")),
                    Is.EqualTo(sprite.Graphics.EyeTexture.GetGraphicInfoFile()));
            }
        }

        editorVm.AnimatedImage.Stop();
    }

    [AvaloniaTest]
    public void CharacterSpriteEditor_MultipleSpriteChangesAreSaved()
    {
        CharacterSpriteItem[] sprites = [GetSpriteItem(Speaker.KYON_SIS), GetSpriteItem(Speaker.NAGATO)];
        Speaker[] newCharacters = [Speaker.HARUHI, Speaker.KOIZUMI];
        string initialSource = GetSpriteSource();
        for (int i = 0; i < sprites.Length; i++)
        {
            CharacterSpriteEditorViewModel editorVm = new(sprites[i], _mainWindowViewModel, _log);
            editorVm.Character = editorVm.Characters.First(c => c.MessageInfo.Character == newCharacters[i]);
            editorVm.AnimatedImage.Stop();
        }
        Assert.That(sprites.Select(s => s.UnsavedChanges), Has.All.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sprites.Select(s => s.UnsavedChanges), Has.All.False);
            Assert.That(_project.ChrData.Sprites.Select(s => s.Character), Is.EqualTo(newCharacters));
        }
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string savedSource = File.ReadAllText(Path.Combine(directory, "assets", "data", "008.s"));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(GetSpriteSource()));
                foreach (CharacterSpriteItem sprite in sprites)
                {
                    Assert.That(File.Exists(Path.Combine(directory, "assets", "graphics",
                        $"{sprite.Graphics.EyeTexture.Index:X3}.png")), Is.True);
                }
            }
        }
    }
}
