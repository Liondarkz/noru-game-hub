using System.Runtime.Versioning;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Noru.Core.Scanning;

namespace Noru.GameScanner.Providers;

public sealed record PackagedApp(string PackageFamilyName, string DisplayName, string InstallPath, string AppUserModelId);

/// <summary>Lists packaged apps of the current user (abstracted for tests).</summary>
public interface IPackagedAppSource
{
    Task<IReadOnlyList<PackagedApp>> GetAppsAsync(CancellationToken ct);
}

[SupportedOSPlatform("windows10.0.19041.0")]
public sealed class WindowsPackagedAppSource(ILogger<WindowsPackagedAppSource> logger) : IPackagedAppSource
{
    public async Task<IReadOnlyList<PackagedApp>> GetAppsAsync(CancellationToken ct)
    {
        var result = new List<PackagedApp>();
        var manager = new Windows.Management.Deployment.PackageManager();
        foreach (var package in manager.FindPackagesForUser(string.Empty))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (package.IsFramework || package.IsResourcePackage) continue;
                var path = package.InstalledPath;
                // Only game packages carry a MicrosoftGame.config (cheap filter before enumerating app entries).
                if (string.IsNullOrEmpty(path) || !File.Exists(Path.Combine(path, "MicrosoftGame.config"))) continue;
                foreach (var entry in await package.GetAppListEntriesAsync())
                {
                    result.Add(new PackagedApp(package.Id.FamilyName, entry.DisplayInfo.DisplayName, path, entry.AppUserModelId));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Runtime.InteropServices.COMException)
            {
                logger.LogDebug(ex, "Skipping package {Package}", package.Id.FullName);
            }
        }
        return result;
    }
}

/// <summary>Xbox / Microsoft Store games: packages with MicrosoftGame.config. Launch via shell:AppsFolder\{AUMID}.</summary>
public sealed class XboxProvider(IPackagedAppSource source, ILogger<XboxProvider> logger) : IGameLibraryProvider
{
    public string PlatformKey => "xbox";

    public async Task<ProviderScanResult> ScanAsync(ScanRequest request, CancellationToken ct)
    {
        IReadOnlyList<PackagedApp> apps;
        try
        {
            apps = await source.GetAppsAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not enumerate packaged apps");
            return ProviderScanResult.Failed(PlatformKey, "Não foi possível listar os jogos da Xbox/Microsoft Store.");
        }

        var games = apps
            .GroupBy(a => a.PackageFamilyName)
            .Select(g => g.First()) // one game per package (first app entry is the game)
            .Select(a => new DiscoveredGame
            {
                PlatformKey = PlatformKey,
                ExternalId = a.PackageFamilyName,
                Title = GetTitle(a),
                InstallPath = ContentFolderFor(a) ?? a.InstallPath,
                LaunchUri = $@"shell:AppsFolder\{a.AppUserModelId}",
                Confidence = 1.0,
                SourcePath = Path.Combine(a.InstallPath, "MicrosoftGame.config"),
            })
            .ToList();
        return new ProviderScanResult(PlatformKey, true, true, games, []);
    }

    private static string GetTitle(PackagedApp app)
    {
        if (!string.IsNullOrWhiteSpace(app.DisplayName) && !app.DisplayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            return app.DisplayName;
        try
        {
            var doc = XDocument.Load(Path.Combine(app.InstallPath, "MicrosoftGame.config"));
            var name = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals")?.Attribute("DefaultDisplayName")?.Value;
            if (!string.IsNullOrWhiteSpace(name) && !name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) return name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
        return app.PackageFamilyName.Split('_')[0];
    }

    /// <summary>
    /// Store games installed through the Xbox app keep their files in "XboxGames\{name}\Content" (mounted into
    /// WindowsApps). That folder is where game processes run from, so it is the useful install path.
    /// </summary>
    private static string? ContentFolderFor(PackagedApp app)
    {
        foreach (var drive in DriveInfo.GetDrives().Where(d => d is { DriveType: DriveType.Fixed, IsReady: true }))
        {
            var xboxGames = Path.Combine(drive.RootDirectory.FullName, "XboxGames");
            if (!Directory.Exists(xboxGames)) continue;
            foreach (var dir in Directory.EnumerateDirectories(xboxGames))
            {
                var content = Path.Combine(dir, "Content");
                if (!Directory.Exists(content)) continue;
                if (string.Equals(Path.GetFileName(dir), GetTitle(app), StringComparison.OrdinalIgnoreCase)) return content;
            }
        }
        return null;
    }
}
