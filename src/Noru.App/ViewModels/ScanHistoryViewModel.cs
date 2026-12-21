using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Noru.Core.Domain;
using Noru.Database;
using Noru.Database.Queries;

namespace Noru.App.ViewModels;

public sealed class ScanRunItemVm(ScanRunRow row)
{
    public ScanRunRow Row { get; } = row;
    public string When => Row.StartedAt.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.CurrentCulture);
    public string TriggerText => Row.Trigger switch { ScanTrigger.Startup => "Ao iniciar", ScanTrigger.Scheduled => "Automática", _ => "Manual" };
    public string StatusText => Row.Status switch
    {
        ScanStatus.Completed => "Concluída",
        ScanStatus.CompletedWithErrors => "Concluída com avisos",
        ScanStatus.Failed => "Falhou",
        ScanStatus.Cancelled => "Cancelada",
        _ => "Em andamento",
    };
    public string Counts => $"{Row.Found} encontrados · {Row.Added} novos · {Row.Updated} atualizados · {Row.Moved} movidos · {Row.Missing} não encontrados";
    public string Duration => Row.FinishedAt is { } f ? $"{(f - Row.StartedAt).TotalSeconds:N1} s" : string.Empty;
}

public sealed class ScanEntryVm(ScanItemRow row)
{
    public ScanItemRow Row { get; } = row;
    public string ActionText => Row.Action switch
    {
        ScanItemAction.Added => "Novo",
        ScanItemAction.Updated => "Atualizado",
        ScanItemAction.Moved => "Movido",
        ScanItemAction.Missing => "Não encontrado",
        ScanItemAction.NeedsConfirmation => "Confirmar",
        ScanItemAction.PossibleDuplicate => "Possível duplicata",
        ScanItemAction.Reinstalled => "Reencontrado",
        ScanItemAction.Error => "Erro",
        _ => "Aviso",
    };
    public string Title => Row.Title ?? "—";
    public string Platform => Row.PlatformKey ?? string.Empty;
    public string Detail => Row.Detail ?? string.Empty;
    public bool HasGame => Row.GameId is not null && Row.Action != ScanItemAction.Error;
}

/// <summary>Scan history and per-scan report (games found, moved, removed installations, warnings).</summary>
public sealed partial class ScanHistoryViewModel(IDbContextFactory<NoruDbContext> factory, INavigationService navigation) : PageViewModel
{
    public override string Title => "Relatórios de varredura";

    public ObservableCollection<ScanRunItemVm> Runs { get; } = [];
    public ObservableCollection<ScanEntryVm> Entries { get; } = [];

    [ObservableProperty] public partial ScanRunItemVm? SelectedRun { get; set; }
    [ObservableProperty] public partial string? Notes { get; set; }
    [ObservableProperty] public partial bool HasRuns { get; set; }
    [ObservableProperty] public partial string EntriesSummary { get; set; } = string.Empty;

    public override async Task LoadAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var runs = await LibraryQueries.GetScanRunsAsync(db, 50, ct);
        Runs.Clear();
        foreach (var r in runs) Runs.Add(new ScanRunItemVm(r));
        HasRuns = Runs.Count > 0;
        SelectedRun = Runs.FirstOrDefault();
    }

    partial void OnSelectedRunChanged(ScanRunItemVm? value) => _ = LoadEntriesAsync(value);

    private async Task LoadEntriesAsync(ScanRunItemVm? run)
    {
        Entries.Clear();
        Notes = run?.Row.Notes;
        EntriesSummary = string.Empty;
        if (run is null) return;
        await using var db = await factory.CreateDbContextAsync();
        var items = await LibraryQueries.GetScanItemsAsync(db, run.Row.Id);
        foreach (var i in items) Entries.Add(new ScanEntryVm(i));
        EntriesSummary = items.Count == 0
            ? "Nenhuma mudança nesta varredura: a biblioteca já estava atualizada."
            : $"{items.Count} mudança(s) registrada(s).";
    }

    [RelayCommand] private void Back() => navigation.GoBack();

    [RelayCommand]
    private void OpenGame(ScanEntryVm? entry)
    {
        if (entry?.Row.GameId is { } id) navigation.ShowGame(id);
    }
}
