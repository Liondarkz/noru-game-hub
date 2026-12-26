using System.Windows;
using Microsoft.Extensions.Logging;
using Noru.BigPicture;
using Noru.BigPicture.Input;
using Noru.BigPicture.ViewModels;
using Noru.Core.Abstractions;
using Noru.Settings;

namespace Noru.App.Services;

/// <summary>Opens/closes the Big Picture window (one at a time) and persists its controller settings.</summary>
public sealed class BigPictureLauncher(IBigPictureHost host, GamepadService gamepad, ISettingsService settings, ILogger<BigPictureLauncher> logger)
{
    private BigPictureWindow? _window;

    public bool IsOpen => _window is not null;

    /// <summary>Loads the saved buttons and starts reading the controller.</summary>
    public async Task<BigPictureSettings> StartControllerAsync()
    {
        var cfg = await settings.GetAsync<BigPictureSettings>(SettingKeys.BigPicture);
        gamepad.Interpreter.Layout = new ControllerLayout(cfg.Mapping);
        gamepad.Interpreter.Deadzone = cfg.Deadzone;
        gamepad.Start();
        return cfg;
    }

    public void ReturnIfOpen() => _window?.BringToFront();

    public async Task OpenAsync()
    {
        if (_window is not null)
        {
            _window.BringToFront();
            return;
        }
        var cfg = await StartControllerAsync();

        var vm = new BigPictureViewModel(host);
        vm.SetLayout(gamepad.Interpreter.Layout, cfg.OpenOnStartup);
        vm.LayoutChanged += async (_, _) =>
        {
            gamepad.Interpreter.Layout = vm.Layout;
            var current = await settings.GetAsync<BigPictureSettings>(SettingKeys.BigPicture);
            current.Mapping = vm.Layout.ToSettings();
            current.OpenOnStartup = vm.OpenOnStartup;
            await settings.SetAsync(SettingKeys.BigPicture, current);
        };
        EventHandler sessions = (_, _) => Application.Current?.Dispatcher.BeginInvoke(vm.OnSessionsChanged);
        host.SessionsChanged += sessions;

        _window = new BigPictureWindow(vm, gamepad);
        _window.Closed += (_, _) =>
        {
            host.SessionsChanged -= sessions;
            _window = null;
            logger.LogInformation("Big Picture closed");
            var main = Application.Current?.MainWindow;
            if (main is not null)
            {
                main.Show();
                if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
                main.Activate();
            }
        };
        _window.Show();
        _window.Activate();
        logger.LogInformation("Big Picture opened ({Pads} controller(s))", gamepad.ConnectedCount);
        try
        {
            await vm.LoadAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or System.IO.IOException)
        {
            // Never take NORU down because the library could not be read: the window stays usable (menu, exit).
            logger.LogError(ex, "Big Picture could not load the library");
            vm.Toast = "Não foi possível carregar a biblioteca. Detalhes no log.";
        }
    }
}

/// <summary>"--bigpicture" (Sunshine's "NORU" app, shortcuts) opens NORU straight into Big Picture.</summary>
public static class BigPictureArgs
{
    public const string Flag = "--bigpicture";

    public static bool Requested(IReadOnlyList<string> args) => args.Any(a => string.Equals(a, Flag, StringComparison.OrdinalIgnoreCase));
}
