using System.Windows.Input;

namespace FileNest.ViewModels;

/// <summary>A command that receives a value (for example, the item that was clicked).</summary>
public sealed class RelayCommand<T>(Action<T> execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => parameter is T;
    public void Execute(object? parameter)
    {
        if (parameter is T value) execute(value);
    }
}
