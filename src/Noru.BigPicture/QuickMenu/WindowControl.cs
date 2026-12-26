using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Noru.BigPicture.QuickMenu;

public sealed record OpenWindow(nint Handle, int ProcessId, string Title, string ProcessName);

public enum WindowRequest { Done, Denied, Gone }

/// <summary>The windows of other programs. Everything here happens only from a choice the user made in the menu.</summary>
public interface IWindowControl
{
    OpenWindow? Foreground();
    IReadOnlyList<OpenWindow> List();
    bool IsOpen(OpenWindow window);
    bool BringToFront(OpenWindow window);
    /// <summary>Same as clicking the window's X: the program may ask to save or refuse.</summary>
    WindowRequest RequestClose(OpenWindow window);
    /// <summary>Windows itself and the programs that keep the TV connected are never ended by force.</summary>
    bool CanForce(OpenWindow window);
    WindowRequest ForceClose(OpenWindow window);
}

public sealed class WindowControl : IWindowControl
{
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost", "LockApp",
        "LogonUI", "dwm", "winlogon", "csrss", "sihost", "consent", "SystemSettings", "sunshine", "sunshinesvc",
    };

    public static bool IsProtected(string processName) => Protected.Contains(processName);

    public bool CanForce(OpenWindow window) => !IsProtected(window.ProcessName) && window.ProcessId != Environment.ProcessId;

    public OpenWindow? Foreground() => Describe(GetForegroundWindow());

    public IReadOnlyList<OpenWindow> List()
    {
        var windows = new List<OpenWindow>();
        EnumWindows((hwnd, _) =>
        {
            if (Describe(hwnd) is { } w) windows.Add(w);
            return true;
        }, 0);
        return windows;
    }

    public bool IsOpen(OpenWindow window) => IsWindow(window.Handle) && IsWindowVisible(window.Handle) && Owner(window.Handle) == window.ProcessId;

    public bool BringToFront(OpenWindow window)
    {
        if (!IsOpen(window)) return false;
        if (IsIconic(window.Handle)) ShowWindow(window.Handle, 9); // SW_RESTORE
        return SetForegroundWindow(window.Handle);
    }

    public WindowRequest RequestClose(OpenWindow window)
    {
        if (!IsOpen(window)) return WindowRequest.Gone;
        return PostMessageW(window.Handle, 0x0010, 0, 0) ? WindowRequest.Done : WindowRequest.Denied; // WM_CLOSE
    }

    public WindowRequest ForceClose(OpenWindow window)
    {
        if (!CanForce(window)) return WindowRequest.Denied;
        if (!IsOpen(window)) return WindowRequest.Gone; // also covers a process id Windows has already reused
        try
        {
            using var p = Process.GetProcessById(window.ProcessId);
            p.Kill();
            return WindowRequest.Done;
        }
        catch (Win32Exception) { return WindowRequest.Denied; } // runs as administrator, or protected
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return WindowRequest.Gone; }
    }

    /// <summary>Null for what is not a program window the user would recognise (hidden, tool windows, NORU itself, the desktop).</summary>
    private static OpenWindow? Describe(nint hwnd)
    {
        if (hwnd == 0 || !IsWindowVisible(hwnd) || GetWindow(hwnd, 4) != 0) return null; // GW_OWNER: dialogs belong to their window
        if ((GetWindowLongW(hwnd, -20) & 0x80) != 0) return null; // WS_EX_TOOLWINDOW
        if (DwmGetWindowAttribute(hwnd, 14, out var cloaked, 4) == 0 && cloaked != 0) return null; // suspended Store apps
        var pid = Owner(hwnd);
        if (pid == 0 || pid == Environment.ProcessId) return null;
        var buffer = new char[256];
        var title = new string(buffer, 0, GetWindowTextW(hwnd, buffer, buffer.Length)).Trim();
        if (title.Length == 0) return null;
        if (new string(buffer, 0, GetClassNameW(hwnd, buffer, buffer.Length)) is "Progman" or "WorkerW" or "Shell_TrayWnd") return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            return new OpenWindow(hwnd, pid, title, p.ProcessName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    private static int Owner(nint hwnd)
    {
        _ = GetWindowThreadProcessId(hwnd, out var pid);
        return pid;
    }

    /// <summary>Lets NORU come over the game after the controller shortcut. Windows only hands focus to a background program
    /// that has just received input, so a synthetic Alt press goes first (same as Big Picture always did).</summary>
    public static bool TakeForeground(nint hwnd)
    {
        keybd_event(0x12, 0, 0, 0);
        keybd_event(0x12, 0, 2, 0);
        return SetForegroundWindow(hwnd);
    }

    private delegate bool EnumProc(nint hwnd, nint extra);

    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool EnumWindows(EnumProc callback, nint extra);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShowWindow(nint hwnd, int command);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(nint hwnd, [Out] char[] text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(nint hwnd, [Out] char[] text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool PostMessageW(nint hwnd, uint message, nint w, nint l);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out int value, int size);
}
