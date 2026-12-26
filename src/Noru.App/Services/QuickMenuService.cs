using System.Windows;
using Microsoft.Extensions.Logging;
using Noru.BigPicture.Input;
using Noru.BigPicture.QuickMenu;
using Noru.Core.Abstractions;
using Noru.Settings;

namespace Noru.App.Services;

/// <summary>Opens the quick menu when View + Menu are held, whatever is on the screen. With the option off, the shortcut
/// only brings Big Picture back, as before.</summary>
public sealed class QuickMenuService(GamepadService gamepad, BigPictureLauncher bigPicture, ISettingsService settings, IWindowControl windows, ILogger<QuickMenuService> logger)
{
    private QuickMenuWindow? _window;
    private QuickMenuViewModel? _vm;
    private bool _started;
    private bool _enabled;

    public async Task ApplyAsync()
    {
        _enabled = (await settings.GetAsync<BigPictureSettings>(SettingKeys.BigPicture)).QuickMenu;
        if (!_enabled) gamepad.MouseMode = false; // its switch lives in the menu
        if (!_started)
        {
            _started = true;
            gamepad.ActionRaised += OnAction;
        }
        await bigPicture.StartControllerAsync(); // the normal window listens to it too
    }

    private void OnAction(object? sender, PadAction action)
    {
        if (action != PadAction.QuickMenu && !gamepad.MenuOpen) return;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (action == PadAction.QuickMenu)
            {
                if (gamepad.MenuOpen) _window!.Perform(PadAction.Back);
                else if (_enabled) Open();
                else bigPicture.ReturnIfOpen();
            }
            else if (gamepad.MenuOpen) _window!.Perform(action);
        });
    }

    private void Open()
    {
        if (_window is null)
        {
            _vm = new QuickMenuViewModel(windows, gamepad, bigPicture.OpenAsync);
            _vm.Dismissed += (_, _) => Hide();
            _window = new QuickMenuWindow(_vm);
            // Something else came to the front (a "save?" question, the window that was chosen): get out of its way.
            _window.Deactivated += (_, _) => Hide();
            _window.Closing += (_, e) =>
            {
                if (Application.Current?.Dispatcher.HasShutdownStarted != false) return;
                e.Cancel = true; // Alt+F4 only hides it
                Hide();
            };
        }
        _vm!.Open();
        gamepad.MenuOpen = true;
        _window.Present();
        logger.LogInformation("Quick menu opened with the controller");
    }

    private void Hide()
    {
        if (!gamepad.MenuOpen) return;
        gamepad.MenuOpen = false;
        _vm!.Left();
        _window!.Hide();
    }
}
