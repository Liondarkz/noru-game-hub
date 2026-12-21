using Noru.Core.Scanning;
using Noru.GameScanner.Common;

namespace Noru.GameScanner.Providers;

/// <summary>Steam apps on disk. Known: has a manifest (installed, downloading or updating). Installed: finished, folder present.</summary>
public sealed record SteamAppsSnapshot(IReadOnlySet<string> Installed, IReadOnlySet<string> Known, bool Complete);

/// <summary>
/// Notices, by polling, that Steam finished installing or removed a game. Read-only. Polling instead of file-system
/// watchers: no open handles that would keep an external disk from being ejected. Only manifests whose size or time
/// changed are parsed again, so an idle check just lists the folders.
/// </summary>
public sealed class SteamInstallWatcher(ScanEnvironment env)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, (DateTime Time, long Size, bool Finished)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string>? _baseline;
    private bool _pending;

    /// <summary>Steam ids the library already has. Until this is called nothing is reported.</summary>
    public void Start(IEnumerable<string> knownIds)
    {
        lock (_lock) _baseline = [.. knownIds];
    }

    /// <summary>True when the disk differs from the library in two checks in a row (Steam replaces manifests while writing).</summary>
    public bool Poll()
    {
        var now = Read();
        lock (_lock)
        {
            var changed = now is not null && _baseline is not null &&
                          (now.Installed.Any(id => !_baseline.Contains(id)) || (now.Complete && _baseline.Any(id => !now.Known.Contains(id))));
            var confirmed = changed && _pending;
            _pending = changed;
            return confirmed;
        }
    }

    /// <summary>The library was scanned after this snapshot was taken.</summary>
    public void Accept(SteamAppsSnapshot? scanned)
    {
        if (scanned is null) return;
        lock (_lock)
        {
            if (_baseline is null) return;
            // Without a disconnected library's manifests, keep what was known about its games.
            var kept = scanned.Complete ? _baseline.Where(scanned.Known.Contains) : _baseline;
            _baseline = [.. kept, .. scanned.Installed];
            _pending = false;
        }
    }

    /// <summary>Null when Steam is not installed.</summary>
    public SteamAppsSnapshot? Read()
    {
        if (SteamProvider.FindSteam(env) is not { } steam) return null;
        var installed = new HashSet<string>();
        var known = new HashSet<string>();
        var complete = true;
        foreach (var library in SteamProvider.ReadLibraries(steam, null, null))
        {
            try
            {
                var steamapps = Path.Combine(library, "steamapps");
                foreach (var file in new DirectoryInfo(steamapps).EnumerateFiles("appmanifest_*.acf"))
                {
                    var id = Path.GetFileNameWithoutExtension(file.Name)["appmanifest_".Length..];
                    if (SteamProvider.NonGameAppIds.Contains(id)) continue;
                    known.Add(id);
                    if (IsFinished(file, steamapps)) installed.Add(id);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                complete = false; // disk disconnected
            }
        }
        return new SteamAppsSnapshot(installed, known, complete);
    }

    private bool IsFinished(FileInfo file, string steamapps)
    {
        lock (_lock)
        {
            if (_cache.TryGetValue(file.FullName, out var c) && c.Time == file.LastWriteTimeUtc && c.Size == file.Length) return c.Finished;
        }
        try
        {
            var finished = SteamProvider.ParseManifest(file.FullName, steamapps) is { Confidence: >= ScanThresholds.MinimumConfidence };
            lock (_lock) _cache[file.FullName] = (file.LastWriteTimeUtc, file.Length, finished);
            return finished;
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            return false; // being written: read again next time
        }
    }
}
