using System.Diagnostics;
using System.Net.NetworkInformation;
using Microsoft.Win32;

namespace Noru.Streaming.Sunshine;

public sealed record SunshineInstall(string Directory, string? Version, bool ServiceExists, bool ServiceAutoStart)
{
    public string ConfigDirectory => Path.Combine(Directory, "config");
    public string LogPath => Path.Combine(ConfigDirectory, "sunshine.log");
    public string ConfPath => Path.Combine(ConfigDirectory, "sunshine.conf");
}

/// <summary>What the PC has installed and running. Everything here is read-only except <see cref="StartService"/>,
/// which only runs on an explicit user click and asks Windows for administrator permission (UAC).</summary>
public interface ISunshineHost
{
    SunshineInstall? Find();
    bool IsRunning();
    bool IsWebUiListening(int port);
    bool IsProcessRunning(string processName);
    /// <summary>Starts the Sunshine service through the UAC prompt. Returns false if the user declined.</summary>
    bool StartService();
}

public sealed class WindowsSunshineHost : ISunshineHost
{
    public const string ServiceName = "SunshineService";
    private const int ErrorCancelled = 1223;

    public SunshineInstall? Find()
    {
        string? dir = null, version = null;
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if (uninstall is null) continue;
            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var key = uninstall.OpenSubKey(name);
                if (!string.Equals(key?.GetValue("DisplayName") as string, "Sunshine", StringComparison.OrdinalIgnoreCase)) continue;
                dir = (key!.GetValue("InstallLocation") as string)?.Trim().Trim('"');
                version = key.GetValue("DisplayVersion") as string;
                break;
            }
            if (dir is not null) break;
        }
        if (string.IsNullOrWhiteSpace(dir) || !File.Exists(Path.Combine(dir, "sunshine.exe")))
        {
            var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sunshine");
            if (!File.Exists(Path.Combine(fallback, "sunshine.exe"))) return null;
            dir = fallback;
        }

        using var service = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{ServiceName}");
        var start = service?.GetValue("Start") as int?;
        return new SunshineInstall(Path.TrimEndingDirectorySeparator(dir), version, service is not null, start == 2);
    }

    public bool IsRunning() => IsProcessRunning("sunshine");

    public bool IsProcessRunning(string processName)
    {
        var processes = Process.GetProcessesByName(processName);
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    public bool IsWebUiListening(int port) =>
        IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(e => e.Port == port);

    public bool StartService()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("sc.exe", $"start {ServiceName}")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            p?.WaitForExit(15000);
            return p is not null;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
    }
}
