using CommunicateSimul.Common.Mvvm;

namespace CommunicateSimul.App.ViewModels;

/// <summary>
/// 통계표 한 행 (객체 ID별 한 행).
/// MFC CListCtrl 이라면 SetItemText(nItem, nCol, ...) 로 칸마다 직접 써야 하지만,
/// 여기서는 속성 값만 바꾸면 PropertyChanged 로 해당 칸이 자동 갱신됨.
/// </summary>
public sealed class DetectionStatRow : ViewModelBase
{
    public const string NoColor = "-";

    private string _color = NoColor;
    private int _detectCount;

    public DetectionStatRow(int id, string name)
    {
        Id = id;
        Name = name;
    }

    public int Id { get; }
    public string Name { get; }

    /// <summary>가장 최근에 받은 색상.</summary>
    public string Color
    {
        get => _color;
        set => SetProperty(ref _color, value);
    }

    public int DetectCount
    {
        get => _detectCount;
        set => SetProperty(ref _detectCount, value);
    }
}
