using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Noru.App.ViewModels;
using Noru.Core.Abstractions;
using Noru.Settings;

namespace Noru.App;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;
    private readonly ISettingsService _settings;
    private readonly Services.TrayService _tray;
    private WindowState _shownState = WindowState.Normal;

    public MainWindow(ShellViewModel shell, ISettingsService settings, Services.TrayService tray)
    {
        InitializeComponent();
        _shell = shell;
        _settings = settings;
        _tray = tray;
        StateChanged += OnStateChanged;
        DataContext = shell;
        Closing += OnClosing;
        shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.CurrentPage)) Motion.EnterPage(PageHost);
        };
    }

    // ---------------- Controller ----------------

    private DispatcherTimer? _hintTimer;

    public FrameworkElement Sidebar => SidebarPanel;
    public bool IsIntroVisible => Intro.IsVisible;

    public void ShowPadHint(string text)
    {
        if (_hintTimer is null)
        {
            _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            _hintTimer.Tick += (_, _) => { _hintTimer.Stop(); PadHint.Visibility = Visibility.Collapsed; };
        }
        PadHintText.Text = text;
        PadHint.Visibility = Visibility.Visible;
        _hintTimer.Stop();
        _hintTimer.Start();
    }

    /// <summary>Same as clicking that item in the sidebar.</summary>
    public void CheckNavItem(NavItem item)
    {
        if (NavList.ItemContainerGenerator.ContainerFromItem(item) is ContentPresenter { } row && VisualTreeHelper.GetChildrenCount(row) > 0
            && VisualTreeHelper.GetChild(row, 0) is RadioButton button) button.IsChecked = true;
    }

    public async Task InitializeAsync()
    {
        var w = await _settings.GetAsync<WindowSettings>(SettingKeys.Window);
        Width = Math.Max(MinWidth, w.Width);
        Height = Math.Max(MinHeight, w.Height);
        if (w.Maximized) WindowState = WindowState.Maximized;
        _shell.NavigateTo("home");
        await _tray.ApplyAsync();
    }

    /// <summary>Back from the tray or from the taskbar, in the size it had.</summary>
    public void Restore()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = _shownState;
        Activate();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized) _shownState = WindowState;
        else if (_tray.MinimizeToTray) _tray.Hide(this);
    }

    /// <summary>Covers the window with the opening before the first frame; <see cref="PlayIntro"/> runs it.</summary>
    public void PrepareIntro() => Intro.Cover();

    public void PlayIntro() => Intro.Play();

    private void OnNavItemChecked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: NavItem item } && !ReferenceEquals(item, _shell.SelectedItem)) _shell.SelectedItem = item;
    }

    private void OnNavItemLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton { Tag: NavItem item } rb) rb.IsChecked = ReferenceEquals(item, _shell.SelectedItem);
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Closing NORU never terminates running games (spec §9). Only persist window geometry.
        var maximized = WindowState == WindowState.Maximized || (WindowState == WindowState.Minimized && _shownState == WindowState.Maximized);
        var bounds = WindowState != WindowState.Normal ? RestoreBounds : new Rect(Left, Top, Width, Height);
        try
        {
            var settings = new WindowSettings { Width = bounds.Width, Height = bounds.Height, Maximized = maximized };
            // Synchronous (bounded) so it completes before the host shuts down.
            Task.Run(() => _settings.SetAsync(SettingKeys.Window, settings)).Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception ex)
        {
            Serilog.Log.Warning(ex, "Could not persist window settings");
        }
        if (_tray.KeepOnClose && !App.Quitting)
        {
            e.Cancel = true;
            _tray.Hide(this);
        }
    }
}
