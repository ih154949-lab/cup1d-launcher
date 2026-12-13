using System;
using System.IO;
using System.Windows;

namespace Cup1d;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // If something goes wrong, write it down (%APPDATA%\cup1d\crash.txt) so it can be fixed.
        DispatcherUnhandledException += (_, a) => { Log(a.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log(a.ExceptionObject as Exception);
        base.OnStartup(e);
        try
        {
            switch (Installer.Startup(e.Args))
            {
                case Installer.Mode.Exit: Shutdown(); return;
                case Installer.Mode.Setup: new SetupWindow().Show(); return;
                default: new MainWindow().Show(); return;
            }
        }
        catch (Exception ex)
        {
            Log(ex);
            MessageBox.Show("cup1d couldn't start:\n" + ex.Message, "cup1d");
            Shutdown();
        }
    }

    private static void Log(Exception? ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cup1d");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.txt"), DateTime.Now + "\n" + ex + "\n\n");
        }
        catch (Exception) { }
    }
}
