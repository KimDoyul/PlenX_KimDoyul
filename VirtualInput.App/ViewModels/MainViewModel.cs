using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Input;
using CommunicateSimul.Common.Logging;
using CommunicateSimul.Common.Mvvm;
using CommunicateSimul.Common.Net;
using CommunicateSimul.Common.Protocol;
using VirtualInput.App.Services;

namespace VirtualInput.App.ViewModels;

/// <summary>
/// Virtual Input 메인 화면의 ViewModel.
/// MFC 대화상자 클래스(CDialog 파생)의 멤버 변수 + 버튼 핸들러 역할을 하지만,
/// 컨트롤(CButton, CListBox 등)을 직접 참조하지 않으므로 화면과 분리됨.
/// </summary>
public sealed class MainViewModel : ViewModelBase
{
    private readonly TcpServerService _server = new();

    private string _port = PortValidator.DefaultPort.ToString();
    private bool _isRunning;
    private bool _isConnected;

    public MainViewModel()
    {
        // 서비스 이벤트는 백그라운드 스레드에서 올 수 있음.
        // MFC에서 작업 스레드가 컨트롤을 직접 만지지 않고 PostMessage 로 UI 스레드에 넘기던 것처럼,
        // Dispatcher.Invoke 로 UI 스레드에서 처리함.
        _server.Log += line => OnUi(() => Logs.Add(line));   // 서비스가 이미 형식을 맞춘 한 줄
        _server.ConnectionChanged += connected => OnUi(() =>
        {
            IsConnected = connected;
            RelayCommand.Refresh();
        });

        StartCommand = new RelayCommand(_ => Start(), _ => !IsRunning);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsRunning);
        SendObjectCommand = new RelayCommand(p => _ = SendObjectAsync(p), _ => IsConnected);
    }

    public string Port
    {
        get => _port;
        set => SetProperty(ref _port, value);
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsPortEditable));
            }
        }
    }

    /// <summary>서버가 도는 동안은 포트를 바꿀 수 없음.</summary>
    public bool IsPortEditable => !IsRunning;

    public bool IsConnected
    {
        get => _isConnected;
        private set
        {
            if (SetProperty(ref _isConnected, value)) OnPropertyChanged(nameof(StatusText));
        }
    }

    public string StatusText =>
        IsConnected ? "연결됨" : IsRunning ? "대기 중" : "정지";

    public ObservableCollection<string> Logs { get; } = new();

    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand SendObjectCommand { get; }

    private void Start()
    {
        if (!PortValidator.TryParse(Port, out int port))
        {
            AddLog(LogKind.Err, $"잘못된 포트: {Port}");
            return;
        }

        try
        {
            _server.Start(port);
            IsRunning = true;
        }
        catch (SocketException ex)
        {
            AddLog(LogKind.Err, $"서버 시작 실패: {ex.Message}");   // 예: 포트 사용 중
        }
        RelayCommand.Refresh();
    }

    private void Stop()
    {
        _server.Stop();
        IsRunning = false;
        RelayCommand.Refresh();
    }

    // 버튼의 CommandParameter 로 objectId(101~104) 가 들어옴.
    private async Task SendObjectAsync(object? parameter)
    {
        if (!int.TryParse(parameter?.ToString(), out int objectId) ||
            !ObjectCatalog.Objects.ContainsKey(objectId))
        {
            AddLog(LogKind.Err, $"알 수 없는 객체: {parameter}");
            return;
        }

        int colorId = ObjectCatalog.RandomColorId();
        await _server.SendDetectionAsync(objectId, colorId);   // 이름은 CreateDetection 이 표에서 채움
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

    /// <summary>창이 닫힐 때 서버 정리.</summary>
    public void Shutdown() => _server.Stop();
}
