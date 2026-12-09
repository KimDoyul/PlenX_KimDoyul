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

    // ---- 메시지 생성 함수 ----
    // 메시지는 이 함수들로만 만듦. MFC 로 치면 매번 memset 후 패킷 헤더를 채우던 코드를
    // MakeHelloPacket / MakeAckPacket 같은 static 함수로 모아둔 것.

    /// <summary>인사 (앱 → Virtual Input).</summary>
    public static ProtocolMessage CreateHello(int seq) =>
        new() { Type = Hello, Seq = seq };

    /// <summary>객체 정보 (Virtual Input → 앱). 이름은 objectId 로 객체 표에서 채움.</summary>
    public static ProtocolMessage CreateDetection(int seq, int objectId, int colorId) =>
        new()
        {
            Type = Detection,
            Seq = seq,
            ObjectId = objectId,
            Name = ObjectCatalog.Objects.TryGetValue(objectId, out var name)
                ? name
                : throw new ArgumentException($"알 수 없는 객체 ID: {objectId}"),
            ColorId = colorId,
        };

    /// <summary>
    /// 받은 메시지에 대한 응답. 응답 종류와 "같은 seq" 규칙을 여기서만 정함.
    /// HELLO → HELLO_ACK, DETECTION → DETECTION_ACK
    /// </summary>
    public static ProtocolMessage CreateAck(ProtocolMessage received) => received.Type switch
    {
        Hello => new() { Type = HelloAck, Seq = received.Seq },
        Detection => new() { Type = DetectionAck, Seq = received.Seq },
        _ => throw new ArgumentException($"응답이 없는 메시지: {received.Type}"),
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
