using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Noru.Launcher.Platform;

public sealed record RunningProcess(int Pid, string Name, string? ImagePath);

/// <summary>Starts things. Returns the started process id when Windows reports one (URIs don't).</summary>
public interface IProcessLauncher
{
    int? Start(LaunchPlan plan);
}

/// <summary>Read-only view of running processes plus "bring to front".</summary>
public interface IProcessInspector
{
    IReadOnlyList<RunningProcess> Snapshot();
    bool BringToFront(IEnumerable<int> pids);
}

/// <summary>Steam's own "game running" flag (HKCU\Software\Valve\Steam\RunningAppID).</summary>
public interface ISteamRunningSignal
{
    int? RunningAppId();
}

[SupportedOSPlatform("windows")]
public sealed partial class WindowsProcessLauncher : IProcessLauncher
{
    public int? Start(LaunchPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        switch (plan.Kind)
        {
            case LaunchKind.Uri:
                using (Process.Start(new ProcessStartInfo(plan.Target) { UseShellExecute = true })) return null;
            case LaunchKind.PackagedApp:
                return (int)PackagedApps.Activate(plan.Target);
            default:
                if (!File.Exists(plan.Target)) throw new FileNotFoundException("Executável não encontrado.", plan.Target);
                var info = new ProcessStartInfo(plan.Target)
                {
                    WorkingDirectory = plan.WorkingDirectory is { } wd && Directory.Exists(wd) ? wd : Path.GetDirectoryName(plan.Target)!,
                    Arguments = plan.Arguments ?? string.Empty,
                    // Elevation only when the user ticked "executar como administrador": Windows shows its own UAC prompt.
                    UseShellExecute = plan.RunAsAdmin,
                    Verb = plan.RunAsAdmin ? "runas" : string.Empty,
                };
                try
                {
                    using (var p = Process.Start(info)) return p?.Id;
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorElevationRequired && !info.UseShellExecute)
                {
                    // The executable asks for elevation (its manifest or Windows' "Run as administrator" compatibility
                    // setting, e.g. the Riot Client). Start it the way a double-click does: Windows shows its own UAC
                    // prompt and the user decides. NORU never changes that setting nor elevates itself.
                    info.UseShellExecute = true;
                    using (var p = Process.Start(info)) return p?.Id;
                }
        }
    }

    /// <summary>ERROR_ELEVATION_REQUIRED from CreateProcess.</summary>
    public const int ErrorElevationRequired = 740;
}

[SupportedOSPlatform("windows")]
internal static class PackagedApps
{
    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId, [MarshalAs(UnmanagedType.LPWStr)] string? arguments, int options, out uint processId);
    }

    private static readonly Guid ClsId = new("45BA127D-10A8-46EA-8AB7-56EA9078943C");

    /// <summary>Official Windows mechanism to start a Store/Xbox app by its AppUserModelId.</summary>
    public static uint Activate(string aumid)
    {
        var type = Type.GetTypeFromCLSID(ClsId, throwOnError: true)!;
        var manager = (IApplicationActivationManager)Activator.CreateInstance(type)!;
        try
        {
            var hr = manager.ActivateApplication(aumid, null, 0, out var pid);
            Marshal.ThrowExceptionForHR(hr);
            return pid;
        }
        finally
        {
            Marshal.ReleaseComObject(manager);
        }
    }
}

[SupportedOSPlatform("windows")]
public sealed partial class WindowsProcessInspector : IProcessInspector
{
    private const uint ProcessQueryLimitedInformation = 0x1000;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] buffer, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint hwnd, int cmd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsIconic(nint hwnd);

    public IReadOnlyList<RunningProcess> Snapshot()
    {
        var list = new List<RunningProcess>();
        var buffer = new char[1024];
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                string? path = null;
                var h = OpenProcess(ProcessQueryLimitedInformation, false, p.Id);
                if (h != 0)
                {
                    try
                    {
                        var size = (uint)buffer.Length;
                        if (QueryFullProcessImageName(h, 0, buffer, ref size)) path = new string(buffer, 0, (int)size);
                    }
                    finally
                    {
                        CloseHandle(h);
                    }
                }
                list.Add(new RunningProcess(p.Id, p.ProcessName, path));
            }
        }
        return list;
    }

    public bool BringToFront(IEnumerable<int> pids)
    {
        foreach (var pid in pids)
        {
            try
            {
                using var p = Process.GetProcessById(pid);
                var hwnd = p.MainWindowHandle;
                if (hwnd == 0) continue;
                if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
                return SetForegroundWindow(hwnd);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // process exited meanwhile
            }
        }
        return false;
    }
}

[SupportedOSPlatform("windows")]
public sealed class RegistrySteamRunningSignal : ISteamRunningSignal
{
    public int? RunningAppId()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam", writable: false);
        return key?.GetValue("RunningAppID") is int id && id > 0 ? id : null;
    }
}
