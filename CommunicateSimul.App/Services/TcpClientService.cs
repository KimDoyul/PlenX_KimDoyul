using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using CommunicateSimul.Common.Protocol;

namespace CommunicateSimul.App.Services;

/// <summary>
/// TCP 클라이언트. Virtual Input(서버)에 접속하고 인사(HELLO / HELLO_ACK)까지 처리.
///
/// MFC 비교:
///  - CAsyncSocket::Connect() 후 OnConnect 콜백을 기다리던 것을 await ConnectAsync() 한 줄로 처리.
///  - OnReceive / OnClose 콜백 대신 ReadLineAsync() 루프. null 이 오면 서버가 끊은 것(OnClose).
///
/// 초기화 규칙: HELLO_ACK 를 받아야 "연결됨". 그 전에는 다른 메시지를 무시함.
/// UI 를 모르는 클래스이므로 결과는 이벤트로만 알림 (백그라운드 스레드에서 올 수 있음).
/// </summary>
public sealed class TcpClientService
{
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(5);

    private TcpClient? _client;
    private StreamWriter? _writer;
    private CancellationTokenSource? _cts;
    private bool _initialized;
    private int _seq;                                        // 내가 보내는 새 메시지 번호 (연결마다 0부터)
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public event Action<string>? Log;
    public event Action<bool>? ConnectionChanged;

    public bool IsConnected => _initialized;

    /// <summary>접속 → HELLO 전송 → HELLO_ACK 대기. 성공하면 true.</summary>
    public async Task<bool> ConnectAsync(string host, int port)
    {
        Disconnect(silent: true);

        var client = new TcpClient();
        var cts = new CancellationTokenSource();
        _client = client;
        _cts = cts;
        _initialized = false;
        _seq = 0;   // 재연결하면 1부터 다시 셈

        try
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token))
            {
                timeout.CancelAfter(HelloTimeout);
                await client.ConnectAsync(host, port, timeout.Token);   // CAsyncSocket::Connect + OnConnect
            }
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException)
        {
            if (_client == client)
            {
                Log?.Invoke(ex is SocketException se ? $"연결 실패: {se.Message}" : "연결 실패: 시간 초과");
                Cleanup();
            }
            return false;
        }

        var stream = client.GetStream();
        _writer = new StreamWriter(stream, new UTF8Encoding(false)) { NewLine = "\n", AutoFlush = true };
        var reader = new StreamReader(stream, Encoding.UTF8);

        // 1) 인사 전송
        var hello = new ProtocolMessage { Type = ProtocolMessage.Hello, Seq = Interlocked.Increment(ref _seq) };
        string helloJson = await SendAsync(hello);

        // 2) 인사 응답 대기 (HELLO_ACK + 같은 seq). 그 외 메시지는 무시.
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cts.Token);
            timeout.CancelAfter(HelloTimeout);

            while (true)
            {
                string? line = await reader.ReadLineAsync(timeout.Token);
                if (line == null) throw new IOException("서버가 연결을 끊음");

                if (TryParse(line, out var msg) &&
                    msg.Type == ProtocolMessage.HelloAck && msg.Seq == hello.Seq)
                {
                    _initialized = true;
                    Log?.Invoke($"서버 연결: {host}:{port}");
                    Log?.Invoke($"송신: {helloJson}");
                    Log?.Invoke($"수신: {line}");
                    ConnectionChanged?.Invoke(true);
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or ObjectDisposedException)
        {
            if (_client == client && !cts.IsCancellationRequested)
            {
                Log?.Invoke(ex is OperationCanceledException ? "연결 실패: 인사 응답 없음" : $"연결 실패: {ex.Message}");
                Cleanup();
            }
            return false;
        }

        // 3) 이후 수신은 백그라운드 루프에서
        _ = ReceiveLoopAsync(client, reader, cts.Token);
        return true;
    }

    /// <summary>사용자가 해제 버튼을 눌렀을 때.</summary>
    public void Disconnect() => Disconnect(silent: false);

    private void Disconnect(bool silent)
    {
        if (_client == null) return;
        bool wasInitialized = _initialized;
        Cleanup();
        if (!silent && wasInitialized) Log?.Invoke("연결 해제");
    }

    // OnReceive + OnClose 역할.
    private async Task ReceiveLoopAsync(TcpClient client, StreamReader reader, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                string? line = await reader.ReadLineAsync(ct);
                if (line == null)
                {
                    Log?.Invoke("서버가 연결을 끊음");
                    break;
                }

                if (!TryParse(line, out _))
                {
                    Log?.Invoke($"잘못된 메시지 무시: {line}");
                    continue;
                }

                // 객체 정보 처리(DETECTION_ACK, 통계)는 다음 단계에서 추가
                Log?.Invoke($"수신: {line}");
            }
        }
        catch (OperationCanceledException) { }          // 사용자가 해제
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            if (!ct.IsCancellationRequested)
                Log?.Invoke($"연결이 끊김: {ex.Message}");
        }
        finally
        {
            if (_client == client) Cleanup();
        }
    }

    private async Task<string> SendAsync(ProtocolMessage msg)
    {
        string json = msg.ToJson();
        var writer = _writer;
        if (writer == null) return json;

        await _sendLock.WaitAsync();
        try
        {
            await writer.WriteLineAsync(json);
            if (_initialized) Log?.Invoke($"송신: {json}");
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            if (_initialized) Log?.Invoke($"송신 실패: {ex.Message}");
        }
        finally
        {
            _sendLock.Release();
        }
        return json;
    }

    private static bool TryParse(string line, out ProtocolMessage msg)
    {
        try
        {
            msg = ProtocolMessage.Parse(line);
            return true;
        }
        catch (JsonException)
        {
            msg = null!;
            return false;
        }
    }

    private void Cleanup()
    {
        bool wasInitialized = _initialized;
        _initialized = false;
        _cts?.Cancel();
        _cts = null;
        _writer = null;
        _client?.Close();
        _client = null;
        if (wasInitialized) ConnectionChanged?.Invoke(false);
    }
}
