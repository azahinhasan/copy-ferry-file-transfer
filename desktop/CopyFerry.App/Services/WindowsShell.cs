using CopyFerry.Core.Storage;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace CopyFerry.App.Services;

/// <summary>Small Windows integrations: known folders, opening files, and Start with Windows (SPEC sections 12 and 14).</summary>
public static class WindowsShell
{
    /// <summary>Downloads\CopyFerry, the default save folder.</summary>
    public static string DefaultSaveFolder => Path.Combine(KnownFolder(new Guid("374DE290-123F-4565-9164-39C4925E467B"))
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), "CopyFerry");

    static string? KnownFolder(Guid id)
    {
        if (SHGetKnownFolderPath(id, 0, 0, out var p) != 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>Opens a file or folder the way Explorer would. Only ever on a user click (SPEC section 7).</summary>
    public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();

    public static void ShowInFolder(string file) => Process.Start("explorer.exe", $"/select,\"{file}\"")?.Dispose();

    // ---- Start with Windows ----

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "CopyFerry";
    public const string MinimizedArg = "--minimized";

    public static bool StartsWithWindows
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunName) != null; }
    }

    /// <summary>Adds or removes the per-user Run entry. Takes effect at the next sign-in; no admin rights needed.</summary>
    public static void SetStartWithWindows(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(RunName, $"\"{Environment.ProcessPath}\" {MinimizedArg}");
        else k.DeleteValue(RunName, throwOnMissingValue: false);
    }

    /// <summary>False for a build-folder run, which opens the release page instead of installing.</summary>
    public static bool CanUpdate => !IsBuildOutput;

    /// <summary>
    /// Starts the downloaded installer with a progress window and no questions. It waits for this copy to quit,
    /// replaces the installed exe and starts the app again. The caller then shuts down.
    /// </summary>
    public static void RunSetup(string setup) =>
        Process.Start(setup, "/SILENT /SUPPRESSMSGBOXES /NORESTART")?.Dispose();

    /// <summary>Running from a build folder (dotnet run, tests): never register that path by itself.</summary>
    static bool IsBuildOutput => Environment.ProcessPath is { } p &&
        (p.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase) || p.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Applies the startWithWindows setting (default On) at launch, so the entry follows the exe if it moved.
    /// A build-folder run only follows a choice the user made in Settings.
    /// </summary>
    public static void SyncStartWithWindows(SettingsStore settings)
    {
        var value = settings.Get("startWithWindows");
        if (value == null)
        {
            if (IsBuildOutput) return;
            settings.Set("startWithWindows", value = "on");
        }
        try { SetStartWithWindows(value == "on"); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { } // policy-locked PCs
    }

    // ---- Right-click menu in Explorer ----

    public const string SendArg = "--send";
    public const string SendMenuKey = "sendMenu";
    // Per user, classic verbs: files and folders. Windows 11 lists them under "Show more options".
    static readonly string[] MenuKeys = [@"Software\Classes\*\shell\CopyFerry", @"Software\Classes\Directory\shell\CopyFerry"];

    public static bool SendMenuOn
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(MenuKeys[0]); return k != null; }
    }

    /// <summary>
    /// Writes or removes "Send with Copy Ferry". One paired device (or none): one entry for the active device.
    /// Several: a submenu with one entry per device. Each picked file starts <c>CopyFerry.exe --send "id" "path"</c>.
    /// </summary>
    public static void SetSendMenu(bool on, IReadOnlyList<Device> devices)
    {
        foreach (var key in MenuKeys)
        {
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            if (!on) continue;
            using var k = Registry.CurrentUser.CreateSubKey(key);
            k.SetValue("MUIVerb", Strings.Text.Get("Menu.Send"));
            k.SetValue("Icon", $"\"{Environment.ProcessPath}\"");
            k.SetValue("MultiSelectModel", "Player"); // up to 100 picked items instead of 15
            if (devices.Count < 2) { Command(k, ""); continue; }
            k.SetValue("SubCommands", "");
            for (var i = 0; i < devices.Count; i++)
            {
                using var sub = k.CreateSubKey($@"shell\{i:00}");
                // A leading @ would make Explorer read the name as a resource reference.
                sub.SetValue("MUIVerb", devices[i].Name.TrimStart('@'));
                Command(sub, devices[i].Id);
            }
        }
    }

    static void Command(RegistryKey k, string deviceId)
    {
        using var c = k.CreateSubKey("command");
        c.SetValue("", $"\"{Environment.ProcessPath}\" {SendArg} \"{deviceId}\" \"%1\"");
    }

    /// <summary>Applies the sendMenu setting (default On) at launch and when the paired devices change.</summary>
    public static void SyncSendMenu(SettingsStore settings, IReadOnlyList<Device> devices)
    {
        var value = settings.Get(SendMenuKey);
        if (value == null && IsBuildOutput) return;
        try { SetSendMenu(value != "off", devices); }
        catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException) { } // policy-locked PCs
    }

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);
}
