using CommunicateSimul.Common.Protocol;

namespace CommunicateSimul.Common.Logging;

/// <summary>로그 종류. MFC 의 enum 처럼 정해진 값만 쓸 수 있음.</summary>
public enum LogKind
{
    Sys,    // [SYS]  상태 (서버 시작, 연결, 해제 등)
    Data,   // [DATA] 보내는/받는 메시지 (HELLO, DETECTION)
    Ack,    // [ACK]  응답 (HELLO_ACK, DETECTION_ACK)
    Err,    // [ERR]  오류
}

/// <summary>메시지 방향. DATA / ACK 에만 붙음.</summary>
public enum LogDirection
{
    None,
    Send,      // -->
    Receive,   // <--
}

/// <summary>
/// 두 앱이 같이 쓰는 로그 문장 생성 함수.
/// 예) [2026.12.09 22:45:03.123] [DATA] --> 사람, (빨강), seq 3
///
/// MFC 로 치면 공용 DLL 에 CString FormatLog(LOG_KIND kind, ...) 하나를 두고
/// 내부에서 CString::Format 으로 문자열을 만드는 것과 같음.
/// </summary>
public static class LogFormatter
{
    public const string TimeFormat = "yyyy.MM.dd HH:mm:ss.fff";

    /// <summary>로그 한 줄을 만드는 단 하나의 함수.</summary>
    public static string Format(LogKind kind, string text, LogDirection direction = LogDirection.None)
    {
        string tag = kind switch
        {
            LogKind.Sys => "[SYS]",
            LogKind.Data => "[DATA]",
            LogKind.Ack => "[ACK]",
            _ => "[ERR]",
        };

        // 방향은 DATA, ACK 에만
        string arrow = kind is LogKind.Data or LogKind.Ack
            ? direction switch
            {
                LogDirection.Send => "--> ",
                LogDirection.Receive => "<-- ",
                _ => "",
            }
            : "";

        return $"[{DateTime.Now.ToString(TimeFormat)}] {tag} {arrow}{text}";
    }

    /// <summary>프로토콜 메시지용 편의 함수. 종류(DATA/ACK)는 메시지 type 으로 정해짐.</summary>
    public static string Format(ProtocolMessage msg, LogDirection direction)
    {
        LogKind kind = msg.Type is ProtocolMessage.HelloAck or ProtocolMessage.DetectionAck
            ? LogKind.Ack
            : LogKind.Data;
        return Format(kind, msg.ToDisplayText(), direction);
    }
}
