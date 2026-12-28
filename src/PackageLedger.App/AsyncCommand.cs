using System.Windows.Input;

namespace PackageLedger.App;

/// <summary>非同期処理を実行するコマンド。例外は action の側で処理する。</summary>
public sealed class AsyncCommand(Func<Task> action, Func<bool> can_execute) : ICommand
{
    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter)
    {
        return can_execute();
    }

    public async void Execute(object? parameter)
    {
        await action();
    }

    public void notifyCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
