using System.ComponentModel;
using System.Windows;
using VirtualInput.App.ViewModels;

namespace VirtualInput.App.Views;

// 코드 비하인드는 창 닫힘 처리만 함. 버튼 처리 로직은 모두 MainViewModel 에 있음
// (MFC 처럼 대화상자 클래스에 OnBnClicked 를 모아두지 않음).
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
