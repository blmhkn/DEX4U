using System.Windows;
using System.Windows.Controls;

namespace DEXForAndroid.Views;

public partial class DashboardView : UserControl
{
    public DashboardView() => InitializeComponent();

    private void OnHowItWorksClick(object sender, RoutedEventArgs e)
    {
        var dlg = new HowItWorksDialog
        {
            Owner = Window.GetWindow(this)
        };
        dlg.ShowDialog();
    }
}
