using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Noru.BigPicture.Input;
using Noru.BigPicture.ViewModels;

namespace Noru.BigPicture;

/// <summary>Full-screen TV interface driven by focus: D-pad/stick/arrows move WPF focus, Confirm/Enter clicks the
/// focused element; everything else goes to the view model. Gamepad input is ignored while another window
/// (the game) is in front, except the View+Menu chord that brings Big Picture back.</summary>
public partial class BigPictureWindow : Window
{
    private readonly BigPictureViewModel _vm;
    private readonly GamepadService _gamepad;
    private readonly DispatcherTimer _timer;
    private IInputElement? _lastTile;
    private int _toastTicks;
    private readonly DispatcherTimer _backdropDelay = new() { Interval = TimeSpan.FromMilliseconds(260) };
    private string? _backdropPath;
    private bool _backdropOnB;

    public BigPictureWindow(BigPictureViewModel vm, GamepadService gamepad)
    {
        InitializeComponent();
        _vm = vm;
        _gamepad = gamepad;
        DataContext = vm;

        vm.FocusRequested += (_, target) => Dispatcher.BeginInvoke(() => FocusTo(target), DispatcherPriority.Loaded);
        vm.ExitRequested += (_, _) => Close();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BigPictureViewModel.Toast)) _toastTicks = 0;
            if (e.PropertyName == nameof(BigPictureViewModel.Detail) && vm.Detail is not null && AmbientBackground.MotionAllowed)
                DetailLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        };
        _backdropDelay.Tick += async (_, _) => await ShowBackdropAsync();
        gamepad.ActionRaised += OnPadAction;
        gamepad.ButtonPressed += OnPadButton;
        gamepad.ConnectionChanged += (_, n) => Dispatcher.BeginInvoke(() => _vm.SetControllers(n));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            _vm.Tick();
            if (_vm.Toast is not null && ++_toastTicks >= 4) _vm.Toast = null;
        };
        _timer.Start();

        PreviewKeyDown += OnKey;
        AddHandler(GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnFocus), true);
        Loaded += (_, _) =>
        {
            _vm.SetControllers(_gamepad.ConnectedCount);
            FocusTo(FocusTarget.FirstItem);
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _backdropDelay.Stop();
            gamepad.ActionRaised -= OnPadAction;
            gamepad.ButtonPressed -= OnPadButton;
        };
    }

    // ---------------- Input ----------------

    private void OnPadAction(object? sender, PadAction action) => Dispatcher.BeginInvoke(() =>
    {
        if (action == PadAction.ReturnToBigPicture) { BringToFront(); return; }
        if (!IsActive) return; // a game or another window is in front: the pad belongs to it
        Perform(action);
    });

    private void OnPadButton(object? sender, GamepadButton pressed) => Dispatcher.BeginInvoke(() =>
    {
        if (IsActive && _vm.IsCapturing) _vm.OnButtonForCapture(pressed);
    });

    private void OnKey(object sender, KeyEventArgs e)
    {
        var action = e.Key switch
        {
            Key.Up => PadAction.Up,
            Key.Down => PadAction.Down,
            Key.Left => PadAction.Left,
            Key.Right => PadAction.Right,
            Key.Enter or Key.Space => PadAction.Confirm,
            Key.Escape or Key.Back => PadAction.Back,
            Key.F => PadAction.Favorite,
            Key.I => PadAction.Details,
            Key.M or Key.Apps => PadAction.Menu,
            Key.V => PadAction.View,
            Key.PageUp or Key.Q => PadAction.PrevSection,
            Key.PageDown or Key.E => PadAction.NextSection,
            _ => PadAction.None,
        };
        if (action == PadAction.None) return;
        if (_vm.IsCapturing && action == PadAction.Back) { _vm.OnButtonForCapture(GamepadButton.None); }
        e.Handled = true;
        Perform(action);
    }

    /// <summary>One navigation action (from the pad or the keyboard).</summary>
    public void Perform(PadAction action)
    {
        switch (action)
        {
            case PadAction.Up: Move(FocusNavigationDirection.Up); break;
            case PadAction.Down: Move(FocusNavigationDirection.Down); break;
            case PadAction.Left: Move(FocusNavigationDirection.Left); break;
            case PadAction.Right: Move(FocusNavigationDirection.Right); break;
            case PadAction.Confirm: InvokeFocused(); break;
            case PadAction.Favorite:
                if (FocusedItem() is not null || _vm.Detail is not null) _ = _vm.ToggleFavoriteAsync(FocusedItem());
                break;
            case PadAction.Details:
                if (FocusedItem() is { } item) _vm.OpenGameCommand.Execute(item);
                break;
            default:
                _vm.Handle(action);
                break;
        }
    }

    private void Move(FocusNavigationDirection direction)
    {
        if (Keyboard.FocusedElement is UIElement el && IsInActiveLayer(el))
        {
            el.MoveFocus(new TraversalRequest(direction));
            // Never let focus escape to a hidden layer (e.g. from the game page back to the grid behind it).
            if (Keyboard.FocusedElement is UIElement now && !IsInActiveLayer(now)) el.Focus();
        }
        else FocusTo(FocusTarget.FirstItem);
    }

    private static void InvokeFocused()
    {
        if (Keyboard.FocusedElement is not ButtonBase button) return;
        if (button.Command is { } cmd)
        {
            if (cmd.CanExecute(button.CommandParameter)) cmd.Execute(button.CommandParameter);
        }
        else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
    }

    private static BpGameItem? FocusedItem() => (Keyboard.FocusedElement as FrameworkElement)?.DataContext as BpGameItem;

    private void OnFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (e.NewFocus is not FrameworkElement fe) return;
        if (fe.DataContext is BpGameItem && _vm.Detail is null) _lastTile = fe;
        if (fe.DataContext is BpGameItem game && AmbientBackground.ShowDecoration)
        {
            _wantedBackdrop = game.BackgroundPath;
            _backdropDelay.Stop(); // only where the focus rests: crossing a row does not load every game
            _backdropDelay.Start();
        }
        // Keep the focused element visible with some room around it (carousels and grid scroll with focus).
        fe.BringIntoView(new Rect(-60, -80, fe.ActualWidth + 120, fe.ActualHeight + 160));
    }

    // ---------------- Backdrop ----------------

    private string? _wantedBackdrop;

    private async Task ShowBackdropAsync()
    {
        _backdropDelay.Stop();
        var path = _wantedBackdrop;
        if (path == _backdropPath) return;
        var image = path is null ? null : await Task.Run(() => new ImageConverter().Convert(path, typeof(ImageSource), "1280", System.Globalization.CultureInfo.InvariantCulture) as BitmapSource);
        if (path != _wantedBackdrop) return; // the focus moved on while the file was read
        _backdropPath = path;
        var (next, previous) = _backdropOnB ? (BackdropA, BackdropB) : (BackdropB, BackdropA);
        _backdropOnB = !_backdropOnB;
        next.Source = image;
        var duration = TimeSpan.FromMilliseconds(AmbientBackground.MotionAllowed ? 600 : 0);
        next.BeginAnimation(OpacityProperty, new DoubleAnimation(image is null ? 0 : 0.30, duration));
        previous.BeginAnimation(OpacityProperty, new DoubleAnimation(0, duration));
    }

    // ---------------- Focus targets ----------------

    private UIElement ActiveLayer => _vm.IsMenuOpen ? MenuPanel : _vm.Detail is not null ? DetailButtons
        : _vm.IsSettings ? SettingsPanel : _vm.IsGrid ? GridPanel : HomePanel;

    private bool IsInActiveLayer(UIElement el)
    {
        if (_vm.IsMenuOpen) return IsDescendant(MenuPanel, el);
        if (_vm.Detail is not null) return IsDescendant(DetailLayer, el);
        return IsDescendant(MainLayer, el);
    }

    private static bool IsDescendant(DependencyObject root, DependencyObject el)
    {
        for (var d = el; d is not null; d = VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
            if (ReferenceEquals(d, root)) return true;
        return false;
    }

    private void FocusTo(FocusTarget target)
    {
        switch (target)
        {
            case FocusTarget.DetailPrimary: PlayButton.Focus(); return;
            case FocusTarget.Menu: MenuFirst.Focus(); return;
            case FocusTarget.Restore when _lastTile is UIElement tile && tile.IsVisible && IsInActiveLayer(tile): tile.Focus(); return;
        }
        UpdateLayout();
        var first = FirstFocusable(ActiveLayer);
        if (first is not null) first.Focus();
        else (SectionTabs.ItemContainerGenerator.ContainerFromIndex((int)_vm.Section) as UIElement)?.Focus();
    }

    private static UIElement? FirstFocusable(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is ButtonBase { IsVisible: true, IsEnabled: true } b) return b;
            if (FirstFocusable(child) is { } found) return found;
        }
        return null;
    }

    // ---------------- Window ----------------

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    private static partial void keybd_event(byte vk, byte scan, uint flags, nuint extra);

    /// <summary>Brings Big Picture over the game (the game keeps running).</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        // Windows only lets the foreground app hand over focus; a synthetic Alt press is the documented-by-practice way
        // for a background app reacting to user input (here: the controller chord) to be allowed to come forward.
        keybd_event(0x12, 0, 0, 0);
        keybd_event(0x12, 0, 2, 0);
        SetForegroundWindow(hwnd);
        Activate();
        _vm.RefreshRunning();
        Dispatcher.BeginInvoke(() => FocusTo(FocusTarget.Restore), DispatcherPriority.Loaded);
    }
}
