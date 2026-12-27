using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Moq;
using NUnit.Framework;
using SerialLoops.Controls;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class SfxEditorTests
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
        _project.NameplateBitmap = new(64, 64);
        _project.SpeakerBitmap = new(64, 64);

        _project.Snd = new(Path.Combine(_uiVals.AssetsDirectory, "snd.bin"));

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
        _project.Name = nameof(SfxEditorTests);

        _project.Items =
        [
            new SfxItem(new() { SequenceArchive = 0, Index = 0 }, "SE_SSE000", 0, _project),
            new SfxItem(new() { SequenceArchive = 3, Index = 1 }, "SE_SE001", 76, _project),
            new SfxItem(new() { SequenceArchive = 3, Index = 20 }, "SE_SE020", 95, _project),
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
    [TestCase("SE_SSE000", "BANK_SE_ONMEM", "GROUP_ONMEM")]
    [TestCase("SE_SE001", "BANK_SE001", "GROUP_ED_M00, GROUP_ED_K00")]
    [TestCase("SE_SE020", "BANK_SE020", "")]
    public void SfxEditor_SfxIsDisplayed(string sfxName, string bank, string groups)
    {
        SfxItem sfx = (SfxItem)_project.Items.First(i => i.Name == sfxName);
        SfxEditorViewModel editorVm = new(sfx, _mainWindowViewModel, _log);

        SfxEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        string[] text = editor.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(text, Does.Contain(sfxName));
            Assert.That(text, Does.Contain(bank));
            Assert.That(text, Does.Contain($"Groups: {groups}"));
            Assert.That(sfx.UnsavedChanges, Is.False);
        }

        editorVm.SfxPlayerPanel.Dispose();
    }

    [AvaloniaTest]
    public void SfxEditor_SfxCanBePlayedPausedAndStopped()
    {
        SfxItem sfx = (SfxItem)_project.Items.First(i => i.Name == "SE_SE001");
        SfxEditorViewModel editorVm = new(sfx, _mainWindowViewModel, _log);

        SfxEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button[] buttons = editor.FindDescendantOfType<SfxPlayerPanel>().GetVisualDescendants()
            .OfType<Button>().ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        buttons[0].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[0].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[0].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        buttons[1].Command?.Execute(null);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        editorVm.SfxPlayerPanel.Dispose();
    }

    [AvaloniaTest]
    public async Task SfxEditor_ButtonsAreResetWhenSfxEnds()
    {
        SfxItem sfx = (SfxItem)_project.Items.First(i => i.Name == "SE_SSE000");
        SfxEditorViewModel editorVm = new(sfx, _mainWindowViewModel, _log);

        SfxEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button[] buttons = editor.FindDescendantOfType<SfxPlayerPanel>().GetVisualDescendants()
            .OfType<Button>().ToArray();
        buttons[0].Command?.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        for (int i = 0; i < 25 && editorVm.SfxPlayerPanel.StopButtonEnabled; i++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200));
        }

        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        editorVm.SfxPlayerPanel.Dispose();
    }

    [AvaloniaTest]
    public void SfxEditor_ButtonsAreResetWhenExtracting()
    {
        SfxItem sfx = (SfxItem)_project.Items.First(i => i.Name == "SE_SE001");
        SfxEditorViewModel editorVm = new(sfx, _mainWindowViewModel, _log);

        SfxEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Button[] buttons = editor.FindDescendantOfType<SfxPlayerPanel>().GetVisualDescendants()
            .OfType<Button>().ToArray();
        buttons[0].Command?.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Pause.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
        }

        editorVm.ExtractCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Play.svg"));
            Assert.That(buttons[1].IsEffectivelyEnabled, Is.False);
        }

        editorVm.SfxPlayerPanel.Dispose();
    }

    [AvaloniaTest]
    [TestCase("SE_SE001", "SE_SE001")]
    [TestCase("SE_SE001", "SE_SE020")]
    public void SfxEditor_SfxCanBePlayedAfterOpeningAnother(string firstSfxName, string secondSfxName)
    {
        foreach (string sfxName in new[] { firstSfxName, secondSfxName })
        {
            SfxItem sfx = (SfxItem)_project.Items.First(i => i.Name == sfxName);
            SfxEditorViewModel editorVm = new(sfx, _mainWindowViewModel, _log);

            SfxEditorView editor = new() { DataContext = editorVm };
            Window window = new() { Content = editor };
            window.Show();

            Button[] buttons = editor.FindDescendantOfType<SfxPlayerPanel>().GetVisualDescendants()
                .OfType<Button>().ToArray();
            buttons[0].Command?.Execute(null);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(editorVm.SfxPlayerPanel.PlayPauseImagePath, Does.EndWith("Pause.svg"));
                Assert.That(buttons[1].IsEffectivelyEnabled, Is.True);
            }

            editorVm.SfxPlayerPanel.Dispose();
        }
    }
}
