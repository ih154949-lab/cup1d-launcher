using System.Windows;

namespace Cup1d;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (!Installer.Startup(e.Args))
        {
            Shutdown();
            return;
        }
        base.OnStartup(e);
    }
}
