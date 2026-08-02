using System.Windows;

namespace VTool.TechnicalSpike;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var diagnosticsPath = CommandLineOptions.GetDiagnosticsPath(e.Args);
        var stateStore = new TechnicalSpikeStateStore();
        var window = new MainWindow(stateStore, diagnosticsPath);
        MainWindow = window;
        window.Show();
    }
}
