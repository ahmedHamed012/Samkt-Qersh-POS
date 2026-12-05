using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using FishRestaurant.Application;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Desktop.Services;
using FishRestaurant.Desktop.ViewModels;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Infrastructure;
using FishRestaurant.Infrastructure.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace FishRestaurant.Desktop;

/// <summary>Composition root: the only place where the Desktop host wires Infrastructure (architecture §2).</summary>
public partial class App
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var culture = CultureInfo.GetCultureInfo("ar-EG");
        Strings.Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;

        Log.Logger = SerilogSetup.CreateLogger("desktop");
        RegisterGlobalExceptionHandlers();
        Log.Information("FishRestaurant Desktop {Version} starting on {Machine}", StartupCoordinator.AppVersion, Environment.MachineName);

        var builder = Host.CreateApplicationBuilder(e.Args);
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog();
        builder.Services.AddApplication();
        builder.Services.AddInfrastructure();
        ConfigureDesktop(builder.Services);
        _host = builder.Build();
        await _host.StartAsync();

        var idle = _host.Services.GetRequiredService<IdleMonitor>();
        idle.Start();
        _host.Services.GetRequiredService<SessionState>().Changed += async (_, _) =>
        {
            if (_host.Services.GetRequiredService<SessionState>().User is not null)
            {
                await idle.RefreshAsync();
            }
        };

        var main = _host.Services.GetRequiredService<MainWindowViewModel>();
        var window = new MainWindow { DataContext = main };
        MainWindow = window;
        window.Show();
        await main.RestartAsync();
    }

    // Synchronous on purpose: WPF does not await an async OnExit, so the process would end before logout ran.
    // The work runs on the thread pool (no UI-thread deadlock) and is bounded to a few seconds.
    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            var host = _host;
            if (host.Services.GetRequiredService<SessionState>().User is not null)
            {
                try
                {
                    // Close the login session row; attendance and cash sessions are untouched (FR-IAM-06).
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    Task.Run(() => host.Services.GetRequiredService<IUseCaseRunner>()
                            .RunAsync<AuthenticationService>((s, ct) => s.LogoutAsync(SessionEndReason.AppExit, ct), timeout.Token))
                        .GetAwaiter().GetResult();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    Log.Warning(ex, "Could not close the login session on exit; the next login will close it");
                }
            }

            Task.Run(() => host.StopAsync(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
            host.Dispose();
        }

        Log.Information("FishRestaurant Desktop stopped");
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private static void ConfigureDesktop(IServiceCollection services)
    {
        services.AddSingleton<IUseCaseRunner, UseCaseRunner>();
        services.AddSingleton<StartupCoordinator>();
        services.AddSingleton<ConnectionMonitor>();
        services.AddSingleton<IConnectionStatus>(sp => sp.GetRequiredService<ConnectionMonitor>());
        services.AddHostedService(sp => sp.GetRequiredService<ConnectionMonitor>());
        services.AddSingleton<IdleMonitor>();

        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<IAppNavigator>(sp => sp.GetRequiredService<MainWindowViewModel>());
        services.AddTransient<LoginViewModel>();
        services.AddTransient<LockViewModel>();
        services.AddTransient<ShellViewModel>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<UsersViewModel>();
        services.AddTransient<RestaurantSettingsViewModel>();
        services.AddTransient<ChangePasswordViewModel>();
        services.AddTransient<CatalogViewModel>();
        services.AddTransient<DailyPricesViewModel>();
        services.AddTransient<MenuOptionsViewModel>();
        services.AddSingleton<IFilePicker, FilePicker>();
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += (_, args) =>
        {
            ReportFatal(args.Exception, "Dispatcher");
            args.Handled = true; // keep the POS running; the error is logged and shown
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Unobserved task exception");
            args.SetObserved();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception (terminating={Terminating})", args.IsTerminating);
    }

    private static void ReportFatal(Exception exception, string source)
    {
        var message = ErrorText.ForException(exception, out _);
        Log.Error(exception, "Unhandled {Source} exception; shown to user as: {Message}", source, message);
        MessageBox.Show(message, Strings.App_Title, MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
    }
}
