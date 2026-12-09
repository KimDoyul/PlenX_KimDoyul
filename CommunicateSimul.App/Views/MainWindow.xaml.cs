using System.ComponentModel;
using System.Windows;
using CommunicateSimul.App.ViewModels;

namespace CommunicateSimul.App.Views;

// 코드 비하인드는 창 닫힘 처리만 함. 버튼 처리 로직은 모두 MainViewModel 에 있음.
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    // MFC OnClose / OnDestroy 에서 소켓을 닫던 것과 같음.
    protected override void OnClosing(CancelEventArgs e)
    {
        (DataContext as MainViewModel)?.Shutdown();
        base.OnClosing(e);
    }
}
