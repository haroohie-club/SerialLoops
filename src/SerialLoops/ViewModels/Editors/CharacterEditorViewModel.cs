using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using HaruhiChokuretsuLib.Util;
using ReactiveHistory;
using ReactiveUI;
using ReactiveUI.Binding;
using ReactiveUI.SourceGenerators;
using SerialLoops.Assets;
using SerialLoops.Lib.Items;
using SerialLoops.Utility;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.ViewModels.Panels;
using SerialLoops.Views.Dialogs;
using SkiaSharp;

namespace SerialLoops.ViewModels.Editors;

public partial class CharacterEditorViewModel : EditorViewModel
{
    private readonly CharacterItem _character;

    public bool OverrideGeneratedNameplate
    {
        get => _character.NameplateOverride is not null;
        set
        {
            _character.NameplateOverride = value ? NameplateBitmap : null;
            if (!value)
                UpdateNameplateBitmap();
            this.RaisePropertyChanged();
            Description.UnsavedChanges = true;
        }
    }

    public EditorTabsPanelViewModel Tabs { get; }

    public string CharacterName
    {
        get => _character.NameplateProperties.Name;
        set
        {
            _character.NameplateProperties.Name = value;
            this.RaisePropertyChanged();
            UpdateNameplateBitmap();
            _character.UnsavedChanges = true;
        }
    }

    public SKColor TextColor
    {
        get => _character.NameplateProperties.NameColor;
        set
        {
            _character.NameplateProperties.NameColor = value;
            this.RaisePropertyChanged();
            UpdateNameplateBitmap();
            _character.UnsavedChanges = true;
        }
    }

    public SKColor PlateColor
    {
        get => _character.NameplateProperties.PlateColor;
        set
        {
            _character.NameplateProperties.PlateColor = value;
            this.RaisePropertyChanged();
            UpdateNameplateBitmap();
            _character.UnsavedChanges = true;
        }
    }

    public SKColor OutlineColor
    {
        get => _character.NameplateProperties.OutlineColor;
        set
        {
            _character.NameplateProperties.OutlineColor = value;
            this.RaisePropertyChanged();
            UpdateNameplateBitmap();
            _character.UnsavedChanges = true;
        }
    }

    public bool HasOutline
    {
        get => _character.NameplateProperties.HasOutline;
        set
        {
            _character.NameplateProperties.HasOutline = value;
            this.RaisePropertyChanged();
            UpdateNameplateBitmap();
            _character.UnsavedChanges = true;
        }
    }

    public ObservableCollection<SfxItem> Sfxs { get; }
    private SfxItem _voiceFont;
    public SfxItem VoiceFont
    {
        get => _voiceFont;
        set
        {
            this.RaiseAndSetIfChanged(ref _voiceFont, value);
            _character.MessageInfo.VoiceFont = _voiceFont.Index;
            _character.UnsavedChanges = true;
        }
    }

    public short TextTimer
    {
        get => _character.MessageInfo.TextTimer;
        set
        {
            _character.MessageInfo.TextTimer = value;
            this.RaisePropertyChanged();
            _character.UnsavedChanges = true;
        }
    }

    [Reactive]
    public partial SKBitmap NameplateBitmap { get; set; }

    private readonly SKBitmap _blankNameplateBitmap;
    private readonly SKBitmap _blankNameplateBaseArrowBitmap;

    public ICommand OverrideNameplateCommand { get; }

    private StackHistory _history;
    public ICommand UndoCommand { get; }
    public ICommand RedoCommand { get; }
    public KeyGesture UndoGesture { get; }
    public KeyGesture RedoGesture { get; }

    public CharacterColorPalette ColorPalette { get; } = new();

    public CharacterEditorViewModel(CharacterItem character, MainWindowViewModel window, ILogger log) : base(character, window, log)
    {
        _history = new();

        _character = character;
        Tabs = window.EditorTabs;

        Sfxs = new(window.OpenProject.Items.Where(i => i.Type == ItemDescription.ItemType.SFX).Cast<SfxItem>());
        _voiceFont = (SfxItem)window.OpenProject.Items.First(i =>
            i.Type == ItemDescription.ItemType.SFX && ((SfxItem)i).Index == _character.MessageInfo.VoiceFont);

        using Stream blankNameplateStream = AssetLoader.Open(new("avares://SerialLoops/Assets/Graphics/BlankNameplate.png"));
        _blankNameplateBitmap = SKBitmap.Decode(blankNameplateStream);
        using Stream blankNameplateBaseArrowStream = AssetLoader.Open(new("avares://SerialLoops/Assets/Graphics/BlankNameplateBaseArrow.png"));
        _blankNameplateBaseArrowBitmap = SKBitmap.Decode(blankNameplateBaseArrowStream);

        NameplateBitmap = new(64, 16);
        window.OpenProject.NameplateBitmap.ExtractSubset(NameplateBitmap,
            new(0, 16 * ((int)_character.MessageInfo.Character - 1), 64, 16 * (int)_character.MessageInfo.Character));

        OverrideNameplateCommand = ReactiveCommand.CreateFromTask(OverrideNameplate);

        this.WhenAnyValue(c => c.TextColor).ObserveWithHistory(t => TextColor = t, TextColor, _history);
        this.WhenAnyValue(c => c.PlateColor).ObserveWithHistory(p => PlateColor = p, PlateColor, _history);
        this.WhenAnyValue(c => c.OutlineColor).ObserveWithHistory(o => OutlineColor = o, OutlineColor, _history);
        this.WhenAnyValue(c => c.HasOutline).ObserveWithHistory(o => HasOutline = o, HasOutline, _history);
        this.WhenAnyValue(c => c.VoiceFont).ObserveWithHistory(v => VoiceFont = v, VoiceFont, _history);
        this.WhenAnyValue(c => c.TextTimer).ObserveWithHistory(t => TextTimer = t, TextTimer, _history);

        UndoCommand = ReactiveCommand.Create(() => _history.Undo());
        RedoCommand = ReactiveCommand.Create(() => _history.Redo());
        UndoGesture = GuiExtensions.CreatePlatformAgnosticCtrlGesture(Key.Z);
        RedoGesture = GuiExtensions.CreatePlatformAgnosticCtrlGesture(Key.Y);
    }

    private async Task OverrideNameplate()
    {
        string nameplateFile = (await Window.Window.ShowOpenFilePickerAsync(Strings.CharacterEditorSelectNameplateFilePickerTitle,
            [new(Strings.FiletypeSupportedImages) { Patterns = Shared.SupportedImageFiletypes }]))?.TryGetLocalPath();
        if (string.IsNullOrEmpty(nameplateFile))
        {
            return;
        }

        ImageCropResizeDialogViewModel cropResizeDialogViewModel = new(nameplateFile, NameplateBitmap.Width, NameplateBitmap.Height, _log);
        SKBitmap finalImage = await new ImageCropResizeDialog
        {
            DataContext = cropResizeDialogViewModel,
        }.ShowDialog<SKBitmap>(Window.Window);
        if (finalImage is null)
        {
            return;
        }

        NameplateBitmap = finalImage;
        _character.NameplateOverride = NameplateBitmap;
        Description.UnsavedChanges = true;
    }

    private void UpdateNameplateBitmap()
    {
        if (OverrideGeneratedNameplate)
        {
            return;
        }
        NameplateBitmap =
            _character.GetNewNameplate(_blankNameplateBitmap, _blankNameplateBaseArrowBitmap, Window.OpenProject);
    }
}

public class CharacterColorPalette : IColorPalette
{
    public Color GetColor(int colorIndex, int shadeIndex) =>
        CharacterItem.BuiltInColors[CharacterItem.BuiltInColors.Keys.ElementAt(colorIndex)].ToAvalonia();

    public int ColorCount => CharacterItem.BuiltInColors.Count;
    public int ShadeCount => 1;
}
