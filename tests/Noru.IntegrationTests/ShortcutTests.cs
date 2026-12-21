using Microsoft.Extensions.Logging.Abstractions;
using Noru.GameScanner.Library;
using Shouldly;

namespace Noru.IntegrationTests;

/// <summary>Real .lnk files, written by Windows itself, in a temporary folder.</summary>
public sealed class ShortcutTests
{
    private static void CreateShortcut(string path, string target, string arguments = "")
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var link = shell.CreateShortcut(path);
        link.TargetPath = target;
        link.Arguments = arguments;
        link.Save();
    }

    [Fact]
    public async Task Lists_programs_behind_shortcuts_and_adds_two_games_of_one_launcher()
    {
        var (db, _) = await TestDatabase.CreateAsync();
        await using var __ = db;
        var desktop = Directory.CreateDirectory(Path.Combine(db.Root, "desktop")).FullName;
        var menu = Directory.CreateDirectory(Path.Combine(db.Root, "menu", "Silver")).Parent!.FullName;
        var launcher = Path.Combine(db.Root, "launcher.exe");
        File.Copy(Environment.ProcessPath!, launcher); // a real executable
        CreateShortcut(Path.Combine(desktop, "Silver Palace.lnk"), launcher, "--game=silver");
        CreateShortcut(Path.Combine(desktop, "Outro Jogo.lnk"), launcher, "--game=outro");
        CreateShortcut(Path.Combine(menu, "Silver", "Silver Palace.lnk"), launcher, "--game=silver"); // same as the desktop one
        CreateShortcut(Path.Combine(menu, "Silver", "Desinstalar Silver.lnk"), launcher, "/x");
        CreateShortcut(Path.Combine(menu, "Bloco de notas.lnk"), Path.Combine(Environment.SystemDirectory, "notepad.exe"));
        CreateShortcut(Path.Combine(menu, "Apagado.lnk"), Path.Combine(db.Root, "nao-existe.exe"));
        await File.WriteAllTextAsync(Path.Combine(desktop, "Quebrado.lnk"), "x");

        var items = await ShortcutCatalog.LoadAsync([(desktop, true), (menu, false)]);

        items.Select(i => i.Title).ShouldBe(["Outro Jogo", "Silver Palace"]);
        items[1].Target.ShouldBe(launcher, StringCompareShould.IgnoreCase);
        items[1].Arguments.ShouldBe("--game=silver");
        items.ShouldAllBe(i => i.OnDesktop);

        var manager = new LibraryManager(db.Factory, db.Clock, NullLogger<LibraryManager>.Instance);
        foreach (var i in items) (await manager.AddManualExecutableAsync(i.Target, i.Title, i.Arguments, i.WorkingDirectory)).Success.ShouldBeTrue(i.Title);
        (await manager.AddManualExecutableAsync(items[1].Target, "De novo", items[1].Arguments)).Success.ShouldBeFalse();
    }
}
