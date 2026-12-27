using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
using SerialLoops.Assets;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Lib.Util;
using SerialLoops.Models;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;
using SkiaSharp;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class MapEditorTests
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
        grpMock.SetupMockedFile("BUNN0_BG.DNX", _uiVals.AssetsDirectory, 0x18F, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_BOOK.DNX", _uiVals.AssetsDirectory, 0x190, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_LAY.BNL", _uiVals.AssetsDirectory, 0x191, _log, ref offset);
        grpMock.SetupMockedFile("BUNN0_OBJ.DNX", _uiVals.AssetsDirectory, 0x192, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_BG.DNX", _uiVals.AssetsDirectory, 0xB07, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_BOOK.DNX", _uiVals.AssetsDirectory, 0xB09, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_LAY.BNL", _uiVals.AssetsDirectory, 0xB0A, _log, ref offset);
        grpMock.SetupMockedFile("SL4D0_OBJ.DNX", _uiVals.AssetsDirectory, 0xB0B, _log, ref offset);
        grpMock.SetupMockedFile("SLTD1_BG.DNX", _uiVals.AssetsDirectory, 0xB3A, _log, ref offset);
        grpMock.SetupMockedFile("SLTD1_BOOK.DNX", _uiVals.AssetsDirectory, 0xB3B, _log, ref offset);
        grpMock.SetupMockedFile("SLTD1_LAY.BNL", _uiVals.AssetsDirectory, 0xB3C, _log, ref offset);
        grpMock.SetupMockedFile("SLTD1_OBJ.DNX", _uiVals.AssetsDirectory, 0xB3D, _log, ref offset);
        _project.Grp = grpMock.Object;

        Mock<MainWindowViewModel> windowMock = new() { CallBase = true };
        windowMock.SetupCommonMocks();
        _mainWindowViewModel = windowMock.Object;
        _mainWindowViewModel.SetupMockedProperties(_project, _log);

        string testId = Guid.NewGuid().ToString();
        ConfigUser configUser = new() { UserDirectory = Path.Combine(Path.GetTempPath(), testId) };
        ConfigFactoryMock configFactory = new($"{testId}.json", configUser);
        _mainWindowViewModel.Window =
            new() { ConfigurationFactory = configFactory, DataContext = _mainWindowViewModel };
        _mainWindowViewModel.Window.Show();

        _project.ConfigUser = _mainWindowViewModel.CurrentConfig;
        _project.Name = nameof(MapEditorTests);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    private MapItem GetMapItem(string name, int index)
    {
        MapFile map = new() { Index = index, Name = $"{name}S" };
        map.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{name}.bin")), 0, _log);
        return new(map, 0, _project);
    }

    [AvaloniaTest]
    [TestCase("BUNN0", 0x005)]
    [TestCase("SL4D0", 0x087)]
    [TestCase("SLTD1", 0x099)]
    public void MapEditor_AllLayoutEntriesAreInOneLayer(string name, int index)
    {
        MapItem map = GetMapItem(name, index);
        string initialLayout = JsonSerializer.Serialize(map.Layout.LayoutEntries, Project.SERIALIZER_OPTIONS);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        MapEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        IEnumerable<int> layerIndices = new[]
        {
            editorVm.InfoLayer, editorVm.BgLayer, editorVm.OcclusionLayer, editorVm.ObjectLayer,
            editorVm.ScrollingBg, editorVm.CameraTruckingDefinitions, editorVm.BgJunkLayer,
            editorVm.ObjectJunkLayer,
        }.SelectMany(l => l).Select(l => l.Index);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(layerIndices, Is.EquivalentTo(Enumerable.Range(2, map.Layout.LayoutEntries.Count - 2)));
            Assert.That(map.UnsavedChanges, Is.False);
            Assert.That(JsonSerializer.Serialize(map.Layout.LayoutEntries, Project.SERIALIZER_OPTIONS),
                Is.EqualTo(initialLayout));
        }
    }

    [AvaloniaTest]
    [TestCase("BUNN0", 0x005, 38, 7, 0, 0)]
    [TestCase("SL4D0", 0x087, 0, 0, 13, 0)]
    [TestCase("SLTD1", 0x099, 10, 0, 4, 5)]
    public void MapEditor_LayersMatchMapSettings(string name, int index, int occlusionCount, int objectCount,
        int scrollingBgCount, int cameraTruckingCount)
    {
        MapItem map = GetMapItem(name, index);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.OcclusionLayer, Has.Count.EqualTo(occlusionCount));
            Assert.That(editorVm.ObjectLayer, Has.Count.EqualTo(objectCount));
            Assert.That(editorVm.ScrollingBg, Has.Count.EqualTo(scrollingBgCount));
            Assert.That(editorVm.CameraTruckingDefinitions, Has.Count.EqualTo(cameraTruckingCount));
            Assert.That(editorVm.OriginX, Is.EqualTo(map.Layout.LayoutEntries[0].ScreenX));
            Assert.That(editorVm.OriginY, Is.EqualTo(map.Layout.LayoutEntries[0].ScreenY));
            Assert.That(editorVm.BoundaryX, Is.EqualTo(map.Layout.LayoutEntries[1].ScreenX));
            Assert.That(editorVm.BoundaryY, Is.EqualTo(map.Layout.LayoutEntries[1].ScreenY));
            Assert.That(editorVm.BoundaryWidth, Is.EqualTo(map.Layout.LayoutEntries[1].ScreenW));
            Assert.That(editorVm.BoundaryHeight, Is.EqualTo(map.Layout.LayoutEntries[1].ScreenH));
        }
    }

    [AvaloniaTest]
    [TestCase("BUNN0", 0x005)]
    [TestCase("SL4D0", 0x087)]
    [TestCase("SLTD1", 0x099)]
    public void MapEditor_LayersCanBeToggled(string name, int index)
    {
        MapItem map = GetMapItem(name, index);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        MapEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        (string Label, object Layer)[] layers =
        [
            (Strings.MapEditorBGOcclusionLayerLabel, editorVm.OcclusionLayer),
            (Strings.MapEditorObjectLayer, editorVm.ObjectLayer),
            (Strings.MapEditorInfoLayerLabel, editorVm.InfoLayer),
            (Strings.MapEditorBGJunkLayerLabel, editorVm.BgJunkLayer),
            (Strings.MapEditorObjectJunkLayer, editorVm.ObjectJunkLayer),
            (Strings.Unknown, editorVm.Unknown2s),
            (Strings.MapEditorObjectLocations, editorVm.ObjectPositions),
            (Strings.ScriptEditorInteractableObjects, editorVm.InteractableObjects),
            (Strings.ScriptEditorInteractableObjects, editorVm.InteractableObjectsHiglightLayer),
            (Strings.MapEditorCameraTruckingLayerLabel, editorVm.CameraTruckingDefinitions),
            (Strings.MapEditorDrawPathingMapLabel, editorVm.PathingMap),
        ];
        foreach ((string label, object layer) in layers)
        {
            CheckBox checkBox = editor.GetVisualDescendants().OfType<CheckBox>().First(c => (string)c.Content == label);
            ItemsControl layerControl = editor.GetVisualDescendants().OfType<ItemsControl>()
                .First(i => ReferenceEquals(i.ItemsSource, layer));
            bool initiallyVisible = layerControl.IsVisible;
            Assert.That(checkBox.IsChecked, Is.EqualTo(initiallyVisible), label);

            checkBox.IsChecked = !initiallyVisible;
            window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
                TestContext.CurrentContext.Test.Name, ref currentFrame);
            Assert.That(layerControl.IsVisible, Is.EqualTo(!initiallyVisible), label);
            checkBox.IsChecked = initiallyVisible;
        }
    }

    [AvaloniaTest]
    [TestCase("BUNN0", 0x005)]
    [TestCase("SL4D0", 0x087)]
    [TestCase("SLTD1", 0x099)]
    public void MapEditor_BgLayersAreToggledSeparately(string name, int index)
    {
        MapItem map = GetMapItem(name, index);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        editorVm.BgLayerDisplayed = false;
        Assert.That(editorVm.BgLayer.Select(l => l.IsVisible), Is.EqualTo(editorVm.BgLayer.Select(l => l.Layer == 1)));

        editorVm.BgObjectLayerDisplayed = false;
        Assert.That(editorVm.BgLayer.Any(l => l.IsVisible), Is.False);

        editorVm.BgLayerDisplayed = true;
        Assert.That(editorVm.BgLayer.Select(l => l.IsVisible), Is.EqualTo(editorVm.BgLayer.Select(l => l.Layer == 0)));
    }

    [AvaloniaTest]
    [TestCase("BUNN0", 0x005)]
    [TestCase("SL4D0", 0x087)]
    [TestCase("SLTD1", 0x099)]
    public void MapEditor_PathingMapMatchesMap(string name, int index)
    {
        MapItem map = GetMapItem(name, index);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        byte[] pathingBytes = map.Map.PathingMap.SelectMany(p => p).ToArray();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.PathingMap,
                Has.Count.EqualTo(map.Map.Settings.MapWidth * map.Map.Settings.MapHeight));
            Assert.That(editorVm.PathingMap.Select(p => p.Top).Distinct().Count(), Is.EqualTo(pathingBytes.Length));
            Assert.That(editorVm.PathingMap.Count(p => p.Color.Color == new Color(186, 0, 128, 0)),
                Is.EqualTo(pathingBytes.Count(b => b == 1)));
            Assert.That(editorVm.PathingMap.Count(p => p.Color.Color == new Color(186, 0, 200, 200)),
                Is.EqualTo(pathingBytes.Count(b => b == 2)));
        }

        SKPoint origin = map.GetOrigin(_project.Grp);
        for (int x = 0; x < map.Map.Settings.MapWidth; x++)
        {
            for (int y = 0; y < map.Map.Settings.MapHeight; y++)
            {
                SKPoint position = map.GetPositionFromGrid(x, y, origin);
                HighlightedSpace space =
                    editorVm.PathingMap.First(p => p.Top == new Point(position.X, position.Y));
                byte pathing = map.Map.Settings.SlgMode ? map.Map.PathingMap[x][y] : map.Map.PathingMap[y][x];
                Assert.That(space.Color.Color, Is.EqualTo(pathing switch
                {
                    1 => new(186, 0, 128, 0),
                    2 => new(186, 0, 200, 200),
                    _ => new Color(186, 255, 0, 0),
                }));
            }
        }
    }

    [AvaloniaTest]
    public void MapEditor_InteractableObjectsAreHighlighted()
    {
        MapItem map = GetMapItem("BUNN0", 0x005);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log);

        InteractableObject[] interactableObjects = [.. map.Map.InteractableObjects[..^1]];
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.InteractableObjects, Has.Count.EqualTo(interactableObjects.Length));
            Assert.That(editorVm.InteractableObjectsHiglightLayer.Select(l => (l.Index, l.ToolTip)),
                Is.EquivalentTo(interactableObjects.Select(io =>
                    (io.ObjectId, io.ObjectName.GetSubstitutedString(_project)))));
        }
    }

    [AvaloniaTest]
    [TestCase("SL4D0", 0x087, true)]
    [TestCase("SLTD1", 0x099, false)]
    public void MapEditor_ScrollingBgIsTiled(string name, int index, bool alternating)
    {
        MapItem map = GetMapItem(name, index);
        MapEditorViewModel editorVm = new(map, _mainWindowViewModel, _log) { ScrollingBgDisplayed = true };

        MapEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        int verticalTileCount = editorVm.ScrollingBgTileSource.Count / editorVm.ScrollingBgHorizontalTileCount;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.ScrollingBgTileWidth * editorVm.ScrollingBgHorizontalTileCount,
                Is.GreaterThanOrEqualTo(editorVm.CanvasWidth));
            Assert.That(editorVm.ScrollingBgTileHeight * verticalTileCount,
                Is.GreaterThanOrEqualTo(editorVm.CanvasHeight));
            Assert.That(editorVm.ScrollingBgTileSource.Select(t => t.ScaleX),
                Is.EqualTo(editorVm.ScrollingBgTileSource.Select((_, i) => alternating && i % 2 == 1 ? -1 : 1)));
        }
    }
}
