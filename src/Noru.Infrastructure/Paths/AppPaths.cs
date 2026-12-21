using Noru.Core.Abstractions;

namespace Noru.Infrastructure.Paths;

/// <summary>
/// Installed mode: %LOCALAPPDATA%\NORU. Portable mode: a "portable.flag" file next to the executable
/// switches everything to .\Data. Data never lives inside the install folder (survives updates).
/// </summary>
public sealed class AppPaths : IAppPaths
{
    public const string PortableFlagFileName = "portable.flag";
    /// <summary>Overrides the data root (used by automated UI tests so they never touch real user data).</summary>
    public const string DataRootEnvironmentVariable = "NORU_DATA_ROOT";

    public AppPaths(string? baseDirectory = null, string? localAppData = null)
    {
        var baseDir = baseDirectory ?? AppContext.BaseDirectory;
        IsPortable = File.Exists(Path.Combine(baseDir, PortableFlagFileName));
        var overrideRoot = Environment.GetEnvironmentVariable(DataRootEnvironmentVariable);
        DataRoot = !string.IsNullOrWhiteSpace(overrideRoot) ? Path.GetFullPath(overrideRoot)
            : IsPortable
            ? Path.Combine(baseDir, "Data")
            : Path.Combine(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NORU");
        DatabasePath = Path.Combine(DataRoot, "noru.db");
        LogsDirectory = Path.Combine(DataRoot, "logs");
        ImageCacheDirectory = Path.Combine(DataRoot, "cache", "images");
        BackupsDirectory = Path.Combine(DataRoot, "backups");
    }

    public bool IsPortable { get; }
    public string DataRoot { get; }
    public string DatabasePath { get; }
    public string LogsDirectory { get; }
    public string ImageCacheDirectory { get; }
    public string BackupsDirectory { get; }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(ImageCacheDirectory);
        Directory.CreateDirectory(BackupsDirectory);
    }
}
