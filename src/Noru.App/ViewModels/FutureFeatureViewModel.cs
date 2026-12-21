namespace Noru.App.ViewModels;

/// <summary>Honest placeholder for a section delivered in a later phase. Shows no simulated data.</summary>
public sealed class FutureFeatureViewModel(string title, string icon, int phase, string description) : PageViewModel
{
    public override string Title { get; } = title;
    public string Icon { get; } = icon;
    public string PhaseText { get; } = $"Disponível na Fase {phase}";
    public string Description { get; } = description;
}
