using System.Windows;

namespace Noru.App.Views;

/// <summary>NORU's own question box: Windows' one cannot be answered with the controller. "Não" is the default and what Esc or B mean.</summary>
public partial class MessageDialog : Window
{
    private MessageDialog(string title, string message, bool question)
    {
        InitializeComponent();
        Title = title;
        Heading.Text = title;
        Body.Text = message;
        if (!question)
        {
            Yes.Visibility = Visibility.Collapsed;
            No.Content = "OK";
        }
        if (Application.Current.MainWindow is { IsVisible: true } main) Owner = main;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Loaded += (_, _) => No.Focus();
    }

    public static bool Ask(string title, string message) => new MessageDialog(title, message, true).ShowDialog() == true;

    public static void Tell(string title, string message) => new MessageDialog(title, message, false).ShowDialog();

    private void OnYes(object sender, RoutedEventArgs e) => DialogResult = true;
}
