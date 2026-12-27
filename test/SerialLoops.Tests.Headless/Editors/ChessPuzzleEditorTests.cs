using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using HaruhiChokuretsuLib.Archive;
using HaruhiChokuretsuLib.Archive.Data;
using HaruhiChokuretsuLib.Archive.Graphics;
using Moq;
using NUnit.Framework;
using SerialLoops.Lib;
using SerialLoops.Lib.Items;
using SerialLoops.Tests.Shared;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Editors;
using SerialLoops.Views.Editors;

namespace SerialLoops.Tests.Headless.Editors;

[TestFixture]
public class ChessPuzzleEditorTests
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
        grpMock.SetupMockedFile("CHS_SYS_00.DNX", _uiVals.AssetsDirectory, 0x19E, _log, ref offset);
        grpMock.SetupMockedFile("CHS_SYS_01.DNX", _uiVals.AssetsDirectory, 0x1A1, _log, ref offset);
        _project.Grp = grpMock.Object;
        _project.Grp.Files = [];
        _project.Dat = new() { Files = [] };
        _project.Evt = new() { Files = [] };
        _project.ChessPieceImages = Enum.GetValues<ChessFile.ChessPiece>()
            .ToDictionary(p => p, p => ChessPuzzleItem.GetChessPiece(p, _project.Grp));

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
        _project.Name = nameof(ChessPuzzleEditorTests);

        _project.Items = [];
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_project.MainDirectory))
        {
            Directory.Delete(_project.MainDirectory, true);
        }
    }

    private ChessPuzzleItem GetChessPuzzleItem(string name, int index)
    {
        ChessFile chessFile = new() { Index = index, Name = $"{name}S" };
        chessFile.Initialize(File.ReadAllBytes(Path.Combine(_uiVals.AssetsDirectory, $"{name}.bin")), 0, _log);
        ChessPuzzleItem chessPuzzle = new(chessFile);
        _project.Items.Add(chessPuzzle);
        return chessPuzzle;
    }

    private static Point GetPiecePosition(ChessPuzzleEditorView editor, Window window, int pieceIndex)
    {
        return editor.FindDescendantOfType<ItemsControl>()!.ContainerFromIndex(pieceIndex)!
            .TranslatePoint(new(8, 16), window)!.Value;
    }

    private static void DragPiece(ChessPuzzleEditorView editor, Window window, int currentIndex, int newIndex)
    {
        Point start = GetPiecePosition(editor, window, currentIndex);
        Point end = GetPiecePosition(editor, window, newIndex);
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + (end - start) / 2, RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
    }

    [AvaloniaTest]
    [TestCase("CHS00", 0x009, 1, 120, 0, 32)]
    [TestCase("CHS002", 0x00B, 1, 0, 1, 6)]
    [TestCase("CHS100", 0x06D, 99, 0, 0, 32)]
    public void ChessPuzzleEditor_PuzzleIsDisplayed(string name, int index, int numMoves, int timeLimit, int unknown08,
        int pieceCount)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem(name, index);
        string initialSource = chessPuzzle.ChessPuzzle.GetSource([]);
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(editorVm.NumMoves, Is.EqualTo(numMoves));
            Assert.That(editorVm.TimeLimit, Is.EqualTo(timeLimit));
            Assert.That(editorVm.Unknown08, Is.EqualTo(unknown08));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(chessPuzzle.ChessPuzzle.Chessboard));
            Assert.That(editorVm.Pieces.Count(p => p.Piece != ChessFile.ChessPiece.Empty), Is.EqualTo(pieceCount));
            Assert.That(editor.FindDescendantOfType<Image>()?.Source, Is.Not.Null);
            Assert.That(chessPuzzle.UnsavedChanges, Is.False);
            Assert.That(chessPuzzle.ChessPuzzle.GetSource([]), Is.EqualTo(initialSource));
        }
    }

    [AvaloniaTest]
    [TestCase(0, nameof(ChessFile.NumMoves), 4)]
    [TestCase(1, nameof(ChessFile.TimeLimit), 180)]
    [TestCase(2, nameof(ChessFile.Unknown08), 20)]
    public void ChessPuzzleEditor_SettingsCanBeChanged(int boxIndex, string setting, int newValue)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        TextBox settingBox = editor.GetVisualDescendants().OfType<NumericUpDown>().ElementAt(boxIndex)
            .FindDescendantOfType<TextBox>();
        Assert.That(settingBox, Is.Not.Null);
        Assert.That(settingBox.Focus(), Is.True);
        settingBox.SelectAll();
        window.KeyTextInput($"{newValue}");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(ChessFile).GetProperty(setting)!.GetValue(chessPuzzle.ChessPuzzle), Is.EqualTo(newValue));
            Assert.That(chessPuzzle.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(false, 1)]
    [TestCase(true, 50)]
    public void ChessPuzzleEditor_MovesLimitCanBeRemoved(bool removeMovesLimit, int expectedNumMoves)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        CheckBox removeMovesLimitBox = editor.FindDescendantOfType<CheckBox>();
        Assert.That(removeMovesLimitBox, Is.Not.Null);
        removeMovesLimitBox.IsChecked = removeMovesLimit;
        TextBox numMovesBox = editor.FindDescendantOfType<NumericUpDown>().FindDescendantOfType<TextBox>();
        Assert.That(numMovesBox, Is.Not.Null);
        Assert.That(numMovesBox.Focus(), Is.True);
        numMovesBox.SelectAll();
        window.KeyTextInput("50");
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(chessPuzzle.ChessPuzzle.NumMoves, Is.EqualTo(expectedNumMoves));
    }

    [AvaloniaTest]
    [TestCase(22, 30)]
    [TestCase(22, 11)]
    [TestCase(54, 0)]
    [TestCase(7, 63)]
    public void ChessPuzzleEditor_PiecesCanBeDragged(int currentIndex, int newIndex)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessFile.ChessPiece[] expectedChessboard = [.. initialChessboard];
        expectedChessboard[newIndex] = initialChessboard[currentIndex];
        expectedChessboard[currentIndex] = initialChessboard[newIndex];
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        DragPiece(editor, window, currentIndex, newIndex);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(expectedChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(expectedChessboard));
            Assert.That(editorVm.Pieces.Select(p => new Point(p.X, p.Y)), Is.EqualTo(Enumerable.Range(0, 64)
                .Select(i => ChessPuzzleItem.GetChessPiecePosition(i)).Select(p => new Point(p.X, p.Y))));
            Assert.That(chessPuzzle.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    public void ChessPuzzleEditor_EmptySpacesCannotBeDragged()
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        DragPiece(editor, window, 30, 22);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(initialChessboard));
            Assert.That(chessPuzzle.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase(22, -1)]
    [TestCase(22, 64)]
    [TestCase(7, -1)]
    public void ChessPuzzleEditor_PiecesCanBeRemoved(int currentIndex, int newIndex)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessFile.ChessPiece[] expectedChessboard = [.. initialChessboard];
        expectedChessboard[currentIndex] = ChessFile.ChessPiece.Empty;
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        editorVm.MovePiece(currentIndex, newIndex);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(expectedChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(expectedChessboard));
            Assert.That(chessPuzzle.UnsavedChanges, Is.True);
        }

        editorVm.UndoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(initialChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(initialChessboard));
        }
        editorVm.RedoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(expectedChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(expectedChessboard));
        }
    }

    [AvaloniaTest]
    public void ChessPuzzleEditor_MovedPiecesCanBeRemoved()
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        editorVm.MovePiece(22, 11);
        ChessFile.ChessPiece[] movedChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        editorVm.MovePiece(11, -1);
        ChessFile.ChessPiece[] finalChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        Assert.That(finalChessboard, Does.Not.Contain(ChessFile.ChessPiece.WhiteQueen));

        editorVm.UndoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(movedChessboard));
        editorVm.UndoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(initialChessboard));
        editorVm.RedoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(movedChessboard));
        editorVm.RedoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(finalChessboard));
    }

    [AvaloniaTest]
    public void ChessPuzzleEditor_EmptySpacesCannotBeRemoved()
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        editorVm.MovePiece(30, -1);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(initialChessboard));
            Assert.That(chessPuzzle.UnsavedChanges, Is.False);
        }
    }

    [AvaloniaTest]
    [TestCase(22, 200, 80)]
    [TestCase(54, 80, 185)]
    public void ChessPuzzleEditor_PiecesCanBeDraggedOffBoard(int pieceIndex, int x, int y)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] expectedChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        expectedChessboard[pieceIndex] = ChessFile.ChessPiece.Empty;
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Point start = GetPiecePosition(editor, window, pieceIndex);
        Point end = editor.FindDescendantOfType<ItemsControl>()!.TranslatePoint(new(x, y), window)!.Value;
        window.MouseMove(start);
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + (end - start) / 2, RawInputModifiers.LeftMouseButton);
        window.MouseMove(end, RawInputModifiers.LeftMouseButton);
        window.MouseUp(end, MouseButton.Left);
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(expectedChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(expectedChessboard));
            Assert.That(chessPuzzle.UnsavedChanges, Is.True);
        }
    }

    [AvaloniaTest]
    [TestCase(22, true)]
    [TestCase(30, false)]
    public void ChessPuzzleEditor_PiecesAreHighlightedOnHover(int pieceIndex, bool isHighlighted)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        ChessPuzzleEditorView editor = new() { DataContext = editorVm };
        Window window = new() { Content = editor };
        window.Show();

        int currentFrame = 0;
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Panel piece = editor.FindDescendantOfType<ItemsControl>()!.ContainerFromIndex(pieceIndex)
            .FindDescendantOfType<Panel>();
        Assert.That(piece, Is.Not.Null);
        window.MouseMove(GetPiecePosition(editor, window, pieceIndex));
        window.CaptureAndSaveFrame(Path.Combine(_uiVals.AssetsDirectory, "artifacts"),
            TestContext.CurrentContext.Test.Name, ref currentFrame);
        Assert.That(piece.Background == Brushes.Gold, Is.EqualTo(isHighlighted));

        window.MouseMove(new(window.Width - 1, window.Height - 1));
        Assert.That(piece.Background, Is.Not.EqualTo(Brushes.Gold));
    }

    [AvaloniaTest]
    [TestCase(22, 30)]
    [TestCase(22, 11)]
    public void ChessPuzzleEditor_MovesCanBeUndoneAndRedone(int currentIndex, int newIndex)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem("CHS002", 0x00B);
        ChessFile.ChessPiece[] initialChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);

        editorVm.MovePiece(currentIndex, newIndex);
        ChessFile.ChessPiece[] movedChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];
        editorVm.MovePiece(54, 0);
        ChessFile.ChessPiece[] finalChessboard = [.. chessPuzzle.ChessPuzzle.Chessboard];

        editorVm.UndoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(movedChessboard));
        editorVm.UndoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(initialChessboard));
        editorVm.RedoCommand.Execute(null);
        Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(movedChessboard));
        editorVm.RedoCommand.Execute(null);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(chessPuzzle.ChessPuzzle.Chessboard, Is.EqualTo(finalChessboard));
            Assert.That(editorVm.Pieces.Select(p => p.Piece), Is.EqualTo(finalChessboard));
        }
    }

    [AvaloniaTest]
    [TestCase("CHS00", 0x009)]
    [TestCase("CHS002", 0x00B)]
    public void ChessPuzzleEditor_ChangesAreSaved(string name, int index)
    {
        ChessPuzzleItem chessPuzzle = GetChessPuzzleItem(name, index);
        ChessPuzzleEditorViewModel editorVm = new(chessPuzzle, _mainWindowViewModel, _log);
        string initialSource = chessPuzzle.ChessPuzzle.GetSource([]);

        editorVm.TimeLimit = 123;
        editorVm.MovePiece(54, 32);
        _mainWindowViewModel.SaveProjectCommand.Execute(null);

        Assert.That(chessPuzzle.UnsavedChanges, Is.False);
        foreach (string directory in new[] { _project.IterativeDirectory, _project.BaseDirectory })
        {
            string sourceFile = Path.Combine(directory, "assets", "data", $"{index:X3}.s");
            Assert.That(File.Exists(sourceFile), Is.True);
            string savedSource = File.ReadAllText(sourceFile);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(savedSource, Is.Not.EqualTo(initialSource));
                Assert.That(savedSource, Is.EqualTo(chessPuzzle.ChessPuzzle.GetSource([])));
                Assert.That(savedSource, Does.Contain(".word 123"));
            }
        }
    }
}
