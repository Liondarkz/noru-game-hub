namespace Noru.Core.Abstractions;

/// <summary>Resolved locations of NORU user data (installed: %LOCALAPPDATA%\NORU, portable: .\Data).</summary>
public interface IAppPaths
{
    bool IsPortable { get; }
    string DataRoot { get; }
    string DatabasePath { get; }
    string LogsDirectory { get; }
    string ImageCacheDirectory { get; }
    string BackupsDirectory { get; }
}
