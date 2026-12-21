using CommunityToolkit.Mvvm.ComponentModel;
using Noru.Core.Domain;
using Noru.Launcher.Sessions;

namespace Noru.App.ViewModels;

public sealed partial class GameTileViewModel(Guid id, string title, string platforms, bool isFavorite, DateTimeOffset? lastPlayedAt,
    InstallState installState = InstallState.Installed, bool needsConfirmation = false, string? coverPath = null) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Title { get; } = title;
    public string Platforms { get; } = platforms;
    public bool IsFavorite { get; } = isFavorite;
    public string LastPlayedText { get; } = lastPlayedAt is { } d ? $"Jogado em {d.ToLocalTime():dd/MM/yyyy}" : "Nunca jogado";
    public bool IsMissing { get; } = installState == InstallState.Missing;
    public bool NeedsConfirmation { get; } = needsConfirmation;

    /// <summary>Selected cover in NORU's cache; null → default art (gradient + monogram).</summary>
    [ObservableProperty] public partial string? CoverPath { get; set; } = coverPath;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActionText))] public partial bool IsStarting { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ActionText))] public partial bool IsRunning { get; set; }

    /// <summary>The play button only makes sense for games that can be launched.</summary>
    public bool CanPlay => !IsMissing && !NeedsConfirmation;

    public static void RefreshRunning(IEnumerable<GameTileViewModel> tiles, IReadOnlyList<ActiveSession> active)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        var phases = active.ToDictionary(a => a.GameId, a => a.Phase);
        foreach (var tile in tiles)
        {
            var known = phases.TryGetValue(tile.Id, out var phase);
            tile.IsStarting = known && phase == SessionPhase.Starting;
            tile.IsRunning = known && phase == SessionPhase.Running;
        }
    }

    /// <summary>What the play button (or a click on a home cover) does.</summary>
    public string ActionText => IsRunning ? "Voltar ao jogo" : IsStarting ? "Iniciando…" : IsMissing ? "Ver detalhes" : "Jogar";

    /// <summary>Monogram for the default art tile (no empty spaces when art is missing).</summary>
    public string Monogram { get; } = string.Concat(
        title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])));
}
