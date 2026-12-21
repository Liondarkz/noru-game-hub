using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Noru.Core.Abstractions;
using Noru.Metadata.Engine;
using Noru.Settings;

namespace Noru.App.Services;

public sealed partial class DownloadItemVm(DownloadItem item) : ObservableObject
{
    [ObservableProperty] public partial DownloadItem Item { get; set; } = item;

    public string StateText => Item.State switch
    {
        DownloadState.Queued => "Na fila",
        DownloadState.Running => "Baixando",
        DownloadState.Waiting => "Aguardando",
        DownloadState.Done => "Concluído",
        DownloadState.Failed => "Falhou",
        _ => "Cancelado",
    };

    partial void OnItemChanged(DownloadItem value) => OnPropertyChanged(nameof(StateText));
}

/// <summary>
/// UI-thread view of the metadata download queue + automatic fetch policy (after startup and after each scan,
/// only for games never fetched, only when "Baixar capas automaticamente" is on).
/// </summary>
public sealed partial class DownloadsMonitor : ObservableObject, IDisposable
{
    private readonly DownloadManager _manager;
    private readonly ISettingsService _settings;
    private readonly LibraryScanService _scans;
    private readonly ILogger<DownloadsMonitor> _logger;

    public DownloadsMonitor(DownloadManager manager, ISettingsService settings, LibraryScanService scans, ILogger<DownloadsMonitor> logger)
    {
        _manager = manager;
        _settings = settings;
        _scans = scans;
        _logger = logger;
        foreach (var item in manager.Snapshot()) Items.Add(new DownloadItemVm(item));
        manager.ItemChanged += OnItemChanged;
        scans.ScanCompleted += OnScanCompleted;
    }

    public ObservableCollection<DownloadItemVm> Items { get; } = [];

    [ObservableProperty] public partial int ActiveCount { get; set; }

    /// <summary>Raised on the UI thread when a game's metadata/art changed.</summary>
    public event EventHandler<Guid>? GameUpdated;

    public DownloadManager Manager => _manager;

    public async Task StartAsync()
    {
        if ((await _settings.GetAsync<MetadataSettings>(SettingKeys.Metadata)).AutoDownload)
        {
            var n = await _manager.EnqueueMissingAsync();
            _logger.LogInformation("Automatic metadata fetch queued {Count} games", n);
        }
    }

    private async void OnScanCompleted(object? sender, Noru.GameScanner.Engine.ScanSummary e)
    {
        try { await StartAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            _logger.LogWarning(ex, "Could not queue metadata after scan");
        }
    }

    private void OnItemChanged(object? sender, DownloadItem item)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        dispatcher.BeginInvoke(() =>
        {
            var vm = Items.FirstOrDefault(i => i.Item.Id == item.Id);
            if (vm is null) Items.Insert(0, new DownloadItemVm(item));
            else vm.Item = item;
            ActiveCount = Items.Count(i => i.Item.State is DownloadState.Queued or DownloadState.Running or DownloadState.Waiting);
            if (item.State == DownloadState.Done) GameUpdated?.Invoke(this, item.GameId);
        });
    }

    public void Dispose()
    {
        _manager.ItemChanged -= OnItemChanged;
        _scans.ScanCompleted -= OnScanCompleted;
    }
}
