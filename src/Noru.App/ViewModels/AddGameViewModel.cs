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
using Noru.App.Services;
using Noru.Database;
using Noru.GameScanner.Library;
using Noru.Launcher.Sessions;

namespace Noru.App.ViewModels;

public sealed record ShortcutChoice(ShortcutItem Item, ImageSource? Icon)
{
    public string Title => Item.Title;
    public string Where => $"{Item.Origin} · {Item.Target}";
}

/// <summary>"Adicionar jogo": the programs behind the user's own shortcuts, or any other .exe.</summary>
public sealed partial class AddGameViewModel(
    LibraryManager manager,
    LaunchOptionsService launchOptions,
    IDbContextFactory<NoruDbContext> factory,
    IDialogService dialogs,
    INavigationService navigation,
    ILogger<AddGameViewModel> logger) : PageViewModel
{
    private List<ShortcutChoice> _all = [];

    public override string Title => "Adicionar jogo";
    public ObservableCollection<ShortcutChoice> Shortcuts { get; } = [];

    [ObservableProperty] public partial string SearchText { get; set; } = string.Empty;
    [ObservableProperty] public partial string? Message { get; set; }

    public override async Task LoadAsync(CancellationToken ct)
    {
        Message = "Lendo os atalhos…";
        try
        {
            var items = await ShortcutCatalog.LoadAsync();
            await using var db = await factory.CreateDbContextAsync(ct);
            var known = await db.GameInstallations.AsNoTracking().Where(i => i.ExecutablePath != null)
                .Select(i => new { i.ExecutablePath, i.Arguments }).ToListAsync(ct);
            var self = Environment.ProcessPath;
            _all = await Task.Run(() => items
                .Where(i => !Same(i.Target, self) && !known.Any(k => Same(k.ExecutablePath, i.Target) && (k.Arguments ?? string.Empty) == (i.Arguments ?? string.Empty)))
                .Select(i => new ShortcutChoice(i, LoadIcon(i.Target))).ToList(), ct);
            Message = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            logger.LogWarning(ex, "Shortcuts could not be read");
            Message = "Não foi possível ler os atalhos. Use \"Escolher outro arquivo…\".";
        }
        Filter();
    }

    partial void OnSearchTextChanged(string value) => Filter();

    private void Filter()
    {
        Shortcuts.Clear();
        foreach (var s in _all.Where(s => s.Title.Contains(SearchText.Trim(), StringComparison.CurrentCultureIgnoreCase))) Shortcuts.Add(s);
        if (_all.Count > 0) Message = Shortcuts.Count == 0 ? "Nenhum atalho com esse nome." : null;
        else Message ??= "Nenhum atalho novo encontrado.";
    }

    [RelayCommand] private void Back() => navigation.GoBack();

    [RelayCommand]
    private Task AddShortcutAsync(ShortcutChoice? choice) =>
        choice is null ? Task.CompletedTask : AddAsync(choice.Item.Target, choice.Title, choice.Item.Arguments, choice.Item.WorkingDirectory);

    [RelayCommand]
    private Task PickFileAsync() => dialogs.PickExecutable() is { } exe ? AddAsync(exe, null, null, null) : Task.CompletedTask;

    private async Task AddAsync(string exe, string? title, string? arguments, string? workingDirectory)
    {
        var result = await manager.AddManualExecutableAsync(exe, title, arguments, workingDirectory);
        if (!result.Success)
        {
            Message = result.Error;
            if (result.GameId is { } existing && dialogs.Confirm("Jogo já existe", $"{result.Error}\n\nAbrir a página desse jogo?")) navigation.ShowGame(existing);
            return;
        }
        var gameId = result.GameId!.Value;
        if (Path.GetFileName(exe).Contains("launcher", StringComparison.OrdinalIgnoreCase)
            && dialogs.Confirm("Este jogo abre por um launcher", "Este arquivo parece ser um launcher, que abre antes do jogo.\n\n" +
                "Quer escolher agora o executável do jogo? Assim o tempo só conta com o jogo aberto. Se não souber qual é, escolha Não: dá para fazer isso depois, na página do jogo."))
            await SetGameExecutableAsync(gameId, exe);
        navigation.ShowGame(gameId);
    }

    private async Task SetGameExecutableAsync(Guid gameId, string launcherExe)
    {
        if (dialogs.PickExecutable(Path.GetDirectoryName(launcherExe)) is not { } game) return;
        await using var db = await factory.CreateDbContextAsync();
        var inst = await db.GameInstallations.AsNoTracking().FirstAsync(i => i.GameId == gameId);
        var error = await launchOptions.UpdateAsync(inst.Id, inst.Arguments, inst.WorkingDirectory, inst.RunAsAdmin, game);
        if (error is not null) dialogs.Info("Executável do jogo", error);
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static BitmapSource? LoadIcon(string exe)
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
}
