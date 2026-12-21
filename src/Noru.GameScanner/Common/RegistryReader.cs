using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Noru.GameScanner.Common;

public enum RegistryRoot { CurrentUser, LocalMachine }

/// <summary>Read-only registry access (abstracted for tests). NORU never writes to the registry of other launchers.</summary>
public interface IRegistryReader
{
    string? GetString(RegistryRoot root, string keyPath, string valueName);
    IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath);
    IReadOnlyDictionary<string, string> GetStringValues(RegistryRoot root, string keyPath);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryReader : IRegistryReader
{
    private static RegistryKey? Open(RegistryRoot root, string keyPath)
    {
        var hive = root == RegistryRoot.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine;
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return baseKey.OpenSubKey(keyPath, writable: false);
    }

    public string? GetString(RegistryRoot root, string keyPath, string valueName)
    {
        using var key = Open(root, keyPath);
        return key?.GetValue(valueName)?.ToString();
    }

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath)
    {
        using var key = Open(root, keyPath);
        return key?.GetSubKeyNames() ?? [];
    }

    public IReadOnlyDictionary<string, string> GetStringValues(RegistryRoot root, string keyPath)
    {
        using var key = Open(root, keyPath);
        if (key is null) return new Dictionary<string, string>();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in key.GetValueNames())
        {
            if (key.GetValue(name) is { } v && v is string or int or long) result[name] = v.ToString()!;
        }
        return result;
    }
}

/// <summary>Machine locations providers read from; overridable in tests.</summary>
public sealed class ScanEnvironment
{
    public required IRegistryReader Registry { get; init; }
    public string ProgramData { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
}
