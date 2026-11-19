using System.Configuration;
using System.Data;
using System.Windows;
using ProductResource.Updates;

namespace ProductResource.Server;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (UpdateIntegration.TryRunInstaller(this, e.Args)) return;
    }
}
