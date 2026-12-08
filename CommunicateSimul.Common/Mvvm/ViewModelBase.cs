using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace CommunicateSimul.Common.Mvvm;

/// <summary>
/// 값이 바뀌면 화면에 알려주는 기본 클래스.
/// MFC에서는 멤버 변수를 바꾼 뒤 UpdateData(FALSE) 를 직접 불러 컨트롤에 반영했지만,
/// WPF 바인딩은 PropertyChanged 이벤트를 받아 자동으로 화면을 갱신함.
/// </summary>
public abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
