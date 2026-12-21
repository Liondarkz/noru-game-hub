using CommunityToolkit.Mvvm.Input;
using Noru.App.Services;

namespace Noru.App.ViewModels;

/// <summary>What changed in the new version and the button that installs it.</summary>
public sealed partial class UpdateViewModel(UpdateMonitor updates, INavigationService navigation) : PageViewModel
{
    public override string Title => "Atualização";
    public UpdateMonitor Updates { get; } = updates;

    [RelayCommand]
    private void Later()
    {
        Updates.DismissCommand.Execute(null);
        navigation.GoBack();
    }
}
