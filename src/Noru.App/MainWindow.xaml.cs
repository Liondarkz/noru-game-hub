using System.Windows;
using System.Windows.Controls;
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
