using System.Text.Json;
using System.Text.Json.Serialization;

namespace CommunicateSimul.Common.Protocol;

/// <summary>
/// docs/PROTOCOL.md 의 메시지 한 줄(JSON)에 해당하는 클래스.
/// MFC에서 #pragma pack 구조체를 memcpy 하던 것과 달리, 필드 이름으로 직렬화되므로
/// 정렬/엔디언/구조체 크기를 신경 쓸 필요가 없음.
/// </summary>
public sealed class ProtocolMessage
{
    public const string Hello = "HELLO";
    public const string HelloAck = "HELLO_ACK";
    public const string Detection = "DETECTION";
    public const string DetectionAck = "DETECTION_ACK";

    public string Type { get; set; } = "";
    public int Seq { get; set; }

    // DETECTION 에만 들어가는 필드. 값이 없으면(null) JSON에서 아예 빠짐.
    public int? ObjectId { get; set; }
    public string? Name { get; set; }
    public int? ColorId { get; set; }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,          // Seq -> "seq"
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // "사람"을 사... 대신 그대로 출력
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>
    /// 로그용으로 사람이 읽기 쉬운 문장. 예) DETECTION → "사람, (빨강), seq 3", DETECTION_ACK → "수신 응답, seq 3"
    /// </summary>
    public string ToDisplayText() => Type switch
    {
        Detection => $"{Name ?? ObjectCatalog.Objects.GetValueOrDefault(ObjectId ?? 0, $"객체 {ObjectId}")}, " +
                     $"({ObjectCatalog.Colors.GetValueOrDefault(ColorId ?? 0, $"색상 {ColorId}")}), seq {Seq}",
        DetectionAck => $"수신 응답, seq {Seq}",
        Hello => $"인사, seq {Seq}",
        HelloAck => $"인사 응답, seq {Seq}",
        _ => $"{Type}, seq {Seq}",
    };

    /// <summary>잘못된 JSON이면 JsonException 을 던짐 (호출하는 쪽에서 예외 처리 후 로그).</summary>
    public static ProtocolMessage Parse(string line) =>
        JsonSerializer.Deserialize<ProtocolMessage>(line, Options)
        ?? throw new JsonException("빈 메시지");
}
