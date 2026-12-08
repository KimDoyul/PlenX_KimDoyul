using System.Windows.Input;

namespace CommunicateSimul.Common.Mvvm;

/// <summary>
/// 버튼 클릭을 ViewModel 메서드에 연결하는 명령.
/// MFC의 ON_BN_CLICKED(IDC_BUTTON, OnBnClicked) 메시지 맵 + ON_UPDATE_COMMAND_UI(Enable 여부)를
/// 합쳐 놓은 것과 비슷함. Execute = 클릭 처리, CanExecute = 버튼 활성/비활성.
/// </summary>
public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public void Execute(object? parameter) => _execute(parameter);

    /// <summary>상태가 바뀌었을 때 버튼 활성 여부를 다시 계산하게 함.</summary>
    public static void Refresh() => CommandManager.InvalidateRequerySuggested();
}
