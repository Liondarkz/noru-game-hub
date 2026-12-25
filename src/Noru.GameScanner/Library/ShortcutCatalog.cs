using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Noru.Core.Scanning;

namespace Noru.GameScanner.Library;

public enum ShortcutOrigin { Desktop, StartMenu, Windows }

/// <summary>A program the user can start: from a shortcut, or from the list of games Windows keeps.</summary>
public sealed record ShortcutItem(string Title, string Target, string? Arguments, string? WorkingDirectory, ShortcutOrigin From)
{
    public bool OnDesktop => From == ShortcutOrigin.Desktop;
    public string Origin => From switch { ShortcutOrigin.Desktop => "Área de trabalho", ShortcutOrigin.StartMenu => "Menu Iniciar", _ => "Visto pelo Windows" };
}

/// <summary>Lists the shortcuts of the desktop and the Start menu, for the user to choose from. Read-only: never repairs or changes one.</summary>
public static class ShortcutCatalog
{
    private static readonly string[] NotGames = ["uninstall", "desinstalar", "unins0", "readme", "leia-me", "release notes"];

    public static Task<IReadOnlyList<ShortcutItem>> LoadAsync()
    {
        (string, bool)[] folders =
        [
            (Folder(Environment.SpecialFolder.DesktopDirectory), true),
            (Folder(Environment.SpecialFolder.CommonDesktopDirectory), true),
            (Folder(Environment.SpecialFolder.Programs), false),
            (Folder(Environment.SpecialFolder.CommonPrograms), false),
        ];
        return LoadAsync(folders);

        static string Folder(Environment.SpecialFolder f) => Environment.GetFolderPath(f);
    }

    /// <summary>The shell's shortcut object wants a single-threaded apartment, so it gets its own thread.</summary>
    internal static Task<IReadOnlyList<ShortcutItem>> LoadAsync(IReadOnlyList<(string Path, bool Desktop)> folders)
    {
        var done = new TaskCompletionSource<IReadOnlyList<ShortcutItem>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(Read(folders)); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "NORU shortcuts" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static List<ShortcutItem> Read(IReadOnlyList<(string Path, bool Desktop)> folders)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var found = new List<ShortcutItem>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };
        foreach (var (folder, desktop) in folders)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
            foreach (var file in Directory.EnumerateFiles(folder, "*.lnk", options))
            {
                var item = ReadShortcut(file, desktop);
                if (item is null || PathNormalizer.IsSameOrInside(item.Target, windows)) continue;
                if (NotGames.Any(n => item.Title.Contains(n, StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(item.Target).Contains(n, StringComparison.OrdinalIgnoreCase))) continue;
                found.Add(item);
            }
        }
        return found.GroupBy(i => (PathNormalizer.Key(i.Target), i.Arguments)).Select(g => g.OrderByDescending(i => i.OnDesktop).First())
            .OrderByDescending(i => i.OnDesktop).ThenBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static ShortcutItem? ReadShortcut(string file, bool desktop)
    {
        var link = new ShellLink();
        try
        {
            ((IPersistFile)link).Load(file, 0 /* STGM_READ */);
            var shell = (IShellLinkW)link;
            var text = new StringBuilder(2048);
            shell.GetPath(text, text.Capacity, IntPtr.Zero, 4 /* SLGP_RAWPATH: no search, no prompts */);
            var target = PathNormalizer.Clean(Environment.ExpandEnvironmentVariables(text.ToString()));
            if (target is null || !target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target)) return null;
            text.Clear();
            shell.GetArguments(text, text.Capacity);
            var arguments = text.ToString().Trim();
            text.Clear();
            shell.GetWorkingDirectory(text, text.Capacity);
            var dir = PathNormalizer.Clean(Environment.ExpandEnvironmentVariables(text.ToString()));
            return new ShortcutItem(Path.GetFileNameWithoutExtension(file), target, arguments.Length == 0 ? null : arguments,
                dir is not null && Directory.Exists(dir) ? dir : null, desktop ? ShortcutOrigin.Desktop : ShortcutOrigin.StartMenu);
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // damaged or protected shortcut
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);
        void GetIDList(out IntPtr idList);
        void SetIDList(IntPtr idList);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int show);
        void SetShowCmd(int show);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }
}
