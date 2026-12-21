using System.Windows.Controls;

namespace Noru.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private void OnPreviewIntro(object sender, System.Windows.RoutedEventArgs e) => (System.Windows.Window.GetWindow(this) as MainWindow)?.PlayIntro();
}
