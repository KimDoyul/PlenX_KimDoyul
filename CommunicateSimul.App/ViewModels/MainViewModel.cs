using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunicateSimul.App.Services;
using CommunicateSimul.Common.Logging;
using CommunicateSimul.Common.Mvvm;
using CommunicateSimul.Common.Net;

namespace CommunicateSimul.App.ViewModels;

/// <summary>
/// 앱 메인 화면의 ViewModel. MFC 대화상자 클래스의 멤버 변수 + 버튼 핸들러 역할이지만
/// 컨트롤을 직접 참조하지 않음 (화면은 바인딩으로만 연결).
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly TcpClientService _client = new();

    private string _ip = "127.0.0.1";
    private string _port = PortValidator.DefaultPort.ToString();
    private ConnectionState _state = ConnectionState.Disconnected;

    public MainViewModel()
    {
        // 서비스 이벤트는 백그라운드 스레드에서 올 수 있으므로 UI 스레드로 넘김 (MFC PostMessage 와 같은 목적)
        _client.Log += line => OnUi(() => Logs.Add(line));   // 서비스가 이미 형식을 맞춘 한 줄
        // 상대가 끊거나 연결 실패 → 빨강 + 원인 로그 (사용자가 해제한 경우는 이 이벤트가 오지 않음 → 회색)
        _client.ConnectionError += reason => OnUi(() =>
        {
            AddLog(LogKind.Err, reason);
            State = ConnectionState.Error;
        });
        _client.ConnectionChanged += connected => OnUi(() =>
        {
            if (connected) State = ConnectionState.Connected;
            else if (State == ConnectionState.Connected) State = ConnectionState.Disconnected;   // 오류 상태는 유지
        });

        ConnectCommand = new RelayCommand(_ => _ = ConnectAsync(), _ => !IsBusy);
        DisconnectCommand = new RelayCommand(_ => Disconnect(), _ => IsBusy);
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

    /// <summary>
    /// 연결 상태. 화면의 인디케이터 색과 글자가 이 값 하나에 바인딩됨.
    /// MFC 라면 상태가 바뀔 때마다 SetWindowText + Invalidate(OnCtlColor 에서 브러시 변경)를
    /// 직접 불러야 하지만, 여기서는 값만 바꾸면 화면이 따라옴.
    /// </summary>
    public ConnectionState State
    {
        get => _state;
        private set
        {
            if (!SetProperty(ref _state, value)) return;
            OnPropertyChanged(nameof(StateText));
            OnPropertyChanged(nameof(IsInputEditable));
            RelayCommand.Refresh();
        }
    }

    public string StateText => State switch
    {
        ConnectionState.Connecting => "연결 중",
        ConnectionState.Connected => "연결됨",
        ConnectionState.Error => "오류",
        _ => "연결 안 됨",
    };

    /// <summary>연결 중이거나 연결된 상태.</summary>
    private bool IsBusy => State is ConnectionState.Connecting or ConnectionState.Connected;

    /// <summary>연결 중/연결됨 상태에서는 IP·포트를 바꿀 수 없음.</summary>
    public bool IsInputEditable => !IsBusy;

    public ObservableCollection<string> Logs { get; } = new();

    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }

    private async Task ConnectAsync()
    {
        if (string.IsNullOrWhiteSpace(Ip))
        {
            AddLog(LogKind.Err, "IP를 입력하세요");
            return;
        }
        if (!PortValidator.TryParse(Port, out int port))
        {
            AddLog(LogKind.Err, $"잘못된 포트: {Port}");
            return;
        }

        State = ConnectionState.Connecting;
        AddLog(LogKind.Sys, $"연결 시도: {Ip.Trim()}:{port}");

        bool ok = await _client.ConnectAsync(Ip.Trim(), port);

        // 연결 중에 사용자가 해제를 눌렀으면 State 는 이미 Disconnected 이므로 건드리지 않음
        if (!ok && State == ConnectionState.Connecting)
            State = ConnectionState.Error;
    }

    private void Disconnect()
    {
        State = ConnectionState.Disconnected;
        _client.Disconnect();
    }

    // 화면에서 직접 남기는 로그도 서비스와 같은 공용 함수로 만듦
    private void AddLog(LogKind kind, string text) =>
        Logs.Add(LogFormatter.Format(kind, text));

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
