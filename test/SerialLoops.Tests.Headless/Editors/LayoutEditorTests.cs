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
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SkiaSharp;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class LayoutEditorTests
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

        Mock<ArchiveFile<GraphicsFile>> grpMock = new();
        int offset = 0;
        grpMock.SetupMockedFile("SYS_ADV_B.BNL", _uiVals.AssetsDirectory, 0xB5B, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B00.DNX", _uiVals.AssetsDirectory, 0xB73, _log, ref offset);
        grpMock.SetupMockedFile("SYS_CMN_B02.DNX", _uiVals.AssetsDirectory, 0xB75, _log, ref offset);
        grpMock.SetupMockedFile("SYS_SLG_B.BNL", _uiVals.AssetsDirectory, 0xC45, _log, ref offset);
        grpMock.SetupMockedFile("SYS_SLG_B07.DNX", _uiVals.AssetsDirectory, 0xC59, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files = [];
        _project.Dat = new() { Files = [] };
        _project.Evt = new() { Files = [] };
        _project.LayoutFiles = new()
        {
            { 0xB5B, _project.Grp.GetFileByIndex(0xB5B) },
            { 0xC45, _project.Grp.GetFileByIndex(0xC45) },
        };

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
        _project.Name = nameof(LayoutEditorTests);

        List<GraphicsFile> advBottomGraphics =
        [
            _project.Grp.GetFileByIndex(0xB73), _project.Grp.GetFileByIndex(0xB73), _project.Grp.GetFileByIndex(0xB75),
        ];
        List<GraphicsFile> puzzlePhaseGraphics =
            [.. Enumerable.Repeat(_project.Grp.GetFileByIndex(0xC59), 11)];
        _project.Items =
        [
            new LayoutItem(0xC45, puzzlePhaseGraphics, 67, 5, "LYT_MAIN_TOPIC_DELAYED", _project),
            new LayoutItem(0xB5B, advBottomGraphics, 0, 13, "LYT_CHOICE_SELECT_BOX", _project),
            new LayoutItem(0xB5B, advBottomGraphics, 13, 2, "LYT_DIALOGUE_BOX", _project),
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

    private LayoutItem GetLayoutItem(string name)
    {
        return (LayoutItem)_project.Items.First(i => i.Name == name);
    }

    private (LayoutEditorViewModel, LayoutEditorView, Window) OpenEditor(LayoutItem layout)
    {
        LayoutEditorViewModel editorVm = new(layout, _mainWindowViewModel, _log);
        LayoutEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor, Width = 1280, Height = 800 };
        window.Show();
        return (editorVm, editor, window);
    }

    private static string GetLayoutJson(LayoutItem layout)
    {
        return JsonSerializer.Serialize(layout.Layout.LayoutEntries, Project.SERIALIZER_OPTIONS);
    }

    private static T EditCell<T>(LayoutEditorView editor, int row, int column) where T : Control
    {
        DataGrid entriesGrid = editor.FindDescendantOfType<DataGrid>();
        Assert.That(entriesGrid, Is.Not.Null);
        entriesGrid.Focus();
        entriesGrid.SelectedIndex = row;
        entriesGrid.CurrentColumn = entriesGrid.Columns[column];
        Assert.That(entriesGrid.BeginEdit(), Is.True);
        entriesGrid.UpdateLayout();
        T cellEditor = entriesGrid.GetVisualDescendants().OfType<DataGridRow>().First(r => r.Index == row)
            .GetVisualDescendants().OfType<T>().FirstOrDefault();
        Assert.That(cellEditor, Is.Not.Null);
        return cellEditor;
    }

    [AvaloniaTest]
    [TestCase("LYT_MAIN_TOPIC_DELAYED", 5)]
    [TestCase("LYT_CHOICE_SELECT_BOX", 13)]
    [TestCase("LYT_DIALOGUE_BOX", 2)]
    public void LayoutEditor_LayoutIsDisplayed(string name, int entryCount)
    {
        string initialJson = GetLayoutJson(GetLayoutItem(name));
        LayoutItem layout = GetLayoutItem(name);
        (LayoutEditorViewModel editorVm, LayoutEditorView editor, Window window) = OpenEditor(layout);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        LayoutEntry[] entries =
            [.. layout.Layout.LayoutEntries.Skip(layout.StartEntry).Take(layout.NumEntries)];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.LayoutEntries, Has.Count.EqualTo(entryCount));
            Assert.That(editorVm.LayoutEntries.Select(e => (e.ScreenX, e.ScreenY, e.ScreenWidth, e.ScreenHeight)),
                Is.EqualTo(entries.Select(e => (e.ScreenX, e.ScreenY, e.ScreenW, e.ScreenH))));
            Assert.That(editorVm.LayoutEntries.Select(e => (e.TextureX, e.TextureY, e.TextureW, e.TextureH, e.Tint)),
                Is.EqualTo(entries.Select(e => (e.TextureX, e.TextureY, e.TextureW, e.TextureH, e.Tint))));
            Assert.That(editorVm.LayoutEntries.Select(e => e.CroppedImage is null),
                Is.EqualTo(entries.Select(e => e.RelativeShtxIndex < 0)));
            Assert.That(editor.FindDescendantOfType<ItemsControl>()?.ItemCount, Is.EqualTo(entryCount));
            Assert.That(editor.GetVisualDescendants().OfType<DataGridRow>().Count(), Is.EqualTo(entryCount));
            Assert.That(layout.UnsavedChanges, Is.False);
            Assert.That(GetLayoutJson(layout), Is.EqualTo(initialJson));
        }
    }

    [AvaloniaTest]
    [TestCase("LYT_MAIN_TOPIC_DELAYED")]
    [TestCase("LYT_CHOICE_SELECT_BOX")]
    public void LayoutEditor_EntriesCanBeSelected(string name)
    {
        LayoutItem layout = GetLayoutItem(name);
        (LayoutEditorViewModel editorVm, LayoutEditorView editor, Window window) = OpenEditor(layout);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        DataGrid entriesGrid = editor.FindDescendantOfType<DataGrid>();
        Assert.That(entriesGrid, Is.Not.Null);
        for (int i = 0; i < editorVm.LayoutEntries.Count; i++)
        {
            entriesGrid.SelectedIndex = i;
            window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
                TestContext.CurrentContext.Test.Name, ref currentFrame);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(editorVm.SelectedLayoutEntry, Is.EqualTo(editorVm.LayoutEntries[i]));
                Assert.That(editorVm.LayoutEntries.Where(e => e.IsSelected),
                    Is.EqualTo(new[] { editorVm.LayoutEntries[i] }));
            }
        }
        Assert.That(layout.UnsavedChanges, Is.False);
    }

    [AvaloniaTest]
    [TestCase(0, nameof(LayoutEntry.ScreenX), 48)]
    [TestCase(1, nameof(LayoutEntry.ScreenY), -16)]
    [TestCase(2, nameof(LayoutEntry.ScreenW), -96)]
    [TestCase(3, nameof(LayoutEntry.ScreenH), 64)]
    [TestCase(4, nameof(LayoutEntry.TextureX), 16)]
    [TestCase(5, nameof(LayoutEntry.TextureY), 8)]
    [TestCase(6, nameof(LayoutEntry.TextureW), 64)]
    [TestCase(7, nameof(LayoutEntry.TextureH), 32)]
    public void LayoutEditor_EntryCanBeEdited(int column, string property, int newValue)
    {
        LayoutItem layout = GetLayoutItem("LYT_MAIN_TOPIC_DELAYED");
        (LayoutEditorViewModel editorVm, LayoutEditorView editor, Window window) = OpenEditor(layout);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox cellBox = EditCell<TextBox>(editor, 0, column);
        cellBox.Focus();
        cellBox.SelectAll();
        window.KeyTextInput($"{newValue}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        LayoutEntry entry = layout.Layout.LayoutEntries[layout.StartEntry];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(LayoutEntry).GetProperty(property)!.GetValue(entry), Is.EqualTo(newValue));
            Assert.That(editorVm.LayoutEntries[0].CroppedImage.Bytes,
                Is.EqualTo(layout.GetLayoutEntryRender(layout.StartEntry).Bytes));
            Assert.That(editorVm.LayoutEntries[0].Width, Is.EqualTo(Math.Abs(entry.ScreenW)));
            Assert.That(editorVm.LayoutEntries[0].Height, Is.EqualTo(Math.Abs(entry.ScreenH)));
            Assert.That(layout.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase("LYT_MAIN_TOPIC_DELAYED", 0)]
    [TestCase("LYT_CHOICE_SELECT_BOX", 1)]
    [TestCase("LYT_DIALOGUE_BOX", 1)]
    public void LayoutEditor_TintCanBeChanged(string name, int row)
    {
        LayoutItem layout = GetLayoutItem(name);
        (LayoutEditorViewModel editorVm, LayoutEditorView editor, Window window) = OpenEditor(layout);
        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        byte[] initialImage = editorVm.LayoutEntries[row].CroppedImage.Bytes;
        ColorPicker tintPicker = EditCell<ColorPicker>(editor, row, 8);
        tintPicker.Color = new(255, 255, 128, 0);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(layout.Layout.LayoutEntries[layout.StartEntry + row].Tint,
                Is.EqualTo(new SKColor(255, 128, 0, 255)));
            Assert.That(editorVm.LayoutEntries[row].CroppedImage.Bytes, Is.Not.EqualTo(initialImage));
            Assert.That(layout.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void LayoutEditor_ChangesCanBeUndoneAndRedone()
    {
        LayoutItem layout = GetLayoutItem("LYT_CHOICE_SELECT_BOX");
        LayoutEditorViewModel editorVm = new(layout, _mainWindowViewModel, _log);
        LayoutEntryWithImage entry = editorVm.LayoutEntries[1];
        List<string> states = [GetLayoutJson(layout)];
        foreach (Action change in new Action[]
                 {
                     () => entry.ScreenX = 10,
                     () => entry.ScreenY = 20,
                     () => entry.ScreenWidth = 30,
                     () => entry.ScreenHeight = 40,
                     () => entry.TextureX = 1,
                     () => entry.TextureY = 2,
                     () => entry.TextureW = 3,
                     () => entry.TextureH = 4,
                     () => entry.Tint = SKColors.Red,
                 })
        {
            change();
            states.Add(GetLayoutJson(layout));
        }
        Assert.That(states, Is.Unique);

        for (int i = states.Count - 2; i >= 0; i--)
        {
            editorVm.UndoCommand.Execute(null);
            Assert.That(GetLayoutJson(layout), Is.EqualTo(states[i]));
        }
        for (int i = 1; i < states.Count; i++)
        {
            editorVm.RedoCommand.Execute(null);
            Assert.That(GetLayoutJson(layout), Is.EqualTo(states[i]));
        }
    }

    [AvaloniaTest]
    [TestCase("LYT_MAIN_TOPIC_DELAYED", "C45")]
    [TestCase("LYT_CHOICE_SELECT_BOX", "B5B")]
    [TestCase("LYT_DIALOGUE_BOX", "B5B")]
    public void LayoutEditor_ChangesAreSaved(string name, string fileIndex)
    {
        LayoutItem layout = GetLayoutItem(name);
        LayoutEditorViewModel editorVm = new(layout, _mainWindowViewModel, _log);
        string initialJson = GetLayoutJson(layout);

        editorVm.LayoutEntries[0].ScreenX = 48;
        editorVm.LayoutEntries[1].TextureW = 12;
        editorVm.LayoutEntries[1].Tint = SKColors.Red;
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(layout.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string layoutFile = Path.Combine(directory, "assets", "graphics", $"{fileIndex}.lay");
            Assert.That(File.Exists(layoutFile), Is.True);
            List<LayoutEntry> savedEntries = JsonSerializer.Deserialize<List<LayoutEntry>>(
                File.ReadAllText(layoutFile), Project.SERIALIZER_OPTIONS);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(File.ReadAllText(layoutFile), Is.Not.EqualTo(initialJson));
                Assert.That(savedEntries.SelectMany(e => e.GetBytes()),
                    Is.EqualTo(layout.Layout.LayoutEntries.SelectMany(e => e.GetBytes())));
                Assert.That(savedEntries[layout.StartEntry].ScreenX, Is.EqualTo(48));
                Assert.That(savedEntries[layout.StartEntry + 1].TextureW, Is.EqualTo(12));
                Assert.That(savedEntries[layout.StartEntry + 1].Tint, Is.EqualTo(SKColors.Red));
            }
        }
    }

    [AvaloniaTest]
    public void LayoutEditor_ChangesToLayoutsInSameFileAreSaved()
    {
        LayoutItem[] layouts = _project.Items.Cast<LayoutItem>().ToArray();
        for (int i = 0; i < layouts.Length; i++)
        {
            LayoutEditorViewModel editorVm = new(layouts[i], _mainWindowViewModel, _log);
            editorVm.LayoutEntries[1].ScreenX = (short)(40 + i);
        }
        Assert.That(layouts.Select(l => l.UnsavedChanges), Has.All.True);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(layouts.Select(l => l.UnsavedChanges), Has.All.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            for (int i = 0; i < layouts.Length; i++)
            {
                List<LayoutEntry> savedEntries = JsonSerializer.Deserialize<List<LayoutEntry>>(
                    File.ReadAllText(Path.Combine(directory, "assets", "graphics",
                        $"{layouts[i].Layout.Index:X3}.lay")), Project.SERIALIZER_OPTIONS);
                Assert.That(savedEntries[layouts[i].StartEntry + 1].ScreenX, Is.EqualTo(40 + i), layouts[i].Name);
            }
        }
    }
}
