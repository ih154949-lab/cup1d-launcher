using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace Cup1d;

/// <summary>
/// Makes cup1d a normally installed app, like other launchers:
/// the exe lives in %LOCALAPPDATA%\Programs\cup1d Launcher, with a "cup1d Launcher" shortcut on the Desktop and in
/// the Start menu, and an entry in Windows' Installed apps (to uninstall it). No admin needed.
/// Opening the exe you downloaded (from GitHub) installs it there and opens the installed one.
/// </summary>
public static class Installer
{
    public const string AppName = "cup1d Launcher";
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\cup1dLauncher";

    public static string InstallDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    public static string InstalledExe => Path.Combine(InstallDir, AppName + ".exe");
    private static string DesktopLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");
    private static string StartLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    public enum Mode { Launcher, Setup, Exit }

    /// <summary>Called first thing: open the launcher, show the setup window (downloaded exe), or nothing.</summary>
    public static Mode Startup(string[] args)
    {
        string me = Environment.ProcessPath ?? "";
        try
        {
            if (Has(args, "--uninstall")) { Uninstall(); return Mode.Exit; }
            if (Has(args, "--register")) { Register(); return Mode.Exit; }   // the build script, after copying the exe in
            if (Has(args, "--quiet"))
            {
                // Updating while the launcher closes: install, don't reopen.
                bool desk = File.Exists(DesktopLink) || !File.Exists(InstalledExe);
                InstallFiles(me, new Progress<double>(), desk, true);
                return Mode.Exit;
            }
            if (Has(args, "--silent"))
            {
                // The launcher updating itself: install quietly (keep the shortcuts it had), then reopen it.
                bool desk = File.Exists(DesktopLink) || !File.Exists(InstalledExe);
                InstallFiles(me, new Progress<double>(), desk, true);
                Process.Start(new ProcessStartInfo(InstalledExe) { UseShellExecute = true, WorkingDirectory = InstallDir });
                return Mode.Exit;
            }

            bool installed = string.Equals(Path.GetFullPath(me), Path.GetFullPath(InstalledExe), StringComparison.OrdinalIgnoreCase);
            if (installed)
            {
                // First run after the build script / an older version: make the shortcuts. (If you delete the
                // Desktop one yourself it stays deleted, as long as the Start menu one is there.)
                if (!File.Exists(StartLink)) Register();
                return Mode.Launcher;
            }
            if (me.Length == 0 || !File.Exists(me)) return Mode.Launcher;
            return Mode.Setup;   // the downloaded setup: show the setup window
        }
        catch (Exception e)
        {
            Debug.WriteLine("cup1d install: " + e.Message);
            return Mode.Launcher;
        }
    }

    /// <summary>Copies this exe into the program folder (with progress 0..1) and makes the shortcuts.</summary>
    public static void InstallFiles(string from, IProgress<double> progress, bool desktop, bool startMenu)
    {
        CloseInstalled();
        Directory.CreateDirectory(InstallDir);
        string tmp = InstalledExe + ".new";
        using (var src = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var dst = new FileStream(tmp, FileMode.Create, FileAccess.Write))
        {
            long total = Math.Max(1, src.Length), doneBytes = 0;
            var buf = new byte[1 << 20];
            int n;
            while ((n = src.Read(buf, 0, buf.Length)) > 0)
            {
                dst.Write(buf, 0, n);
                doneBytes += n;
                progress.Report(0.95 * doneBytes / total);
            }
        }
        File.Move(tmp, InstalledExe, true);
        Register(desktop, startMenu);
        progress.Report(1);
    }

    private static bool Has(string[] args, string a) => Array.Exists(args, x => string.Equals(x, a, StringComparison.OrdinalIgnoreCase));

    private static void CloseInstalled()
    {
        foreach (Process p in Process.GetProcessesByName(AppName))
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                string? path = p.MainModule?.FileName;
                if (path != null && string.Equals(path, InstalledExe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch (Exception) { }
        }
    }

    /// <summary>Shortcuts + the Installed apps entry.</summary>
    public static void Register(bool desktop = true, bool startMenu = true)
    {
        if (desktop) Shortcut(DesktopLink);
        if (startMenu) Shortcut(StartLink);
        try
        {
            using RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstallKey);
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayIcon", InstalledExe + ",0");
            k.SetValue("DisplayVersion", typeof(Installer).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");
            k.SetValue("Publisher", "cup1d");
            k.SetValue("InstallLocation", InstallDir);
            k.SetValue("UninstallString", "\"" + InstalledExe + "\" --uninstall");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            if (File.Exists(InstalledExe)) k.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024), RegistryValueKind.DWord);
        }
        catch (Exception) { }
    }

    private static void Shortcut(string lnk)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnk)!);
            Type? t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            dynamic shell = Activator.CreateInstance(t)!;
            dynamic s = shell.CreateShortcut(lnk);
            s.TargetPath = InstalledExe;
            s.WorkingDirectory = InstallDir;
            s.IconLocation = InstalledExe + ",0";
            s.Description = "cup1d Launcher - bunnii for Gorilla Tag";
            s.Save();
        }
        catch (Exception) { }
    }

    private static void Uninstall()
    {
        if (MessageBox.Show("Uninstall cup1d Launcher?\n\nYour mods stay in Gorilla Tag; only the launcher and its shortcuts are removed.",
                            AppName, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        try { File.Delete(DesktopLink); } catch (Exception) { }
        try { File.Delete(StartLink); } catch (Exception) { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch (Exception) { }
        // Delete the program folder once this exe has closed.
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + InstallDir + "\"")
            { CreateNoWindow = true, UseShellExecute = false });
        }
        catch (Exception) { }
        MessageBox.Show("cup1d Launcher was uninstalled.", AppName);
    }
}
