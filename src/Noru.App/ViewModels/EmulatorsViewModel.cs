using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Noru.App.Services;
using Noru.Emulators;
using Noru.Emulators.Profiles;

namespace Noru.App.ViewModels;

public sealed partial class EmulatorConfigItem(EmulatorConfigRow row) : ObservableObject
{
    public EmulatorConfigRow Row { get; } = row;
    public int Id => Row.Id;
    public string ConsoleName => Row.ConsoleName;
    public bool IsDefault => Row.IsDefault;
    public string RomCountText => Row.RomCount == 1 ? "1 jogo deste console na biblioteca" : $"{Row.RomCount} jogos deste console na biblioteca";
    public IReadOnlyList<RomFolderItem> Folders { get; } = row.RomFolders.Select(f => new RomFolderItem(row.Id, f)).ToList();
    public bool HasFolders => Folders.Count > 0;

    [ObservableProperty] public partial string Template { get; set; } = row.ArgumentsTemplate;
    [ObservableProperty] public partial string Extensions { get; set; } = row.Extensions;
}

public sealed record RomFolderItem(int ConfigId, string Path);

public sealed class EmulatorItem(EmulatorRow row)
{
    public EmulatorRow Row { get; } = row;
    public int Id => Row.Id;
    public string Name => Row.Name;
    public string VersionText => Row.Version is null ? "versão não informada pelo executável" : "versão " + Row.Version;
    public string Path => Row.ExecutablePath;
    public bool Missing => !Row.Exists;
    public bool Unverified => !Row.Verified;
    public string Notes => Row.Notes;
    public IReadOnlyList<EmulatorConfigItem> Configs { get; } = row.Configs.Select(c => new EmulatorConfigItem(c)).ToList();
    public bool HasNoConfigs => Configs.Count == 0;
}

/// <summary>Emulators page (Phase 5): emulators the user installed, ROM folders per console, argument templates.</summary>
public sealed partial class EmulatorsViewModel(
    EmulatorService service,
    DownloadsMonitor downloads,
    IDialogService dialogs,
    ILogger<EmulatorsViewModel> logger) : PageViewModel
{
    public override string Title => "Emuladores";

    public ObservableCollection<EmulatorItem> Emulators { get; } = [];
    public ObservableCollection<string> SearchFolders { get; } = [];
    public bool HasEmulators => Emulators.Count > 0;
    public bool HasSearchFolders => SearchFolders.Count > 0;

    public string ProfilesText { get; } = string.Join(" · ", EmulatorProfiles.All.Select(p => p.DisplayName + " (" + string.Join(", ", p.Consoles.Select(ConsoleLabel)) + ")"));

    [ObservableProperty] public partial string? Message { get; set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    public override async Task LoadAsync(CancellationToken ct)
    {
        IsLoading = true;
        try
        {
            var rows = await service.GetEmulatorsAsync(ct);
            Emulators.Clear();
            foreach (var r in rows) Emulators.Add(new EmulatorItem(r));
            SearchFolders.Clear();
            foreach (var f in await service.GetSearchFoldersAsync(ct)) SearchFolders.Add(f);
            OnPropertyChanged(nameof(HasEmulators));
            OnPropertyChanged(nameof(HasSearchFolders));
        }
        finally
        {
            IsLoading = false;
        }
    }

    private async Task RunAsync(Func<Task<string>> action)
    {
        IsBusy = true;
        try
        {
            Message = await action();
            await LoadAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            logger.LogError(ex, "Emulators page action failed");
            Message = "A operação falhou. O erro foi registrado no log.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task DetectAsync() => RunAsync(async () =>
    {
        var r = await service.DetectAsync();
        return r.Found == 0
            ? "Nenhum emulador encontrado nas pastas padrão, no registro do Windows e nas pastas listadas. Use \"Adicionar emulador…\" para apontar o executável."
            : r.Added == 0 ? $"{r.Found} emulador(es) encontrado(s), todos já cadastrados." : "Adicionado(s): " + string.Join(", ", r.AddedNames) + ".";
    });

    [RelayCommand]
    private Task AddEmulatorAsync()
    {
        var exe = dialogs.PickExecutable();
        return exe is null ? Task.CompletedTask : RunAsync(async () => (await service.AddEmulatorAsync(exe)).Message);
    }

    [RelayCommand]
    private Task AddSearchFolderAsync()
    {
        var dir = dialogs.PickFolder();
        if (dir is null) return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var r = await service.AddSearchFolderAsync(dir);
            if (!r.Success) return r.Message;
            var d = await service.DetectAsync();
            return d.Added == 0 ? "Pasta adicionada; nenhum emulador novo nela." : "Pasta adicionada. Encontrado(s): " + string.Join(", ", d.AddedNames) + ".";
        });
    }

    [RelayCommand]
    private Task RemoveSearchFolderAsync(string? folder) =>
        folder is null ? Task.CompletedTask : RunAsync(async () =>
        {
            await service.RemoveSearchFolderAsync(folder);
            return "Pasta removida da lista de busca.";
        });

    [RelayCommand]
    private Task RemoveEmulatorAsync(EmulatorItem? item)
    {
        if (item is null) return Task.CompletedTask;
        if (!dialogs.Confirm("Remover emulador", $"Remover {item.Name} do NORU?\n\nNada é apagado do disco: o emulador, as ROMs e os jogos da biblioteca continuam. Jogos que usavam este emulador passam para outro do mesmo console, se houver."))
            return Task.CompletedTask;
        return RunAsync(async () => (await service.RemoveEmulatorAsync(item.Id)).Message);
    }

    [RelayCommand]
    private Task AddRomFolderAsync(EmulatorConfigItem? config)
    {
        if (config is null) return Task.CompletedTask;
        var dir = dialogs.PickFolder();
        return dir is null ? Task.CompletedTask : RunAsync(async () => (await service.AddRomFolderAsync(config.Id, dir)).Message);
    }

    [RelayCommand]
    private Task RemoveRomFolderAsync(RomFolderItem? folder) =>
        folder is null ? Task.CompletedTask : RunAsync(async () =>
        {
            await service.RemoveRomFolderAsync(folder.ConfigId, folder.Path);
            return "Pasta removida. Os jogos já encontrados continuam na biblioteca.";
        });

    [RelayCommand]
    private Task SaveConfigAsync(EmulatorConfigItem? config) =>
        config is null ? Task.CompletedTask : RunAsync(async () => (await service.UpdateConfigAsync(config.Id, config.Template, config.Extensions)).Message);

    [RelayCommand]
    private Task SetDefaultAsync(EmulatorConfigItem? config) =>
        config is null ? Task.CompletedTask : RunAsync(async () => (await service.SetDefaultAsync(config.Id)).Message);

    [RelayCommand]
    private Task ScanRomsAsync() => RunAsync(async () =>
    {
        var r = await service.ScanRomsAsync();
        if (r.Added > 0) await downloads.StartAsync(); // covers for the new games (if automatic download is on)
        return r.Message;
    });

    private static string ConsoleLabel(string key) => key switch
    {
        "ps2" => "PS2",
        "wiiu" => "Wii U",
        "snes" => "SNES",
        _ => key,
    };
}
