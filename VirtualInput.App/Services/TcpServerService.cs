using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CommunicateSimul.Common.Protocol;
using CommunicateSimul.Common.Logging;

namespace VirtualInput.App.Services;

/// <summary>
/// TCP 서버. 클라이언트는 1개만 받음.
///
/// MFC 비교:
///  - CAsyncSocket 은 Listen() 후 OnAccept / OnReceive / OnClose 가상함수를
///    윈도우 메시지로 콜백받음. 여기서는 async/await 로 "받을 때까지 기다렸다가 다음 줄 실행"
///    형태로 같은 일을 순서대로 적음 (콜백 대신 루프).
///  - OnReceive 에서 버퍼를 모아 메시지 경계를 자르던 일은 StreamReader.ReadLineAsync() 가 대신함.
///  - OnClose 에 해당하는 것은 ReadLineAsync() 가 null 을 돌려주는 경우(상대가 정상 종료) 또는
///    IOException(강제 끊김).
///
/// 초기화(인사) 규칙:
///  - TCP 접속만으로는 "연결됨"이 아님. HELLO 를 받고 HELLO_ACK 를 보낸 뒤부터 초기화 완료.
///  - 초기화 전에는 HELLO 외의 메시지는 응답·로그 없이 무시하고, 연결 상태/로그/객체 전송도 동작하지 않음.
///    (MFC 에서 OnInitDialog 가 끝나기 전엔 컨트롤을 쓰지 않는 것과 같은 개념)
///
/// 이 클래스는 UI를 모름. 로그와 연결 상태는 이벤트로만 알리고, 이벤트는 백그라운드 스레드에서
/// 올 수 있으므로 ViewModel 에서 UI 스레드로 넘겨서 처리함.
/// </summary>
public sealed class TcpServerService
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    private TcpClient? _client;
    private StreamWriter? _writer;
    private bool _initialized;                               // HELLO / HELLO_ACK 완료 여부
    private int _seq;                                        // 내가 보내는 새 메시지 번호 (연결마다 0부터)
    private readonly SemaphoreSlim _sendLock = new(1, 1);   // 버튼(UI)과 수신 루프(HELLO_ACK)가 동시에 쓰지 않게

    public event Action<string>? Log;
    public event Action<bool>? ConnectionChanged;

    public bool IsRunning => _listener != null;
    public bool IsConnected => _initialized;

    public void Start(int port)
    {
        if (IsRunning) return;

        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, port);   // CAsyncSocket::Create(port) + Listen()
        _listener.Start();
        Log?.Invoke(LogFormatter.Format(LogKind.Sys, $"서버 시작 (port {port})"));

        _ = AcceptLoopAsync(_listener, _cts.Token);
    }

    public void Stop()
    {
        if (!IsRunning) return;

        _cts?.Cancel();
        _listener?.Stop();
        _listener = null;
        CloseClient();
        Log?.Invoke(LogFormatter.Format(LogKind.Sys, "서버 정지"));
    }

    /// <summary>객체 버튼 클릭 시 DETECTION 전송. 초기화 전에는 아무 동작도 하지 않음.</summary>
    public async Task SendDetectionAsync(int objectId, string name, int colorId)
    {
        if (!_initialized) return;

        var msg = new ProtocolMessage
        {
            Type = ProtocolMessage.Detection,
            Seq = Interlocked.Increment(ref _seq),
            ObjectId = objectId,
            Name = name,
            ColorId = colorId,
        };
        await SendAsync(msg);
    }

    // OnAccept 에 해당. 서버가 도는 동안 계속 접속을 받음.
    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client = await listener.AcceptTcpClientAsync(ct);

                if (_client != null)
                {
                    // 클라이언트는 1개만. 두 번째 접속은 바로 끊음.
                    Log?.Invoke(LogFormatter.Format(LogKind.Sys, $"이미 연결된 클라이언트가 있어 거절: {client.Client.RemoteEndPoint}"));
                    client.Close();
                    continue;
                }

                _ = HandleClientAsync(client, ct);
            }
        }
        catch (OperationCanceledException) { }   // Stop() 으로 정상 종료
        catch (ObjectDisposedException) { }
        catch (SocketException ex)
        {
            Log?.Invoke(LogFormatter.Format(LogKind.Err, $"접속 대기 오류: {ex.Message}"));
        }
    }

    // 클라이언트 1개의 수신 루프 (OnReceive + OnClose).
    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        _client = client;
        _initialized = false;
        _seq = 0;   // 재연결하면 1부터 다시 셈
        var stream = client.GetStream();
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        var reader = new StreamReader(stream, Encoding.UTF8);

        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null)
                {
                    if (_initialized) Log?.Invoke(LogFormatter.Format(LogKind.Sys, "클라이언트가 연결을 끊음"));
                    break;
                }

                await HandleMessageAsync(line, client);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            if (_initialized && !ct.IsCancellationRequested)
                Log?.Invoke(LogFormatter.Format(LogKind.Err, $"연결이 끊김: {ex.Message}"));
        }
        finally
        {
            if (_client == client) CloseClient();
        }
    }

    private async Task HandleMessageAsync(string line, TcpClient client)
    {
        ProtocolMessage msg;
        try
        {
            msg = ProtocolMessage.Parse(line);
        }
        catch (JsonException ex)
        {
            // 잘못된 메시지: 연결은 유지하고 로그만 남김 (초기화 전이면 조용히 무시)
            if (_initialized) Log?.Invoke(LogFormatter.Format(LogKind.Err, $"잘못된 메시지 무시: {line} ({ex.Message})"));
            return;
        }

        if (!_initialized)
        {
            if (msg.Type != ProtocolMessage.Hello) return;   // 초기화 전: HELLO 외에는 응답 없음

            // 초기화: HELLO_ACK 를 보낸 뒤부터 연결됨으로 봄
            var ack = new ProtocolMessage { Type = ProtocolMessage.HelloAck, Seq = msg.Seq };
            await SendAsync(ack);
            if (_client != client) return;   // 보내는 사이 끊김

            _initialized = true;
            Log?.Invoke(LogFormatter.Format(LogKind.Sys, $"클라이언트 연결: {client.Client.RemoteEndPoint}"));
            Log?.Invoke(LogFormatter.Format(msg, LogDirection.Receive));
            Log?.Invoke(LogFormatter.Format(ack, LogDirection.Send));
            ConnectionChanged?.Invoke(true);
            return;
        }

        // 로그는 JSON 원문 대신 "수신 응답 seq 3" 형태로
        Log?.Invoke(LogFormatter.Format(msg, LogDirection.Receive));

        switch (msg.Type)
        {
            case ProtocolMessage.Hello:
                // 응답은 받은 메시지와 같은 seq
                await SendAsync(new ProtocolMessage { Type = ProtocolMessage.HelloAck, Seq = msg.Seq });
                break;

            case ProtocolMessage.DetectionAck:
                // 수신 로그로 충분
                break;

            default:
                Log?.Invoke(LogFormatter.Format(LogKind.Err, $"알 수 없는 메시지 type: {msg.Type}"));
                break;
        }
    }

    /// <summary>한 줄 전송. 초기화 이후에만 송신 로그를 남김. 보낸 JSON 을 돌려줌.</summary>
    private async Task<string> SendAsync(ProtocolMessage msg)
    {
        string json = msg.ToJson();
        var writer = _writer;
        if (writer == null) return json;

        await _sendLock.WaitAsync();
        try
        {
            await writer.WriteLineAsync(json);   // CAsyncSocket::Send 와 달리 "보낸 바이트 수 < 요청 수" 처리를 직접 할 필요 없음
            if (_initialized) Log?.Invoke(LogFormatter.Format(msg, LogDirection.Send));   // 예) [DATA] --> 사람, (빨강), seq 3
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            if (_initialized) Log?.Invoke(LogFormatter.Format(LogKind.Err, $"송신 실패: {ex.Message}"));
        }
        finally
        {
            _sendLock.Release();
        }
        return json;
    }

    private void CloseClient()
    {
        if (_client == null) return;

        bool wasInitialized = _initialized;
        _initialized = false;
        _writer = null;
        _client.Close();
        _client = null;
        if (wasInitialized) ConnectionChanged?.Invoke(false);
    }
}
