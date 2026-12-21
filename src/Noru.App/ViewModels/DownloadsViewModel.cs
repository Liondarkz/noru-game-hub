using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Noru.App.Services;

namespace Noru.App.ViewModels;

/// <summary>Downloads page: real state of the cover/metadata queue for this session.</summary>
public sealed partial class DownloadsViewModel(DownloadsMonitor monitor, INavigationService navigation) : PageViewModel
{
    public override string Title => "Downloads";
    public DownloadsMonitor Monitor => monitor;
    public ObservableCollection<DownloadItemVm> Items => monitor.Items;

    [ObservableProperty] public partial string? Message { get; set; }

    [RelayCommand]
    private async Task FetchMissingAsync()
    {
        var n = await monitor.Manager.EnqueueMissingAsync();
        Message = n == 0 ? "Todos os jogos já tiveram capas e informações buscadas." : $"{n} jogo(s) adicionados à fila.";
    }

    [RelayCommand]
    private void OpenGame(DownloadItemVm? item)
    {
        if (item is not null) navigation.ShowGame(item.Item.GameId);
    }
}
