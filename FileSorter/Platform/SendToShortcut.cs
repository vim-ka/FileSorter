using FileSorter.Localization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using FileSorter.Abstractions;
using FileSorter.Services;

namespace FileSorter.Platform;

/// <summary>
/// "FileSorter" in Explorer's "Send to" menu: a shortcut <c>"&lt;exe&gt;" --drop</c> in the user's
/// SendTo folder; Explorer appends the chosen paths. Comes and goes together with the right-click
/// entry (<see cref="ExplorerContextMenu"/>). Only ever points at <c>FileSorter.exe</c>.
/// Failures leave the state as it is (never throws).
/// </summary>
public sealed class SendToShortcut : ISendToShortcut
{
    private const string ShortcutName = "FileSorter.lnk";

    private static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.SendTo), ShortcutName);

    /// <summary>Both entries exist; a missing one is recreated by <see cref="SetEnabled"/>.</summary>
    public bool IsEnabled => File.Exists(ShortcutPath) && ExplorerContextMenu.IsEnabled;

    public void SetEnabled(bool enabled)
    {
        ExplorerContextMenu.SetEnabled(enabled);
        try
        {
            if (!enabled)
            {
                File.Delete(ShortcutPath);
                return;
            }
            if (!RegistryAutostartService.IsAppExecutable(Environment.ProcessPath)) return;
            Write(ShortcutPath, Environment.ProcessPath!, DropCommand.DropArgument,
                Strings.Get("Drop.SendToDescription"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException)
        {
            // No "Send to" entry; the drop zone itself still works
        }
    }

    /// <summary>
    /// Rewrites the entries for this executable (the program may have moved, or the UI language
    /// changed their labels) if either exists.
    /// </summary>
    public void RefreshIfEnabled()
    {
        if (File.Exists(ShortcutPath) || ExplorerContextMenu.IsEnabled) SetEnabled(true);
    }

    private static void Write(string path, string target, string arguments, string description)
    {
        var link = (IShellLinkW)new ShellLink();
        try
        {
            link.SetPath(target);
            link.SetArguments(arguments);
            link.SetDescription(description);
            link.SetIconLocation(target, 0);
            link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
            ((IPersistFile)link).Save(path, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
