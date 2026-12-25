using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Noru.Database;
using Noru.GameScanner.Library;
using Noru.Launcher.Sessions;

namespace Noru.App.Services;

public sealed record SuggestionItem(GameSuggestion Suggestion, ImageSource? Icon)
{
    public string Title => Suggestion.Item.Title;
    public string Where => $"{Suggestion.Item.Origin} · {Suggestion.Item.Target}";
}

/// <summary>Programs that look like games, offered on the Library page after each scan. Nothing is added without a click.</summary>
public sealed partial class SuggestionService : ObservableObject, IDisposable
{
    private readonly GameSuggester _suggester;
    private readonly LibraryManager _manager;
    private readonly LaunchOptionsService _launchOptions;
    private readonly IDbContextFactory<NoruDbContext> _factory;
    private readonly DownloadsMonitor _downloads;
    private readonly LibraryScanService _scans;
    private readonly ILogger<SuggestionService> _logger;
    private bool _loaded;
    private bool _hidden;
    private bool _busy;

    public SuggestionService(GameSuggester suggester, LibraryManager manager, LaunchOptionsService launchOptions, IDbContextFactory<NoruDbContext> factory,
        DownloadsMonitor downloads, LibraryScanService scans, ILogger<SuggestionService> logger)
    {
        (_suggester, _manager, _launchOptions, _factory, _downloads, _scans, _logger) = (suggester, manager, launchOptions, factory, downloads, scans, logger);
        _scans.ScanCompleted += OnScanCompleted;
    }

    public ObservableCollection<SuggestionItem> Items { get; } = [];
    public bool HasItems => Items.Count > 0 && !_hidden;
    public string Heading => Items.Count == 1 ? "Encontrei 1 programa que parece jogo. Adicionar à biblioteca?" : $"Encontrei {Items.Count} programas que parecem jogos. Adicionar à biblioteca?";

    /// <summary>What happened after a click ("X foi adicionado"). The Library page shows it and reloads.</summary>
    public event EventHandler<string>? Added;

    public Task EnsureLoadedAsync() => _loaded ? Task.CompletedTask : RefreshAsync();

    public async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        _loaded = true;
        try
        {
            var found = await _suggester.FindAsync();
            var items = await Task.Run(() => found.Select(s => new SuggestionItem(s, LoadIcon(s.Item.Target))).ToList());
            Items.Clear();
            foreach (var i in items) Items.Add(i);
            Notify();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Suggestions could not be read"); // a convenience: the library works without it
        }
        finally
        {
            _busy = false;
        }
    }

    [RelayCommand]
    private async Task AddAsync(SuggestionItem? item)
    {
        if (item is null || !Items.Remove(item)) return; // a second click finds nothing
        Notify();
        var s = item.Suggestion;
        try
        {
            var result = await _manager.AddManualExecutableAsync(s.Item.Target, s.Item.Title, s.Item.Arguments, s.Item.WorkingDirectory);
            if (result is { Success: true, GameId: { } id } && s.GameExecutable is { } game)
            {
                await using var db = await _factory.CreateDbContextAsync();
                var inst = await db.GameInstallations.AsNoTracking().FirstAsync(i => i.GameId == id);
                await _launchOptions.UpdateAsync(inst.Id, inst.Arguments, inst.WorkingDirectory, inst.RunAsAdmin, game);
            }
            Added?.Invoke(this, result.Success ? $"{item.Title} foi adicionado à biblioteca." : $"{item.Title}: {result.Error}");
            if (result.Success) await _downloads.StartAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException or Microsoft.Data.Sqlite.SqliteException or IOException)
        {
            _logger.LogError(ex, "Suggestion could not be added");
            Added?.Invoke(this, $"Não foi possível adicionar {item.Title}. O erro foi registrado no log.");
        }
    }

    [RelayCommand]
    private async Task DismissAsync(SuggestionItem? item)
    {
        if (item is null) return;
        Items.Remove(item);
        Notify();
        await _suggester.DismissAsync(item.Suggestion);
    }

    /// <summary>"Agora não": hides the list until NORU opens again.</summary>
    [RelayCommand]
    private void Hide()
    {
        _hidden = true;
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(Heading));
    }

    private void OnScanCompleted(object? sender, Noru.GameScanner.Engine.ScanSummary e) => _ = RefreshAsync();

    internal static BitmapSource? LoadIcon(string exe)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            if (icon is null) return null;
            var image = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public void Dispose() => _scans.ScanCompleted -= OnScanCompleted;
}
