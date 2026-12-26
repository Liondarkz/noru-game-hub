using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Noru.BigPicture.Input;

namespace Noru.BigPicture.QuickMenu;

/// <summary>Draws the quick menu over whatever is on the main screen. It is driven by the pad even if Windows refuses it the focus.</summary>
public partial class QuickMenuWindow : Window
{
    private readonly QuickMenuViewModel _vm;

    public QuickMenuWindow(QuickMenuViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = vm;
        PreviewKeyDown += OnKey;
    }

    /// <summary>Shows the menu and takes the focus, so the game underneath stops reacting to the pad when it supports that.</summary>
    public void Present()
    {
        (Left, Top, Width, Height) = (0, 0, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
        Show();
        WindowControl.TakeForeground(new WindowInteropHelper(this).Handle);
        Activate();
        KeepSelectionVisible();
    }

    public void Perform(PadAction action)
    {
        _vm.Handle(action);
        KeepSelectionVisible();
    }

    private void KeepSelectionVisible() => Dispatcher.BeginInvoke(() =>
    {
        if (_vm.Items.FirstOrDefault(i => i.IsSelected) is { } item)
            (List.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement)?.BringIntoView();
    }, DispatcherPriority.Loaded);

    private void OnItemClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not QuickMenuItem item) return;
        _vm.Select(item);
        Perform(PadAction.Confirm);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        var action = e.Key switch
        {
            Key.Up => PadAction.Up,
            Key.Down => PadAction.Down,
            Key.Enter or Key.Space => PadAction.Confirm,
            Key.Escape or Key.Back => PadAction.Back,
            _ => PadAction.None,
        };
        if (action == PadAction.None) return;
        e.Handled = true;
        Perform(action);
    }
}
