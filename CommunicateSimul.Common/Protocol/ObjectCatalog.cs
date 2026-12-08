namespace CommunicateSimul.Common.Protocol;

/// <summary>docs/PROTOCOL.md 의 객체 ID / 색상 ID 표.</summary>
public static class ObjectCatalog
{
    public static readonly IReadOnlyDictionary<int, string> Objects = new Dictionary<int, string>
    {
        [101] = "사람",
        [102] = "개",
        [103] = "공",
        [104] = "자동차",
    };

    public static readonly IReadOnlyDictionary<int, string> Colors = new Dictionary<int, string>
    {
        [201] = "빨강",
        [202] = "주황",
        [203] = "노랑",
        [204] = "초록",
        [205] = "파랑",
        [206] = "검정",
        [207] = "흰색",
    };

    public static int RandomColorId() => Colors.Keys.ElementAt(Random.Shared.Next(Colors.Count));
}
