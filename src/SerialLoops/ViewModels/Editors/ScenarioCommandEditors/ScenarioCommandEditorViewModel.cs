using ReactiveHistory;
using ReactiveUI;
using ReactiveUI.Binding;
using ReactiveUI.SourceGenerators;
using SerialLoops.Lib.Items;
using SerialLoops.Models;
using SerialLoops.ViewModels.Panels;

namespace SerialLoops.ViewModels.Editors.ScenarioCommandEditors;

public partial class ScenarioCommandEditorViewModel : ViewModelBase
{
    public EditorTabsPanelViewModel Tabs { get; private set; }

    [Reactive] public partial PrettyScenarioCommand SelectedScenarioCommand { get; set; }

    protected int _parameter;

    public int Parameter
    {
        get => _parameter;
        set
        {
            this.RaiseAndSetIfChanged(ref _parameter, value);
            SelectedScenarioCommand.Parameter = $"{_parameter:D}";
            SelectedScenarioCommand.Scenario.Scenario.Commands[SelectedScenarioCommand.CommandIndex].Parameter =
                _parameter;
            SelectedScenarioCommand.Scenario.ScenarioCommands[SelectedScenarioCommand.CommandIndex] =
                (SelectedScenarioCommand.Verb, SelectedScenarioCommand.Parameter);
            SelectedScenarioCommand.Scenario.UnsavedChanges = true;
        }
    }

    public ScenarioCommandEditorViewModel(PrettyScenarioCommand command, EditorTabsPanelViewModel tabs,
        StackHistory history)
    {
        SelectedScenarioCommand = command;
        if (!int.TryParse(command.Parameter, out _parameter))
        {
            _parameter = 0;
        }

        Tabs = tabs;

        this.WhenAnyValue(e => e.Parameter).ObserveWithHistory(p => Parameter = p, Parameter, history);
    }

    public short MaxValue => short.MaxValue;
}
