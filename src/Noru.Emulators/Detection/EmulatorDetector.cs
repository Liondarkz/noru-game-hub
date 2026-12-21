using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using Noru.Emulators.Profiles;

namespace Noru.Emulators.Detection;

public sealed record DetectedEmulator(EmulatorProfile Profile, string ExecutablePath, string? Version);

/// <summary>Where emulators are usually installed. Abstracted so tests do not depend on this machine.</summary>
public interface IEmulatorSearchLocations
{
    /// <summary>Folders checked directly (no recursion): standard install folders and uninstall-registry locations.</summary>
    IEnumerable<string> KnownDirectories();
}

[SupportedOSPlatform("windows")]
public sealed class WindowsEmulatorSearchLocations : IEmulatorSearchLocations
{
    private static readonly string[] FolderNames = ["PCSX2", "Cemu", "RetroArch", "RetroArch-Win64", "Snes9x", "bsnes"];

    public IEnumerable<string> KnownDirectories()
    {
        var bases = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\",
        }.Where(b => !string.IsNullOrEmpty(b));
        foreach (var b in bases)
            foreach (var f in FolderNames) yield return Path.Combine(b, f);

        foreach (var dir in UninstallLocations()) yield return dir;
    }

    /// <summary>Install folders of uninstall entries whose name matches a known emulator (read-only registry access).</summary>
    private static List<string> UninstallLocations()
    {
        var found = new List<string>();
        var roots = new (RegistryKey Hive, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        };
        foreach (var (hive, path) in roots)
        {
            try
            {
                using var key = hive.OpenSubKey(path);
                if (key is null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    using var entry = key.OpenSubKey(name);
                    if (entry?.GetValue("DisplayName") is not string display) continue;
                    if (!EmulatorProfiles.All.Any(p => display.Contains(p.DisplayName, StringComparison.OrdinalIgnoreCase))) continue;
                    if (entry.GetValue("InstallLocation") is string loc && loc.Length > 0) found.Add(loc.Trim('"'));
                    else if (entry.GetValue("DisplayIcon") is string icon && icon.Length > 0)
                    {
                        var exe = icon.Split(',')[0].Trim('"');
                        if (Path.GetDirectoryName(exe) is { Length: > 0 } d) found.Add(d);
                    }
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // unreadable hive: skip
            }
        }
        return found;
    }
}

/// <summary>Finds installed emulators by their executable names. Read-only; never installs or modifies anything.</summary>
public sealed class EmulatorDetector(IEmulatorSearchLocations locations)
{
    public const int UserFolderDepth = 3;

    public IReadOnlyList<DetectedEmulator> Detect(IEnumerable<string> userFolders, CancellationToken ct = default)
    {
        var result = new Dictionary<string, DetectedEmulator>(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in locations.KnownDirectories().Where(Directory.Exists))
        {
            ct.ThrowIfCancellationRequested();
            CheckDirectory(dir, result);
        }
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = UserFolderDepth, IgnoreInaccessible = true };
        foreach (var folder in userFolders.Where(Directory.Exists))
        {
            CheckDirectory(folder, result);
            foreach (var dir in Directory.EnumerateDirectories(folder, "*", options))
            {
                ct.ThrowIfCancellationRequested();
                CheckDirectory(dir, result);
            }
        }
        return [.. result.Values.OrderBy(d => d.Profile.DisplayName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Profile and version for an executable the user picked; null when NORU has no profile for it.</summary>
    public static DetectedEmulator? Identify(string exePath)
    {
        if (!File.Exists(exePath)) return null;
        var profile = EmulatorProfiles.FindByExe(exePath);
        return profile is null ? null : new DetectedEmulator(profile, Path.GetFullPath(exePath), ReadVersion(exePath));
    }

    /// <summary>The file name as stored on disk ("Cemu.exe", not the profile's "cemu.exe").</summary>
    private static string ActualCase(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (dir is null) return path;
        var match = Directory.EnumerateFiles(dir, Path.GetFileName(path)).FirstOrDefault();
        return match is null ? path : Path.Combine(dir, Path.GetFileName(match));
    }

    private static void CheckDirectory(string dir, Dictionary<string, DetectedEmulator> result)
    {
        foreach (var profile in EmulatorProfiles.All)
        {
            // The first matching executable name wins (e.g. pcsx2-qt.exe before pcsx2.exe).
            foreach (var exe in profile.ExeNames)
            {
                var path = Path.Combine(dir, exe);
                if (!File.Exists(path)) continue;
                var full = ActualCase(Path.GetFullPath(path));
                result.TryAdd(full, new DetectedEmulator(profile, full, ReadVersion(full)));
                break;
            }
        }
    }

    public static string? ReadVersion(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            var v = (info.ProductVersion ?? info.FileVersion)?.Trim();
            return string.IsNullOrEmpty(v) ? null : v.Split('+')[0];
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
