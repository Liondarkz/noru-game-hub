using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Database.Queries;
using Noru.GameScanner.Engine;
using Noru.GameScanner.Providers;
using Noru.Settings;

namespace Noru.App.Services;

/// <summary>
/// App-wide scan state (shared by the Library page and the sidebar), startup scan and optional periodic scans.
/// Scans run off the UI thread; state changes are marshalled back to the dispatcher.
/// </summary>
public sealed partial class LibraryScanService(
    ScanEngine engine,
    ISettingsService settings,
    IDbContextFactory<NoruDbContext> factory,
    IClock clock,
    SteamInstallWatcher steamWatcher,
    ILogger<LibraryScanService> logger) : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private PeriodicTimer? _timer;

    [ObservableProperty] public partial bool IsScanning { get; set; }
    [ObservableProperty] public partial string? StatusText { get; set; }
    [ObservableProperty] public partial ScanSummary? LastSummary { get; set; }

    public event EventHandler<ScanSummary>? ScanCompleted;

    public async Task<ScanSummary?> RunAsync(ScanTrigger trigger)
    {
        if (IsScanning) return null;
        IsScanning = true;
        StatusText = "Procurando jogos…";
        var progress = new Progress<ScanProgress>(p => StatusText = $"{p.Message} ({p.CompletedProviders}/{p.TotalProviders})");
        try
        {
            var summary = await Task.Run(async () =>
            {
                var steam = steamWatcher.Read(); // before the scan: anything finished later is still news
                var s = await engine.RunAsync(trigger, progress, _lifetime.Token);
                if (s is not null) steamWatcher.Accept(steam);
                return s;
            });
            if (summary is null) return null;
            LastSummary = summary;
            StatusText = Describe(summary);
            ScanCompleted?.Invoke(this, summary);
            return summary;
        }
        catch (OperationCanceledException)
        {
            StatusText = "Varredura cancelada.";
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scan failed");
            StatusText = "A varredura falhou. O erro foi registrado no log.";
            return null;
        }
        finally
        {
            IsScanning = false;
        }
    }

    public static string Describe(ScanSummary s)
    {
        var parts = new List<string> { $"{s.Found} encontrado(s)" };
        if (s.Added > 0) parts.Add($"{s.Added} novo(s)");
        if (s.Updated > 0) parts.Add($"{s.Updated} atualizado(s)");
        if (s.Moved > 0) parts.Add($"{s.Moved} movido(s)");
        if (s.Missing > 0) parts.Add($"{s.Missing} não encontrado(s)");
        if (s.NeedsConfirmation > 0) parts.Add($"{s.NeedsConfirmation} aguardando confirmação");
        var suffix = s.Status == ScanStatus.CompletedWithErrors ? " · com avisos (veja o relatório)" : string.Empty;
        return $"Última varredura: {string.Join(" · ", parts)}{suffix}";
    }

    /// <summary>Startup scan + periodic timer, according to the Library settings.</summary>
    public async Task StartAutomaticScansAsync()
    {
        var lib = await settings.GetAsync<LibrarySettings>(SettingKeys.Library);
        if (lib.ScanOnStartup && await IsDueAsync(lib)) _ = RunAsync(ScanTrigger.Startup);
        else logger.LogInformation("Startup scan skipped (enabled: {Enabled})", lib.ScanOnStartup);

        _ = Task.Run(() => WatchSteamAsync(_lifetime.Token));

        _timer = new PeriodicTimer(TimeSpan.FromMinutes(30));
        _ = PeriodicLoopAsync(_timer, _lifetime.Token);
    }

    /// <summary>Scans as soon as Steam finishes installing or removes a game, including changes made while NORU was closed.</summary>
    private async Task WatchSteamAsync(CancellationToken ct)
    {
        try
        {
            await using (var db = await factory.CreateDbContextAsync(ct))
            {
                var ids = await db.GameInstallations.AsNoTracking()
                    .Where(i => i.Platform!.Key == "steam" && i.Status == InstallationStatus.Present).Select(i => i.ExternalId).ToListAsync(ct);
                var ignored = await db.IgnoredInstallations.AsNoTracking()
                    .Where(i => db.Platforms.Any(p => p.Id == i.PlatformId && p.Key == "steam")).Select(i => i.ExternalId).ToListAsync(ct);
                steamWatcher.Start(ids.Concat(ignored));
            }
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (!steamWatcher.Poll() || !(await settings.GetAsync<LibrarySettings>(SettingKeys.Library, ct)).WatchSteam) continue;
                logger.LogInformation("Steam installed or removed a game; scanning");
                await Application.Current.Dispatcher.InvokeAsync(() => RunAsync(ScanTrigger.Scheduled)).Task.Unwrap();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Steam install watch stopped");
        }
    }

    private async Task PeriodicLoopAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                var lib = await settings.GetAsync<LibrarySettings>(SettingKeys.Library, ct);
                if (lib.PeriodicScan && await IsDueAsync(lib))
                    await Application.Current.Dispatcher.InvokeAsync(() => RunAsync(ScanTrigger.Scheduled)).Task.Unwrap();
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task<bool> IsDueAsync(LibrarySettings lib)
    {
        await using var db = await factory.CreateDbContextAsync();
        var last = await LibraryQueries.GetLastCompletedScanAsync(db);
        return last is null || clock.UtcNow - last.Value >= TimeSpan.FromHours(Math.Max(0, lib.MinimumHoursBetweenAutomaticScans));
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _timer?.Dispose();
        _lifetime.Dispose();
    }
}
