using FileSorter.Localization;
using System.IO;
using System.Security;
using FileSorter.Services;
using Microsoft.Win32;

namespace FileSorter.Platform;

/// <summary>
/// "Organize with FileSorter" in Explorer's right-click menu for files and folders: per-user verbs
/// under <c>HKCU\Software\Classes\{*,Directory}\shell</c> running <c>"&lt;exe&gt;" --drop "%1"</c>.
/// Explorer starts the command once per selected item (<c>MultiSelectModel=Player</c> keeps the entry
/// for any number of items); the running copy merges those launches into one drop
/// (<see cref="DropBatcher"/>). On Windows 11 the entry is under "Show more options". Only ever
/// points at <c>FileSorter.exe</c>; failures leave the state as it is (never throws).
/// </summary>
public static class ExplorerContextMenu
{
    private const string VerbName = "FileSorter.Organize";
    private static readonly string[] ClassKeys = [@"Software\Classes\*\shell", @"Software\Classes\Directory\shell"];

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey($@"{ClassKeys[0]}\{VerbName}\command");
                return key?.GetValue(null) is string { Length: > 0 };
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                return false;
            }
        }
    }

    public static void SetEnabled(bool enabled)
    {
        if (enabled && !RegistryAutostartService.IsAppExecutable(Environment.ProcessPath)) return;
        foreach (var classKey in ClassKeys)
        {
            try
            {
                if (!enabled)
                {
                    Registry.CurrentUser.DeleteSubKeyTree($@"{classKey}\{VerbName}", throwOnMissingSubKey: false);
                    continue;
                }
                var exe = Environment.ProcessPath!;
                using var verb = Registry.CurrentUser.CreateSubKey($@"{classKey}\{VerbName}", writable: true);
                verb.SetValue("MUIVerb", Strings.Get("Drop.ContextMenu"));
                verb.SetValue("Icon", $"\"{exe}\",0");
                verb.SetValue("MultiSelectModel", "Player");
                using var command = verb.CreateSubKey("command", writable: true);
                command.SetValue(null, $"\"{exe}\" {DropCommand.DropArgument} \"%1\"");
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
            {
                // No context menu entry; the drop zone and "Send to" still work
            }
        }
    }
}
