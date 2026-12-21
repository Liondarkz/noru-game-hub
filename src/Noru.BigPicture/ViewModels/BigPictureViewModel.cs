using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Noru.BigPicture.Input;

namespace Noru.BigPicture.ViewModels;

public sealed partial class BpGameItem(BigPictureGame game) : ObservableObject
{
    public BigPictureGame Game { get; private set; } = game;
    public Guid Id => Game.Id;
    public string Title => Game.Title;
    public string? CoverPath => Game.CoverPath;
    public string? BackgroundPath => Game.BackgroundPath ?? Game.CoverPath;
    public string Platforms => Game.Platforms;
    public string Monogram { get; } = string.Concat(game.Title.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(w => char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])));
    public string PlaytimeText => FormatPlaytime(Game.PlaytimeSeconds);
    public string LastPlayedText => Game.LastPlayedAt is { } d ? $"Jogado em {d.ToLocalTime():dd/MM/yyyy}" : "Nunca jogado";
    public string? Description => Game.Description;
    public string Info => string.Join("  ·  ", new[] { Game.Platforms, Game.Developer, Game.Genres }.Where(s => !string.IsNullOrWhiteSpace(s)));

    [ObservableProperty] public partial bool IsFavorite { get; set; } = game.IsFavorite;
    [ObservableProperty] public partial bool IsRunning { get; set; }

    public static string FormatPlaytime(long seconds) => seconds < 60 ? (seconds == 0 ? "Nunca jogado" : "menos de 1 min")
        : seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h {seconds % 3600 / 60:00} min";
}

public sealed record BpRow(string Title, IReadOnlyList<BpGameItem> Items);

public sealed partial class MappingRow(PadAction action, GamepadButton button) : ObservableObject
{
    public PadAction Action { get; } = action;
    public string ActionText { get; } = ControllerLayout.ActionLabel(action);
    [ObservableProperty] public partial string ButtonText { get; set; } = ControllerLayout.ButtonLabel(button);
    [ObservableProperty] public partial bool IsCapturing { get; set; }
}

public enum BpSection { Home = 0, Library = 1, Favorites = 2, Recent = 3, Settings = 4 }

/// <summary>Big Picture state. Directions and Confirm are handled by the window through WPF focus; this VM handles
/// the rest (back, favorite, details, menu, sections) and the data.</summary>
public sealed partial class BigPictureViewModel(IBigPictureHost host) : ObservableObject
{
    public static readonly IReadOnlyList<string> SectionNames = ["Início", "Biblioteca", "Favoritos", "Recentes", "Controle"];

    private List<BpGameItem> _all = [];

    public ObservableCollection<BpRow> HomeRows { get; } = [];
    public ObservableCollection<BpGameItem> GridItems { get; } = [];
    public ObservableCollection<MappingRow> Mapping { get; } = [];
    public IReadOnlyList<string> Sections { get; } = SectionNames;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsHome), nameof(IsGrid), nameof(IsSettings), nameof(SectionTitle))]
    public partial BpSection Section { get; set; }

    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasDetail))] public partial BpGameItem? Detail { get; set; }
    [ObservableProperty] public partial bool IsMenuOpen { get; set; }
    [ObservableProperty] public partial string ControllerText { get; set; } = "Procurando controle…";
    [ObservableProperty] public partial string? Toast { get; set; }
    [ObservableProperty] public partial string Clock { get; set; } = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);
    [ObservableProperty] public partial bool IsBusy { get; set; }
    [ObservableProperty] public partial string? RunningTitle { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TileWidth), nameof(TileHeight))] public partial bool LargeTiles { get; set; }
    public double TileWidth => LargeTiles ? 300 : 220;
    public double TileHeight => TileWidth * 1.5;
    [ObservableProperty] public partial bool OpenOnStartup { get; set; }

    public bool IsHome => Section == BpSection.Home;
    public bool IsGrid => Section is BpSection.Library or BpSection.Favorites or BpSection.Recent;
    public bool IsSettings => Section == BpSection.Settings;
    public bool HasDetail => Detail is not null;
    public string SectionTitle => SectionNames[(int)Section];
    public bool IsEmpty => IsGrid && GridItems.Count == 0;

    /// <summary>Asks the window to leave Big Picture (back to the normal NORU window).</summary>
    public event EventHandler? ExitRequested;
    /// <summary>Asks the window to move focus (after the content changed).</summary>
    public event EventHandler<FocusTarget>? FocusRequested;

    public ControllerLayout Layout { get; private set; } = new();
    public event EventHandler? LayoutChanged;
    private MappingRow? _capturing;
    public bool IsCapturing => _capturing is not null;

    public async Task LoadAsync(CancellationToken ct)
    {
        IsBusy = true;
        try
        {
            var games = await host.GetGamesAsync(ct);
            _all = games.Select(g => new BpGameItem(g)).ToList();
            RefreshRunning();
            Rebuild();
        }
        finally { IsBusy = false; }
    }

    public void SetLayout(ControllerLayout layout, bool openOnStartup)
    {
        Layout = layout;
        OpenOnStartup = openOnStartup;
        Mapping.Clear();
        foreach (var a in ControllerLayout.Remappable) Mapping.Add(new MappingRow(a, layout[a]));
        OnPropertyChanged(nameof(HintText));
    }

    public void RefreshRunning()
    {
        string? running = null;
        foreach (var item in _all)
        {
            item.IsRunning = host.IsRunning(item.Id);
            if (item.IsRunning) running = item.Title;
        }
        RunningTitle = running;
    }

    /// <summary>A game started, stopped or is stuck waiting: refresh the badges and tell the player.</summary>
    public void OnSessionsChanged()
    {
        RefreshRunning();
        if (host.LaunchNotice is { } notice) Toast = notice;
    }

    public void Tick() => Clock = DateTime.Now.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture);

    private void Rebuild()
    {
        HomeRows.Clear();
        var running = _all.Where(g => g.IsRunning).ToList();
        if (running.Count > 0) HomeRows.Add(new BpRow("Rodando agora", running));
        var recent = _all.Where(g => g.Game.LastPlayedAt is not null).OrderByDescending(g => g.Game.LastPlayedAt).Take(15).ToList();
        if (recent.Count > 0) HomeRows.Add(new BpRow("Continuar jogando", recent));
        var favorites = _all.Where(g => g.IsFavorite).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (favorites.Count > 0) HomeRows.Add(new BpRow("Favoritos", favorites));
        HomeRows.Add(new BpRow("Adicionados recentemente", _all.OrderByDescending(g => g.Game.AddedAt).Take(15).ToList()));

        GridItems.Clear();
        IEnumerable<BpGameItem> items = Section switch
        {
            BpSection.Favorites => _all.Where(g => g.IsFavorite).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase),
            BpSection.Recent => _all.Where(g => g.Game.LastPlayedAt is not null).OrderByDescending(g => g.Game.LastPlayedAt),
            _ => _all.OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase),
        };
        foreach (var i in items) GridItems.Add(i);
        OnPropertyChanged(nameof(IsEmpty));
    }

    // ---------------- Actions ----------------

    /// <summary>Handles a non-directional action. Returns true when consumed.</summary>
    public bool Handle(PadAction action)
    {
        if (IsCapturing) return true; // the next button goes to the mapping, handled by OnButtonForCapture
        switch (action)
        {
            case PadAction.Back:
                if (IsMenuOpen) { IsMenuOpen = false; FocusRequested?.Invoke(this, FocusTarget.Restore); }
                else if (Detail is not null) { Detail = null; FocusRequested?.Invoke(this, FocusTarget.Restore); }
                else if (Section != BpSection.Home) GoToSection(BpSection.Home);
                else IsMenuOpen = true; // at the root, Back offers to leave instead of doing nothing
                if (IsMenuOpen) FocusRequested?.Invoke(this, FocusTarget.Menu);
                return true;
            case PadAction.Menu:
                IsMenuOpen = !IsMenuOpen;
                FocusRequested?.Invoke(this, IsMenuOpen ? FocusTarget.Menu : FocusTarget.Restore);
                return true;
            case PadAction.NextSection:
                if (!IsMenuOpen && Detail is null) GoToSection((BpSection)(((int)Section + 1) % SectionNames.Count));
                return true;
            case PadAction.PrevSection:
                if (!IsMenuOpen && Detail is null) GoToSection((BpSection)(((int)Section + SectionNames.Count - 1) % SectionNames.Count));
                return true;
            case PadAction.View:
                LargeTiles = !LargeTiles;
                return true;
            default:
                return false;
        }
    }

    public void GoToSection(BpSection section)
    {
        Detail = null;
        IsMenuOpen = false;
        Section = section;
        Rebuild();
        FocusRequested?.Invoke(this, FocusTarget.FirstItem);
    }

    [RelayCommand]
    private void SelectSection(string? name)
    {
        var i = SectionNames.ToList().IndexOf(name ?? string.Empty);
        if (i >= 0) GoToSection((BpSection)i);
    }

    [RelayCommand]
    private void OpenGame(BpGameItem? item)
    {
        if (item is null) return;
        item.IsRunning = host.IsRunning(item.Id);
        Detail = item;
        FocusRequested?.Invoke(this, FocusTarget.DetailPrimary);
    }

    [RelayCommand]
    private async Task PlayAsync(BpGameItem? item)
    {
        item ??= Detail;
        if (item is null || IsBusy) return;
        if (host.IsRunning(item.Id))
        {
            Toast = host.BringToFront(item.Id) ? $"Voltando a {item.Title}…" : "O Windows não deixou trazer o jogo para a frente; use Alt+Tab.";
            return;
        }
        IsBusy = true;
        try
        {
            var result = await host.PlayAsync(item.Id, CancellationToken.None);
            Toast = result.Message;
        }
        finally { IsBusy = false; }
    }

    public async Task ToggleFavoriteAsync(BpGameItem? item)
    {
        item ??= Detail;
        if (item is null) return;
        var target = !item.IsFavorite;
        if (await host.SetFavoriteAsync(item.Id, target, CancellationToken.None))
        {
            item.IsFavorite = target;
            Toast = target ? $"{item.Title} nos favoritos." : $"{item.Title} saiu dos favoritos.";
            if (Section == BpSection.Favorites && Detail is null) { Rebuild(); FocusRequested?.Invoke(this, FocusTarget.FirstItem); }
        }
    }

    [RelayCommand] private Task ToggleFavorite(BpGameItem? item) => ToggleFavoriteAsync(item);

    [RelayCommand] private void CloseMenu() { IsMenuOpen = false; FocusRequested?.Invoke(this, FocusTarget.Restore); }

    [RelayCommand] private void ExitBigPicture() => ExitRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void BackToGame()
    {
        var running = _all.FirstOrDefault(g => host.IsRunning(g.Id));
        IsMenuOpen = false;
        Toast = running is null ? "Nenhum jogo aberto." : host.BringToFront(running.Id) ? $"Voltando a {running.Title}…" : "O Windows não deixou trazer o jogo para a frente; use Alt+Tab.";
    }

    // ---------------- Controller mapping ----------------

    [RelayCommand]
    private void StartCapture(MappingRow? row)
    {
        if (row is null) return;
        if (_capturing is not null) _capturing.IsCapturing = false;
        _capturing = row;
        row.IsCapturing = true;
        row.ButtonText = "Aperte o botão…";
        OnPropertyChanged(nameof(IsCapturing));
    }

    /// <summary>Called with the raw button pressed while capturing. Returns true if it was used.</summary>
    public bool OnButtonForCapture(GamepadButton pressed)
    {
        if (_capturing is null) return false;
        var button = ControllerLayout.AssignableButtons.FirstOrDefault(b => (pressed & b) != 0);
        if (button == GamepadButton.None) return true; // D-pad etc.: keep waiting
        Layout.Assign(_capturing.Action, button);
        _capturing.IsCapturing = false;
        _capturing = null;
        OnPropertyChanged(nameof(IsCapturing));
        foreach (var row in Mapping) row.ButtonText = ControllerLayout.ButtonLabel(Layout[row.Action]);
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(HintText));
        Toast = "Botão salvo.";
        return true;
    }

    [RelayCommand]
    private void ResetLayout()
    {
        Layout = new ControllerLayout();
        foreach (var row in Mapping) row.ButtonText = ControllerLayout.ButtonLabel(Layout[row.Action]);
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        OnPropertyChanged(nameof(HintText));
        Toast = "Botões padrão restaurados.";
    }

    [RelayCommand]
    private void ToggleOpenOnStartup()
    {
        OpenOnStartup = !OpenOnStartup;
        LayoutChanged?.Invoke(this, EventArgs.Empty);
    }

    public string HintText =>
        $"{Btn(PadAction.Confirm)} Abrir   ·   {Btn(PadAction.Back)} Voltar   ·   {Btn(PadAction.Favorite)} Favoritar   ·   {Btn(PadAction.Details)} Detalhes   ·   " +
        $"{Btn(PadAction.Menu)} Menu   ·   {Btn(PadAction.PrevSection)}/{Btn(PadAction.NextSection)} Seções";

    private string Btn(PadAction a) => ControllerLayout.ButtonLabel(Layout[a]);

    public void SetControllers(int count) => ControllerText = count switch
    {
        0 => "Nenhum controle — use as setas, Enter e Esc",
        1 => "🎮 Controle conectado",
        _ => $"🎮 {count} controles conectados",
    };
}

public enum FocusTarget { FirstItem, DetailPrimary, Menu, Restore }
