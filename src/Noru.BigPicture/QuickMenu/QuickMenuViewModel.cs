using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Noru.BigPicture.Input;

namespace Noru.BigPicture.QuickMenu;

public sealed partial class QuickMenuItem(string text, string? detail, Func<Task> run, string? id = null) : ObservableObject
{
    public string Text { get; } = text;
    public string? Detail { get; } = detail;
    public string Id { get; } = "quick-" + (id ?? "item");
    public Func<Task> Run { get; } = run;
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>The menu that opens over anything with the controller, so a problem on the TV can be solved without going to the PC.
/// It closes a program only after the user confirms, and by force only after a second confirmation.</summary>
public sealed partial class QuickMenuViewModel(IWindowControl windows, GamepadService gamepad, Func<Task> openBigPicture) : ObservableObject
{
    private OpenWindow? _previous;
    private bool _onMain;
    private int _visit;

    /// <summary>How long a program gets to close before the menu offers to force it.</summary>
    public TimeSpan CloseWait { get; init; } = TimeSpan.FromSeconds(6);

    public ObservableCollection<QuickMenuItem> Items { get; } = [];
    [ObservableProperty] public partial string Title { get; set; } = string.Empty;
    [ObservableProperty] public partial string? Message { get; set; }

    /// <summary>Hide the menu.</summary>
    public event EventHandler? Dismissed;

    /// <summary>Call before the menu takes the focus: remembers what was in front.</summary>
    public void Open()
    {
        _visit++;
        _previous = windows.Foreground();
        Message = null;
        ShowMain();
    }

    /// <summary>The menu is gone (chosen, or another window came to the front): whatever was pending no longer changes the screen.</summary>
    public void Left() => _visit++;

    public void Handle(PadAction action)
    {
        switch (action)
        {
            case PadAction.Up: Move(-1); break;
            case PadAction.Down: Move(1); break;
            case PadAction.Confirm: _ = Items.FirstOrDefault(i => i.IsSelected)?.Run(); break;
            case PadAction.Back:
                if (_onMain) _ = ReturnAsync();
                else { Message = null; ShowMain(); }
                break;
        }
    }

    public void Select(QuickMenuItem item)
    {
        foreach (var i in Items) i.IsSelected = ReferenceEquals(i, item);
    }

    private void Move(int step)
    {
        if (Items.Count == 0) return;
        var at = Items.ToList().FindIndex(i => i.IsSelected);
        Select(Items[(at + step + Items.Count) % Items.Count]);
    }

    private void Show(string title, bool main, params QuickMenuItem[] items)
    {
        _onMain = main;
        Title = title;
        Items.Clear();
        foreach (var i in items) Items.Add(i);
        Select(Items[0]);
    }

    private void ShowMain()
    {
        if (_previous is { } p && !windows.IsOpen(p)) _previous = null;
        var items = new List<QuickMenuItem>
        {
            _previous is { } w ? new("Voltar", Short(w.Title), ReturnAsync, "return") : new("Voltar", null, ReturnAsync, "return"),
            new("Ir para o Big Picture", "O jogo continua aberto", BigPictureAsync, "bigpicture"),
            new("Trocar de janela", "Mostra os programas abertos no PC", () => { ShowWindows(); return Task.CompletedTask; }, "windows"),
            gamepad.MouseMode
                ? new("Desligar o mouse pelo controle", null, () => SetMouseAsync(false), "mouse")
                : new("Usar o controle como mouse", "Analógico direito move · A clica · B é o botão direito · analógico esquerdo rola a página", () => SetMouseAsync(true), "mouse"),
        };
        if (_previous is { } c) items.Add(new($"Fechar {Short(c.Title)}", "Para quando o jogo ou programa travar", () => { AskClose(c); return Task.CompletedTask; }, "close"));
        Show("Menu do NORU", true, [.. items]);
    }

    private void ShowWindows()
    {
        Message = null;
        var open = windows.List();
        if (open.Count == 0) { Message = "Nenhum outro programa aberto."; return; }
        Show("Trocar de janela", false, [.. open.Select(w => new QuickMenuItem(Short(w.Title), w.ProcessName, () => SwitchAsync(w), "window"))]);
    }

    private Task SwitchAsync(OpenWindow window)
    {
        if (windows.BringToFront(window)) Dismiss();
        else Message = $"O Windows não deixou abrir {Short(window.Title)}.";
        return Task.CompletedTask;
    }

    private Task ReturnAsync()
    {
        if (_previous is { } p) windows.BringToFront(p);
        Dismiss();
        return Task.CompletedTask;
    }

    private async Task BigPictureAsync()
    {
        await openBigPicture();
        Dismiss();
    }

    private Task SetMouseAsync(bool on)
    {
        gamepad.MouseMode = on;
        return ReturnAsync();
    }

    private void AskClose(OpenWindow window)
    {
        Message = "O que não foi salvo pode ser perdido.";
        Show($"Fechar {Short(window.Title)}?", false,
            new("Não, voltar ao menu", null, BackAsync, "no"),
            new("Sim, fechar", null, () => CloseAsync(window), "yes"));
    }

    private Task BackAsync()
    {
        Message = null;
        ShowMain();
        return Task.CompletedTask;
    }

    private async Task CloseAsync(OpenWindow window)
    {
        var name = Short(window.Title);
        var visit = _visit;
        var request = windows.RequestClose(window);
        if (request == WindowRequest.Done)
        {
            Message = null;
            Show($"Fechando {name}…", false, new QuickMenuItem("Voltar ao menu", null, BackAsync, "no"));
            var screen = Items[0];
            for (var waited = TimeSpan.Zero; waited < CloseWait && windows.IsOpen(window); waited += TimeSpan.FromMilliseconds(200))
                await Task.Delay(200);
            if (visit != _visit || Items.Count == 0 || !ReferenceEquals(Items[0], screen)) return; // the user moved on
        }
        if (!windows.IsOpen(window))
        {
            ShowMain();
            Message = $"{name} foi fechado.";
        }
        else if (windows.CanForce(window))
        {
            Message = "Ele pode estar travado ou perguntando se você quer salvar. Forçar perde o que não foi salvo.";
            Show($"{name} não fechou", false,
                new("Ver o que ele está mostrando", null, () => SwitchAsync(window), "look"),
                new("Forçar o fechamento", null, () => ForceAsync(window), "force"),
                new("Voltar ao menu", null, BackAsync, "no"));
        }
        else
        {
            ShowMain();
            Message = $"{name} não fechou, e o NORU não força o fechamento deste programa.";
        }
    }

    private async Task ForceAsync(OpenWindow window)
    {
        var name = Short(window.Title);
        var visit = _visit;
        var result = windows.ForceClose(window);
        for (var i = 0; i < 15 && result == WindowRequest.Done && windows.IsOpen(window); i++) await Task.Delay(200);
        if (visit != _visit) return;
        ShowMain();
        Message = !windows.IsOpen(window) ? $"{name} foi fechado."
            : result == WindowRequest.Denied ? $"O Windows não deixou fechar {name}: ele roda como administrador. Use o mouse do Moonlight."
            : $"{name} ainda está fechando.";
    }

    private void Dismiss() => Dismissed?.Invoke(this, EventArgs.Empty);

    private static string Short(string title) => title.Length <= 42 ? title : title[..41].TrimEnd() + "…";
}
