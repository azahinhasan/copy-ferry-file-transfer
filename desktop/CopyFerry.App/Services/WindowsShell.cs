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

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);
}
