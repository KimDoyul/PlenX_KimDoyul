using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using CommunicateSimul.App.Services;
using CommunicateSimul.Common.Logging;
using CommunicateSimul.Common.Mvvm;
using CommunicateSimul.Common.Net;
using CommunicateSimul.Common.Protocol;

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

        _client.DetectionReceived += msg => OnUi(() => AddDetection(msg));

        // 통계표: 객체 표(101~104)대로 미리 한 행씩 만들어 둠 (MFC 에서 InsertItem 으로 행을 먼저 넣어두는 것과 같음)
        foreach (var (id, name) in ObjectCatalog.Objects)
            Stats.Add(new DetectionStatRow(id, name));

        ConnectCommand = new RelayCommand(_ => _ = ConnectAsync(), _ => !IsBusy);
        DisconnectCommand = new RelayCommand(_ => Disconnect(), _ => IsBusy);
        ResetStatsCommand = new RelayCommand(_ => ResetStats());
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

    /// <summary>통계표 행 목록. ListView 에 바인딩됨 (MFC CListCtrl 의 아이템 목록).</summary>
    public ObservableCollection<DetectionStatRow> Stats { get; } = new();

    /// <summary>합계 = 모든 행의 DETECT_COUNT 합.</summary>
    public int TotalCount => Stats.Sum(r => r.DetectCount);

    public ICommand ConnectCommand { get; }
    public ICommand DisconnectCommand { get; }
    public ICommand ResetStatsCommand { get; }

    /// <summary>객체 정보 수신 → 해당 ID 행의 색상 갱신, 카운트 +1.</summary>
    private void AddDetection(ProtocolMessage msg)
    {
        if (msg.ObjectId is not int id) return;

        var row = Stats.FirstOrDefault(r => r.Id == id);
        if (row == null)
        {
            // 표에 없는 ID 가 오면 행을 추가 (방어 코드)
            row = new DetectionStatRow(id, msg.Name ?? $"객체 {id}");
            Stats.Add(row);
        }

        row.Color = ObjectCatalog.Colors.GetValueOrDefault(msg.ColorId ?? 0, $"색상 {msg.ColorId}");
        row.DetectCount++;
        OnPropertyChanged(nameof(TotalCount));
    }

    /// <summary>통계 초기화: 카운트 0, 색상 비움. 행 자체는 유지.</summary>
    private void ResetStats()
    {
        foreach (var row in Stats)
        {
            row.DetectCount = 0;
            row.Color = DetectionStatRow.NoColor;
        }
        OnPropertyChanged(nameof(TotalCount));
        AddLog(LogKind.Sys, "통계 초기화");
    }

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
