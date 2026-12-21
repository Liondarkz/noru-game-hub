using System.Windows;
using Microsoft.Win32;

namespace Noru.App.Services;

/// <summary>Native dialogs (abstracted so view models stay testable).</summary>
public interface IDialogService
{
    bool Confirm(string title, string message);
    void Info(string title, string message);
    string? PickExecutable(string? initialDirectory = null);
    string? PickFolder();
    string? PickImage();
}

public sealed class DialogService : IDialogService
{
    public bool Confirm(string title, string message) =>
        MessageBox.Show(Application.Current.MainWindow, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void Info(string title, string message) =>
        MessageBox.Show(Application.Current.MainWindow, message, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public string? PickExecutable(string? initialDirectory = null)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecione o executável do jogo",
            Filter = "Executáveis (*.exe)|*.exe",
            CheckFileExists = true,
            InitialDirectory = initialDirectory is not null && System.IO.Directory.Exists(initialDirectory) ? initialDirectory : string.Empty,
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickImage()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Selecione uma imagem",
            Filter = "Imagens (*.jpg;*.jpeg;*.png;*.webp)|*.jpg;*.jpeg;*.png;*.webp",
            CheckFileExists = true,
        };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Selecione uma pasta com jogos" };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FolderName : null;
    }
}
