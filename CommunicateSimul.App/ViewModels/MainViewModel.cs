using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunicateSimul.App.Services;
using CommunicateSimul.Common.Mvvm;

namespace CommunicateSimul.App.ViewModels;

/// <summary>
/// 앱 메인 화면의 ViewModel. MFC 대화상자 클래스의 멤버 변수 + 버튼 핸들러 역할이지만
/// 컨트롤을 직접 참조하지 않음 (화면은 바인딩으로만 연결).
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly TcpClientService _client = new();

    private string _ip = "127.0.0.1";
    private string _port = "3000";
    private bool _isConnecting;
    private bool _isConnected;

    public MainViewModel()
    {
        // 서비스 이벤트는 백그라운드 스레드에서 올 수 있으므로 UI 스레드로 넘김 (MFC PostMessage 와 같은 목적)
        _client.Log += text => OnUi(() => AddLog(text));
        _client.ConnectionChanged += connected => OnUi(() =>
        {
            IsConnected = connected;
            RelayCommand.Refresh();
        });

        ConnectCommand = new RelayCommand(_ => _ = ConnectAsync(), _ => !IsConnecting && !IsConnected);
        DisconnectCommand = new RelayCommand(_ => Disconnect(), _ => IsConnecting || IsConnected);
    }

    public string Ip
    {
        get => _ip;
        set => SetProperty(ref _ip, value);
    }

    public string Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public bool IsConnecting
    {
        get => _isConnecting;
        private set
        {
            if (SetProperty(ref _isConnecting, value)) OnPropertyChanged(nameof(IsInputEditable));
        }
    }

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (SetProperty(ref _isConnected, value)) OnPropertyChanged(nameof(IsInputEditable));
        }
    }

    /// <summary>연결 중/연결됨 상태에서는 IP·포트를 바꿀 수 없음.</summary>
    public bool IsInputEditable => !IsConnecting && !IsConnected;

    public ObservableCollection<string> Logs { get; } = new();

    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }

    private async Task ConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(Ip))
        {
            AddLog("IP를 입력하세요");
            return;
        }
        if (!int.TryParse(Port, out int port) || port < 1 || port > 65535)
        {
            AddLog($"잘못된 포트: {Port}");
            return;
        }

        IsConnecting = true;
        RelayCommand.Refresh();
        AddLog($"연결 시도: {Ip.Trim()}:{port}");

        await _client.ConnectAsync(Ip.Trim(), port);

        IsConnecting = false;
        RelayCommand.Refresh();
    }

    private void Disconnect()
    {
        _client.Disconnect();
        IsConnecting = false;
        RelayCommand.Refresh();
    }

    private void AddLog(string text) =>
        Logs.Add($"[{DateTime.Now:HH:mm:ss}] {text}");

    private static void OnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        if (dispatcher.CheckAccess()) action();
        else dispatcher.Invoke(action);
    }

    /// <summary>창이 닫힐 때 연결 정리.</summary>
    public void Shutdown() => _client.Disconnect();
}
