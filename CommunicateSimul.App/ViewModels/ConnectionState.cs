namespace CommunicateSimul.App.ViewModels;

/// <summary>연결 상태 인디케이터 값. (회색 / 노랑 / 초록 / 빨강)</summary>
public enum ConnectionState
{
    Disconnected,   // 연결 안 됨
    Connecting,     // 연결 중 (접속 + 인사 응답 대기)
    Connected,      // 연결됨 (HELLO_ACK 수신 완료)
    Error,          // 오류 (연결 실패, 인사 응답 없음, 서버가 끊음)
}
