using System.Collections.Generic;
using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Layout;
using ReactiveUI;
using ReactiveUI.Binding;
using SerialLoops.Lib.Script;
using SerialLoops.ViewModels.Editors;

namespace SerialLoops.Models;

public class ScriptSectionTreeItem : ITreeItem, IViewFor<ReactiveScriptSection>
{
    public string Text { get; set; }
    public Avalonia.Svg.Svg Icon { get; set; } = null;
    public ObservableCollection<ITreeItem> Children { get; set; }
    public bool IsExpanded { get; set; } = true;

    public ScriptSectionTreeItem(ReactiveScriptSection section, List<ScriptItemCommand> commands)
    {
        ViewModel = section;
        this.OneWayBind(ViewModel, vm => vm.Commands, v => v.Children);
        this.Bind(ViewModel, vm => vm.Name, v => v.Text);

    }

    public Control GetDisplay()
    {
        TextBlock textBlock = new() { VerticalAlignment = VerticalAlignment.Center, };
        textBlock.Bind(TextBlock.TextProperty, ViewModel!.WhenAnyValue(vm => vm.DisplayName));
        StackPanel panel = new()
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 3,
            Margin = new(2),
        };
        panel.Children.Add(textBlock);
        return panel;
    }

    object IViewFor.ViewModel
    {
        get => ViewModel;
        set => ViewModel = (ReactiveScriptSection)value;
    }

    public ReactiveScriptSection ViewModel { get; set; }
}
