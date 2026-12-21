using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

public sealed record UninstallEntry(string KeyName, string DisplayName, string? Publisher, string? InstallLocation, string? DisplayIcon, string SourcePath);

/// <summary>Reads Windows "Programs and Features" entries (64-bit, 32-bit and per-user).</summary>
public static class UninstallRegistry
{
    private static readonly (RegistryRoot Root, string Path)[] Locations =
    [
        (RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryRoot.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall"),
    ];

    public static IEnumerable<UninstallEntry> Read(IRegistryReader registry)
    {
        foreach (var (root, path) in Locations)
        {
            foreach (var sub in registry.GetSubKeyNames(root, path))
            {
                var v = registry.GetStringValues(root, $@"{path}\{sub}");
                if (!v.TryGetValue("DisplayName", out var name) || string.IsNullOrWhiteSpace(name)) continue;
                var hive = root == RegistryRoot.LocalMachine ? "HKLM" : "HKCU";
                yield return new UninstallEntry(sub, name, v.GetValueOrDefault("Publisher"), v.GetValueOrDefault("InstallLocation"),
                    v.GetValueOrDefault("DisplayIcon"), $@"{hive}\{path}\{sub}");
            }
        }
    }
}
