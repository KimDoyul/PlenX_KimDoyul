using System.Net;

namespace CommunicateSimul.Common.Net;

/// <summary>
/// 두 앱이 같이 쓰는 포트 설정/검사.
/// MFC 로 치면 각 대화상자의 DoDataExchange 에 따로 있던 DDV_MinMaxInt(pDX, m_nPort, 1, 65535) 를
/// 공용 함수 하나로 묶은 것.
/// </summary>
public static class PortValidator
{
    /// <summary>기본 포트 (docs/PROTOCOL.md).</summary>
    public const int DefaultPort = 3000;

    /// <summary>숫자이고 1~65535 범위면 true.</summary>
    public static bool TryParse(string? text, out int port) =>
        int.TryParse(text?.Trim(), out port) &&
        port >= 1 && port <= IPEndPoint.MaxPort;   // 0 은 "아무 포트"라는 뜻이라 입력값으로는 제외
}
