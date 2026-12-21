using Noru.GameScanner.Common;

namespace Noru.UnitTests.Scanner;

/// <summary>In-memory registry: keys are "HKLM\path" / "HKCU\path" (case-insensitive).</summary>
internal sealed class FakeRegistry : IRegistryReader
{
    private readonly Dictionary<string, Dictionary<string, string>> _keys = new(StringComparer.OrdinalIgnoreCase);

    public FakeRegistry Set(RegistryRoot root, string path, string name, string value)
    {
        var key = Key(root, path);
        if (!_keys.TryGetValue(key, out var values)) _keys[key] = values = new(StringComparer.OrdinalIgnoreCase);
        values[name] = value;
        return this;
    }

    public FakeRegistry AddKey(RegistryRoot root, string path)
    {
        _keys.TryAdd(Key(root, path), new(StringComparer.OrdinalIgnoreCase));
        return this;
    }

    private static string Key(RegistryRoot root, string path) => (root == RegistryRoot.LocalMachine ? "HKLM\\" : "HKCU\\") + path.TrimEnd('\\');

    public string? GetString(RegistryRoot root, string keyPath, string valueName) =>
        _keys.TryGetValue(Key(root, keyPath), out var v) && v.TryGetValue(valueName, out var s) ? s : null;

    public IReadOnlyList<string> GetSubKeyNames(RegistryRoot root, string keyPath)
    {
        var prefix = Key(root, keyPath) + "\\";
        return _keys.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(k => k[prefix.Length..].Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public IReadOnlyDictionary<string, string> GetStringValues(RegistryRoot root, string keyPath) =>
        _keys.TryGetValue(Key(root, keyPath), out var v) ? v : new Dictionary<string, string>();
}

/// <summary>Temp folder deleted at the end of the test.</summary>
internal sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "noru-ut", Guid.NewGuid().ToString("N"));

    public TempDir() => Directory.CreateDirectory(Path);

    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public string Write(string relative, string content)
    {
        var full = Combine(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    /// <summary>Copies a real PE executable (this test host) to simulate a game binary.</summary>
    public string CopyExe(string relative)
    {
        var full = Combine(relative);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.Copy(Environment.ProcessPath!, full);
        return full;
    }

    public void Dispose()
    {
        try { Directory.Delete(Path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
