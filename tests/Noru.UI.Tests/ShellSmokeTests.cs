using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using Shouldly;

namespace Noru.UI.Tests;

/// <summary>Launches the real built app against a temporary data folder (NORU_DATA_ROOT) and navigates.</summary>
public sealed class ShellSmokeTests : IDisposable
{
    private readonly string _dataRoot = Path.Combine(Path.GetTempPath(), "noru-ui", Guid.NewGuid().ToString("N"));

    private static string FindAppExe()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "NORU.sln"))) dir = dir.Parent;
        dir.ShouldNotBeNull("solution root not found");
        var exe = Directory.GetFiles(Path.Combine(dir.FullName, "src", "Noru.App", "bin"), "NoruGameHub.exe", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        exe.ShouldNotBeNull("build src/Noru.App first");
        return exe;
    }

    [Fact]
    public void App_starts_navigates_and_persists_settings()
    {
        var exe = FindAppExe();
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        psi.Environment["NORU_DATA_ROOT"] = _dataRoot;

        using var app = Application.Launch(psi);
        using var automation = new UIA3Automation();
        try
        {
            var window = Retry.WhileNull(() => app.GetMainWindow(automation, TimeSpan.FromSeconds(2)), TimeSpan.FromSeconds(30)).Result;
            window.ShouldNotBeNull();
            window.Title.ShouldBe("NORU GAME HUB");

            Click(window, "nav-library");
            Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("library-search")), TimeSpan.FromSeconds(20)).Result.ShouldNotBeNull();

            Click(window, "nav-emulators");
            Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("emu-detect")), TimeSpan.FromSeconds(20)).Result.ShouldNotBeNull();

            Click(window, "nav-tv");
            Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("tv-diagnose")), TimeSpan.FromSeconds(20)).Result.ShouldNotBeNull();
            window.FindFirstDescendant(cf => cf.ByAutomationId("tv-sunshine-status")).ShouldNotBeNull();

            Click(window, "nav-settings");
            var save = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("settings-save")), TimeSpan.FromSeconds(20)).Result;
            save.ShouldNotBeNull();
            save.AsButton().Invoke();
            var status = Retry.WhileNull(() =>
            {
                var el = window.FindFirstDescendant(cf => cf.ByAutomationId("settings-status"));
                return el is not null && el.Name.StartsWith("Configurações salvas", StringComparison.Ordinal) ? el : null;
            }, TimeSpan.FromSeconds(20)).Result;
            status.ShouldNotBeNull();

            var notify = window.FindFirstDescendant(cf => cf.ByAutomationId("settings-notify-updates"));
            notify.ShouldNotBeNull();
            notify.AsCheckBox().IsChecked.ShouldBe(true);

            // The opening is off by default; the preview covers the window and leaves by itself.
            var showIntro = window.FindFirstDescendant(cf => cf.ByAutomationId("settings-show-intro"));
            showIntro.ShouldNotBeNull();
            showIntro.AsCheckBox().IsChecked.ShouldBe(false);
            window.FindFirstDescendant(cf => cf.ByAutomationId("intro")).ShouldBeNull();
            Click(window, "settings-preview-intro");
            Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("intro")), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(50)).Result.ShouldNotBeNull();
            Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("intro")) is null, TimeSpan.FromSeconds(10)).Result.ShouldBeTrue();
        }
        finally
        {
            app.Close();
            if (!app.HasExited) app.Kill();
        }

        File.Exists(Path.Combine(_dataRoot, "noru.db")).ShouldBeTrue();
        Directory.GetFiles(Path.Combine(_dataRoot, "logs"), "noru-*.jsonl").ShouldNotBeEmpty();
    }

    [Fact]
    public void Big_picture_opens_from_the_command_line_and_returns_to_the_main_window()
    {
        var exe = FindAppExe();
        var psi = new ProcessStartInfo(exe, "--bigpicture") { UseShellExecute = false };
        psi.Environment["NORU_DATA_ROOT"] = _dataRoot;

        using var app = Application.Launch(psi);
        using var automation = new UIA3Automation();
        try
        {
            var bp = Retry.WhileNull(() => app.GetAllTopLevelWindows(automation).FirstOrDefault(w => w.AutomationId == "bp-window"), TimeSpan.FromSeconds(30)).Result;
            bp.ShouldNotBeNull("Big Picture window did not open");
            bp.FindFirstDescendant(cf => cf.ByAutomationId("bp-controller")).ShouldNotBeNull();
            bp.FindFirstDescendant(cf => cf.ByAutomationId("bp-home")).ShouldNotBeNull();

            // Sections: go to the controller page and check the remappable actions are listed.
            var sections = bp.FindAllDescendants(cf => cf.ByAutomationId("bp-section"));
            sections.Select(s => s.Name).ShouldContain("Controle");
            sections.First(s => s.Name == "Controle").AsButton().Invoke();
            Retry.WhileFalse(() => bp.FindAllDescendants(cf => cf.ByAutomationId("bp-map")).Length == 8, TimeSpan.FromSeconds(10)).Result.ShouldBeTrue();

            bp.Patterns.Window.Pattern.Close();
            var main = Retry.WhileNull(() =>
            {
                // Process.MainWindowHandle may still point at the closed Big Picture window: search the top-level windows.
                var all = app.GetAllTopLevelWindows(automation);
                return all.Any(w => w.AutomationId == "bp-window") ? null : all.FirstOrDefault(w => w.Title == "NORU GAME HUB");
            }, TimeSpan.FromSeconds(20)).Result;
            main.ShouldNotBeNull("main window not shown after leaving Big Picture");
            app.HasExited.ShouldBeFalse();
        }
        finally
        {
            app.Close();
            if (!app.HasExited) app.Kill();
        }
    }

    [Fact]
    public void Closing_to_the_tray_keeps_NORU_open_and_it_comes_back()
    {
        var exe = FindAppExe();
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        psi.Environment["NORU_DATA_ROOT"] = _dataRoot;
        using var app = Application.Launch(psi);
        using var automation = new UIA3Automation();
        Window? Main() => app.GetAllTopLevelWindows(automation).FirstOrDefault(w => w.Title == "NORU GAME HUB");
        try
        {
            var window = Retry.WhileNull(Main, TimeSpan.FromSeconds(30)).Result;
            window.ShouldNotBeNull();

            Click(window, "nav-library");
            Click(window, "library-add");
            Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("add-pick")), TimeSpan.FromSeconds(20)).Result.ShouldNotBeNull();

            Click(window, "nav-settings");
            var tray = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId("settings-tray-close")), TimeSpan.FromSeconds(20)).Result;
            tray.ShouldNotBeNull();
            tray.AsCheckBox().IsChecked.ShouldBe(false); // off until the user turns it on
            tray.AsCheckBox().IsChecked = true;
            Click(window, "settings-save");
            Retry.WhileFalse(() => window.FindFirstDescendant(cf => cf.ByAutomationId("settings-status"))?.Name.StartsWith("Configurações salvas", StringComparison.Ordinal) == true,
                TimeSpan.FromSeconds(20)).Result.ShouldBeTrue();

            window.Patterns.Window.Pattern.Close();
            Retry.WhileFalse(() => Main() is null, TimeSpan.FromSeconds(10)).Result.ShouldBeTrue("the window should be hidden");
            app.HasExited.ShouldBeFalse();

            using var second = Process.Start(psi); // opening NORU again shows the one in the tray
            Retry.WhileNull(Main, TimeSpan.FromSeconds(20)).Result.ShouldNotBeNull();
            app.HasExited.ShouldBeFalse();
        }
        finally
        {
            if (!app.HasExited) app.Kill();
        }
    }

    private static void Click(Window window, string automationId)
    {
        var el = Retry.WhileNull(() => window.FindFirstDescendant(cf => cf.ByAutomationId(automationId)), TimeSpan.FromSeconds(20)).Result;
        el.ShouldNotBeNull($"{automationId} not found");
        // UI Automation patterns instead of a real mouse click: independent of window position, focus and the user's mouse.
        if (el.Patterns.SelectionItem.TryGetPattern(out var selection)) selection.Select();
        else if (el.Patterns.Invoke.TryGetPattern(out var invoke)) invoke.Invoke();
        else el.Click();
    }

    public void Dispose()
    {
        Thread.Sleep(500);
        try { Directory.Delete(_dataRoot, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
