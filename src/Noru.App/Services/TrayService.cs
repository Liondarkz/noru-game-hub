using System.Windows;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Settings;
using Forms = System.Windows.Forms;

namespace Noru.App.Services;

/// <summary>NORU's icon next to the clock. It exists only while one of the two options is on.</summary>
public sealed class TrayService(ISettingsService settings, IServiceProvider services, ILogger<TrayService> logger) : IDisposable
{
    private Forms.NotifyIcon? _icon;
    private bool _explained;

    public bool KeepOnClose { get; private set; }
    public bool MinimizeToTray { get; private set; }

    public async Task ApplyAsync()
    {
        var cfg = await settings.GetAsync<TraySettings>(SettingKeys.Tray);
        KeepOnClose = cfg.KeepOnClose;
        MinimizeToTray = cfg.MinimizeToTray;
        if (KeepOnClose || MinimizeToTray) Create();
        else Remove();
    }

    /// <summary>Hides the window; the icon brings it back. The first time in each run, Windows shows where NORU went.</summary>
    public void Hide(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        Create();
        window.Hide();
        logger.LogInformation("Main window hidden to the tray");
        if (_explained) return;
        _explained = true;
        _icon!.ShowBalloonTip(4000, "O NORU continua aberto", "Clique no ícone para voltar. Para fechar, use o botão direito e escolha Sair.", Forms.ToolTipIcon.None);
    }

    private void Create()
    {
        if (_icon is not null) return;
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir o NORU", null, (_, _) => (Application.Current?.MainWindow as MainWindow)?.Restore());
        menu.Items.Add("Big Picture (TV)", null, async (_, _) =>
        {
            try { await ((BigPictureLauncher)services.GetService(typeof(BigPictureLauncher))!).OpenAsync(); }
            catch (Exception ex) { logger.LogError(ex, "Big Picture could not be opened from the tray"); }
        });
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Sair", null, (_, _) => App.Quit());
        _icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "NORU GAME HUB",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) (Application.Current?.MainWindow as MainWindow)?.Restore();
        };
    }

    /// <summary>Must run on the UI thread, before the process ends, or Windows leaves a dead icon behind.</summary>
    public void Remove()
    {
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Icon?.Dispose();
        _icon.Dispose();
        _icon = null;
    }

    public void Dispose() { /* Remove() already ran on the UI thread (App.OnExit) */ }
}
