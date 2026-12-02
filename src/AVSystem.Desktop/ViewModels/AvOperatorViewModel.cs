using System.Windows.Input;
using AVSystem.Core.AvOperator;
using Microsoft.Win32;

namespace AVSystem.Desktop.ViewModels;

public sealed class AvOperatorViewModel(IAvOperatorWorkspaceSource source) : OperatorWorkspace(source)
{
    private string? selectedFilePath;
    private TalkPresentation? selectedTalk;
    private TransferMethod transferMethod;

    public string? SelectedFilePath { get => selectedFilePath; private set { selectedFilePath = value; Changed(); } }
    public TalkPresentation? SelectedTalk { get => selectedTalk; set { selectedTalk = value; Changed(); } }
    public TransferMethod TransferMethod { get => transferMethod; set { transferMethod = value; Changed(); } }
    public string TransferBlockedReason => "Transfer unavailable: authenticated assignments, approved upload/LAN adapters and durable audit/reconciliation are required. Selecting a file does not upload or transfer it.";
    public ICommand BrowseFileCommand => new OperatorCommand(() =>
    {
        var dialog = new OpenFileDialog { Title = "Select a presentation — no transfer will start", CheckFileExists = true, Multiselect = false };
        if (dialog.ShowDialog() == true) SelectedFilePath = dialog.FileName;
    });
    // No speculative dispatch path: an available UI control must not bypass unapproved contracts.
    public ICommand StartTransferCommand => new OperatorCommand(() => { }, () => false);
}

internal sealed class OperatorCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) { if (CanExecute(parameter)) execute(); }
}
