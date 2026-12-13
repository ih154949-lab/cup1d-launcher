using System.Windows;

namespace Cup1d;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        switch (Installer.Startup(e.Args))
        {
            case Installer.Mode.Exit: Shutdown(); return;
            case Installer.Mode.Setup: new SetupWindow().Show(); return;
            default: new MainWindow().Show(); return;
        }
    }
}
