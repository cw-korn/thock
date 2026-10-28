using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using Microsoft.Win32;

namespace Thock;

/// <summary>
/// "Installing" is copying the exe into the user's own profile, adding a Start menu shortcut
/// and a per-user autostart entry, so it never needs admin rights or a separate installer.
/// </summary>
static class Installer
{
    const string AppName = "Thock";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static string InstallDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    public static string InstalledExe => Path.Combine(InstallDir, "Thock.exe");
    static string ShortcutPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Thock.lnk");
    static string CurrentExe => Environment.ProcessPath!;

    public static bool IsInstalled => File.Exists(InstalledExe);
    public static bool IsInstalledCopy =>
        string.Equals(Path.GetFullPath(CurrentExe), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);

    public static void Install()
    {
        Directory.CreateDirectory(InstallDir);
        StopOtherCopies();
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                // A read-only flag (files saved from chat apps can carry one) blocks overwriting.
                if (File.Exists(InstalledExe)) File.SetAttributes(InstalledExe, FileAttributes.Normal);
                File.Copy(CurrentExe, InstalledExe, true);
                File.SetAttributes(InstalledExe, FileAttributes.Normal);
                break;
            }
            // Windows denies overwriting an exe that is still shutting down or being virus-scanned.
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 40)
            {
                Thread.Sleep(250);
            }
        }
        try { CreateShortcut(ShortcutPath, InstalledExe); }
        catch (Exception e) { Log.Write("start menu shortcut", e); }
        SetAutoStart(true, InstalledExe);
    }

    /// <summary>
    /// Ends any other Thock still running, including one that hid its tray icon but hung while
    /// quitting, since it keeps the installed exe locked. Matches "Thock (1)" too, which is
    /// what downloads get renamed to.
    /// </summary>
    public static void StopOtherCopies()
    {
        foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId) continue;
                    if (!process.ProcessName.StartsWith("Thock", StringComparison.OrdinalIgnoreCase)) continue;
                    if (process.WaitForExit(1000)) continue;
                    process.Kill();
                    process.WaitForExit(3000);
                }
                catch (Exception e) { Log.Write("stop other copy", e); }
            }
    }

    public static void Uninstall()
    {
        SetAutoStart(false, CurrentExe);
        try { File.Delete(ShortcutPath); } catch { }
        try { Directory.Delete(Settings.Dir, true); } catch { }
        if (!IsInstalledCopy) return;
        // A running exe can't delete itself, so a hidden shell removes the folder once we've quit.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{InstallDir}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }

    public static bool AutoStart
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppName) != null;
        }
        set => SetAutoStart(value, CurrentExe);
    }

    static void SetAutoStart(bool on, string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue(AppName, $"\"{exe}\" --autostart");
        else key.DeleteValue(AppName, false);
    }

    static void CreateShortcut(string path, string target)
    {
        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetWorkingDirectory(Path.GetDirectoryName(target)!);
        link.SetDescription("Mechanical keyboard sounds while you type");
        ((IPersistFile)link).Save(path, false);
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink;

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, int fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
        void Resolve(IntPtr hwnd, int fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }
}
