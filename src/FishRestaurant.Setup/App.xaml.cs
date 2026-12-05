using System.Windows;
using System.Windows.Threading;
using FishRestaurant.Application;
using FishRestaurant.Infrastructure;
using FishRestaurant.Infrastructure.Logging;
using FishRestaurant.Infrastructure.Provisioning;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace FishRestaurant.Setup;

/// <summary>
/// Minimal Setup tool (roadmap R-3): provisions the database on the primary PC, registers this workstation,
/// writes station.json and creates the first manager. Phase 11 grows it into the full Setup/Maintenance wizard.
/// </summary>
public partial class App
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Log.Logger = SerilogSetup.CreateLogger("setup");
        DispatcherUnhandledException += OnUnhandled;

        var services = new ServiceCollection();
        services.AddLogging(b => b.ClearProviders().AddSerilog());
        services.AddApplication();
        services.AddInfrastructure();
        services.AddSingleton<DatabaseProvisioner>();
        services.AddSingleton<SetupViewModel>();
        _services = services.BuildServiceProvider();

        var window = new MainWindow { DataContext = _services.GetRequiredService<SetupViewModel>() };
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled Setup exception");
        MessageBox.Show(e.Exception.Message, "FishRestaurant Setup", MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        e.Handled = true;
    }
}
