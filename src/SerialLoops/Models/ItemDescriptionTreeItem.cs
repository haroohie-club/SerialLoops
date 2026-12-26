using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveUI;
using ReactiveUI.Binding;
using SerialLoops.Assets;
using SerialLoops.Lib.Items;
using SerialLoops.ViewModels;
using SerialLoops.ViewModels.Dialogs;
using SerialLoops.Views.Dialogs;

namespace SerialLoops.Models;

public class ItemDescriptionTreeItem : ITreeItem, IViewFor<ItemDescription>
{
    private readonly MainWindowViewModel _window;

    public string Text { get; set; }
    public Avalonia.Svg.Svg Icon { get; set; } = null;
    public ObservableCollection<ITreeItem> Children { get; set; } = null;
    public bool IsExpanded { get; set; } = false;

    public ItemDescriptionTreeItem(ItemDescription item, MainWindowViewModel window = null)
    {
        ViewModel = item;
        _window = window;
        this.Bind(ViewModel, vm => vm.DisplayName, v => v.Text);
    }

    public Control GetDisplay()
    {
        TextBlock textBlock = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
        };
        textBlock.Bind(TextBlock.TextProperty, ViewModel!.WhenAnyValue(vm => vm.DisplayName));
        StackPanel panel = new()
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Margin = new(2),
        };
        panel.Children.Add(textBlock);
        if (_window is not null)
        {
            ICommand findReferencesCommand = ReactiveCommand.Create(FindReferences);
            panel.ContextMenu = new();
            MenuItem references = new() { Header = Strings.ItemsPanelContextFindItems, Command = findReferencesCommand};
            panel.ContextMenu.Items.Add(references);
        }
        return panel;
    }

    public Control GetEditableDisplay()
    {
        if (ViewModel?.CanRename ?? false)
        {
            TextBox editBox = new();
            editBox.Bind(TextBox.TextProperty, ViewModel.WhenAnyValue(vm => vm.DisplayName));
            editBox.Unloaded += (_, _) =>
            {
                if (ViewModel is not null)
                {
                    _window.ItemExplorer.Source.SortBy(_window.ItemExplorer.Source.Columns[0], ListSortDirection.Ascending);
                    _window.OpenProject.ItemNames[ViewModel.Name] = ViewModel.DisplayName;
                    _window.OpenProject.Save(_window.Log);
                }
            };
            StackPanel editablePanel = new()
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Spacing = 3,
                IsEnabled = true,
            };
            editablePanel.Children.Add(editBox);
            return editablePanel;
        }

        return GetDisplay();
    }

    object IViewFor.ViewModel
    {
        get => ViewModel;
        set => ViewModel = (ItemDescription)value;
    }

    private void FindReferences()
    {
        if (_window is null)
        {
            return;
        }
        ItemReferencesDialogViewModel referencesViewModel = new(ViewModel, _window.OpenProject, _window.EditorTabs, _window.Log);
        ItemReferencesDialog referencesDialog = new() { DataContext = referencesViewModel };
        referencesDialog.Show(_window.Window);
    }

    public ItemDescription ViewModel { get; set; }
}
