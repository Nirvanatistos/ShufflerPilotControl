using System.Windows;

namespace ShufflerPilotControl;

public partial class App : Application
{
    public static bool ShowChangelogOnStart { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        ShowChangelogOnStart = e.Args.Any(a => a.Equals("--show-changelog", StringComparison.OrdinalIgnoreCase));
        base.OnStartup(e);
    }
}
