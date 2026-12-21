using Noru.Core.Scanning;

namespace Noru.Launcher;

public enum LaunchKind { Uri, Executable, PackagedApp }

/// <summary>How to start one installation. Built from data the scanner (or the user) recorded.</summary>
public sealed record LaunchPlan(LaunchKind Kind, string Target, string? Arguments = null, string? WorkingDirectory = null, bool RunAsAdmin = false);

public static class LaunchPlanner
{
    /// <summary>URI schemes NORU hands to Windows. Anything else is refused (no arbitrary shell execution).</summary>
    public static readonly IReadOnlySet<string> AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "steam", "com.epicgames.launcher", "uplay", "goggalaxy", "origin2", "battlenet",
    };

    private const string PackagedPrefix = @"shell:AppsFolder\";

    /// <summary>
    /// Official launcher URIs first (they handle updates, sign-in and DRM the supported way), then the packaged-app
    /// activation for Store/Xbox games, then the executable recorded for the installation.
    /// </summary>
    public static LaunchPlan? Create(string? launchUri, string? executablePath, string? arguments, string? workingDirectory, bool runAsAdmin, out string? error)
    {
        error = null;
        if (!string.IsNullOrWhiteSpace(launchUri))
        {
            if (launchUri.StartsWith(PackagedPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var aumid = launchUri[PackagedPrefix.Length..].Trim();
                if (aumid.Contains('!', StringComparison.Ordinal)) return new LaunchPlan(LaunchKind.PackagedApp, aumid);
                error = "Identificador do app da Microsoft Store inválido.";
                return null;
            }
            if (Uri.TryCreate(launchUri, UriKind.Absolute, out var uri) && AllowedSchemes.Contains(uri.Scheme))
                return new LaunchPlan(LaunchKind.Uri, launchUri);
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                error = "Forma de inicialização não suportada.";
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(executablePath))
        {
            error = "Esta instalação não tem executável nem comando de inicialização. Use \"Corrigir caminho…\".";
            return null;
        }
        var exe = PathNormalizer.Clean(executablePath)!;
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            error = "O caminho de inicialização não é um executável (.exe).";
            return null;
        }
        var dir = string.IsNullOrWhiteSpace(workingDirectory) ? Path.GetDirectoryName(exe) : PathNormalizer.Clean(workingDirectory);
        return new LaunchPlan(LaunchKind.Executable, exe, string.IsNullOrWhiteSpace(arguments) ? null : arguments.Trim(), dir, runAsAdmin);
    }
}
