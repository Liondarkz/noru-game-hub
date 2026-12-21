using CommunityToolkit.Mvvm.ComponentModel;

namespace Noru.App.ViewModels;

public abstract partial class PageViewModel : ObservableObject
{
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial string? ErrorMessage { get; set; }

    public abstract string Title { get; }

    public virtual Task LoadAsync(CancellationToken ct) => Task.CompletedTask;
}
