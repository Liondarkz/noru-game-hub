using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Noru.App.ViewModels;
using Noru.App.Views;
using Noru.BigPicture.Input;

namespace Noru.App.Services;

/// <summary>The controller in NORU's normal window and in its question boxes. It acts only while one of them is in front.</summary>
public sealed class PadShellService(GamepadService gamepad, ShellViewModel shell)
{
    private MainWindow? _main;
    private PadNavigator? _navigator;
    private (MessageDialog Window, PadNavigator Navigator)? _dialog;
    private Point _mouse;

    public void Attach(MainWindow main)
    {
        _main = main;
        _navigator = new PadNavigator(main, RingBrush(), main.Sidebar);
        main.PreviewMouseMove += (_, e) =>
        {
            var at = e.GetPosition(main);
            if ((at - _mouse).Length > 3) _navigator.Hide(); // layout changes raise this event too, without movement
            _mouse = at;
        };
        main.PreviewKeyDown += (_, _) => _navigator.Hide();
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.CurrentPage)) _ = OnPageChangedAsync();
        };
        // A question asked with the pad shows its cursor at once.
        EventManager.RegisterClassHandler(typeof(MessageDialog), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
        {
            if (_navigator.Active) ShowIn((MessageDialog)sender);
        }));
        gamepad.ActionRaised += (_, action) =>
        {
            // Decided now, not on the UI thread: the press that closes the quick menu must not also act here.
            if (action == PadAction.QuickMenu || gamepad.MenuOpen || gamepad.MouseMode) return;
            main.Dispatcher.BeginInvoke(() => Perform(action));
        };
    }

    /// <summary>White, not the accent: it has to stand out on the accent-coloured buttons too.</summary>
    private static Brush RingBrush() => (Brush)Application.Current.FindResource("TextPrimaryBrush");

    private void Perform(PadAction action)
    {
        if (Application.Current?.Windows.OfType<MessageDialog>().FirstOrDefault(w => w.IsActive) is { } dialog) PerformInDialog(dialog, action);
        else if (_main is { IsActive: true, IsIntroVisible: false }) PerformInMain(action);
    }

    private void PerformInDialog(MessageDialog dialog, PadAction action)
    {
        if (_dialog?.Window != dialog)
        {
            ShowIn(dialog);
            if (action == PadAction.Confirm) return; // the press only shows which answer is selected
        }
        var navigator = _dialog!.Value.Navigator;
        if (action == PadAction.Back) dialog.Close();
        else if (action == PadAction.Confirm) navigator.Activate();
        else if (IsDirection(action)) navigator.Move(action);
    }

    private void ShowIn(MessageDialog dialog)
    {
        _dialog = (dialog, new PadNavigator(dialog, RingBrush()));
        _dialog.Value.Navigator.Start(e => e is Button { IsDefault: true }); // the safe answer
    }

    private static bool IsDirection(PadAction a) => a is PadAction.Up or PadAction.Down or PadAction.Left or PadAction.Right;

    private void PerformInMain(PadAction action)
    {
        var n = _navigator!;
        var wasActive = n.Active;
        switch (action)
        {
            case PadAction.Confirm: Confirm(n); break;
            case PadAction.Back:
                if (n.Cancel()) break;
                if (shell.InSubPage) shell.GoBack();
                else n.ToSidebar();
                break;
            case PadAction.PrevSection: Section(-1); break;
            case PadAction.NextSection: Section(1); break;
            case PadAction.Menu: shell.OpenBigPictureCommand.Execute(null); return;
            case PadAction.Details when n is { Active: true, Current.DataContext: GameTileViewModel game }: shell.ShowGame(game.Id); break;
            default:
                if (IsDirection(action)) n.Move(action);
                else return;
                break;
        }
        if (!wasActive) _main!.ShowPadHint(Hint());
    }

    private void Confirm(PadNavigator n)
    {
        // The page that is already open: go into it (or back to it from a game's page).
        if (n is { Active: true, Current: RadioButton { IsChecked: true, Tag: NavItem } })
        {
            if (shell.InSubPage) shell.GoBack();
            else n.Move(PadAction.Right);
            return;
        }
        if (n.Activate() && n.Current is TextBoxBase or PasswordBox)
            _main!.ShowPadHint("Digite com um teclado. No Moonlight TV: LB + RB + Exibir + Menu abre o menu dele, com um teclado na tela.");
    }

    private void Section(int step)
    {
        var at = shell.SelectedItem is { } item ? shell.NavItems.IndexOf(item) : 0;
        _main!.CheckNavItem(shell.NavItems[(at + step + shell.NavItems.Count) % shell.NavItems.Count]);
    }

    private async Task OnPageChangedAsync()
    {
        var n = _navigator!;
        n.Forget();
        if (!n.Active) return;
        var page = shell.CurrentPage;
        for (var i = 0; i < 40 && page is { IsLoading: true }; i++) await Task.Delay(75);
        await _main!.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle); // drawn
        if (!ReferenceEquals(page, shell.CurrentPage) || !n.Active || n.Current is not null) return;
        n.Start(e => e is ListBoxItem || AutomationProperties.GetAutomationId(e) is "home-play" or "game-play");
    }

    private string Hint()
    {
        var l = gamepad.Interpreter.Layout;
        string B(PadAction a) => ControllerLayout.ButtonLabel(l[a]);
        return $"{B(PadAction.Confirm)}: escolher   ·   {B(PadAction.Back)}: voltar   ·   {B(PadAction.Details)}: detalhes do jogo   ·   " +
               $"{B(PadAction.PrevSection)}/{B(PadAction.NextSection)}: seções   ·   {B(PadAction.Menu)}: Big Picture";
    }
}
