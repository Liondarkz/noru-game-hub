using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using System.Windows;
using Noru.Core.Domain;
using Noru.Launcher.Platform;
using Noru.Launcher.Sessions;

namespace Noru.App.Services;

/// <summary>Formats play time for the UI ("2 h 15 min", "40 min", "menos de 1 min").</summary>
public static class PlaytimeFormat
{
    public static string Format(long seconds)
    {
        if (seconds <= 0) return "0 min";
        if (seconds < 60) return "menos de 1 min";
        var h = seconds / 3600;
        var m = seconds % 3600 / 60;
        return h == 0 ? $"{m} min" : m == 0 ? $"{h} h" : $"{h} h {m} min";
    }
}

/// <summary>UI-thread facade over the session tracker: what is running now, and change notifications for pages.</summary>
public sealed partial class PlayService : ObservableObject, IDisposable
{
    private readonly GameSessionTracker _tracker;
    private readonly ILogger<PlayService> _logger;

    public PlayService(GameSessionTracker tracker, ILogger<PlayService> logger)
    {
        _logger = logger;
        _tracker = tracker;
        _tracker.SessionChanged += OnSessionChanged;
    }

    public GameSessionTracker Tracker => _tracker;

    /// <summary>Footer text ("Jogando: X"), null when nothing is tracked.</summary>
    [ObservableProperty] public partial string? NowPlaying { get; set; }

    /// <summary>A launch is waiting for its game to appear: the sidebar offers "Parar de esperar".</summary>
    [ObservableProperty] public partial bool IsWaiting { get; set; }

    /// <summary>Gives up on launches whose game never appeared. Closes nothing.</summary>
    [RelayCommand]
    private async Task StopWaitingAsync()
    {
        foreach (var s in _tracker.Active.Where(a => a.Phase == SessionPhase.Starting)) await _tracker.StopWaitingAsync(s.GameId);
    }

    /// <summary>Play button on a cover: starts the game, asks again if it never appeared, or returns to it. Returns the text to show.</summary>
    public async Task<string?> PlayOrReturnAsync(Guid gameId, string title)
    {
        try
        {
            if (_tracker.Active.Any(a => a.GameId == gameId && a.Phase == SessionPhase.Running))
                return _tracker.BringToFront(gameId) ? null : $"Não encontrei a janela de {title}. Ela pode estar minimizada na bandeja.";
            return $"{title}: {(await _tracker.LaunchAsync(gameId)).Message}";
        }
        catch (Exception ex) when (ex is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException or System.IO.IOException)
        {
            _logger.LogError(ex, "Play from a cover failed for {GameId}", gameId);
            return $"Não foi possível iniciar {title}. O erro foi registrado no log.";
        }
    }

    /// <summary>Text for a page after a session change; null when there is nothing to tell.</summary>
    public static string? Describe(ActiveSession e) => e switch
    {
        { Phase: SessionPhase.Starting } => $"{e.Title}: {e.StartingText}",
        { EndReason: SessionEndReason.NotDetected } => $"{e.Title}: {e.NotDetectedText}",
        _ => null,
    };

    /// <summary>Raised on the UI thread.</summary>
    public event EventHandler<ActiveSession>? SessionChanged;

    private void OnSessionChanged(object? sender, ActiveSession e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        dispatcher.BeginInvoke(() =>
        {
            var active = _tracker.Active;
            var lines = new List<string>();
            var running = active.Where(a => a.Phase == SessionPhase.Running).Select(a => a.Title).ToList();
            if (running.Count > 0) lines.Add("Jogando: " + string.Join(", ", running));
            foreach (var s in active.Where(a => a.Phase == SessionPhase.Starting))
                lines.Add($"Iniciando: {s.Title}" + (s.Steam == SteamLaunchState.None ? string.Empty : "\nEsperando sua resposta na Steam"));
            NowPlaying = lines.Count == 0 ? null : string.Join("\n", lines);
            IsWaiting = active.Any(a => a.Phase == SessionPhase.Starting);
            SessionChanged?.Invoke(this, e);
        });
    }

    public void Dispose() => _tracker.SessionChanged -= OnSessionChanged;
}
