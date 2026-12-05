using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Desktop.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.Desktop.ViewModels;

/// <summary>Moves the single window between startup → login → shell, and owns the lock overlay and offline banner.</summary>
public interface IAppNavigator
{
    Task RestartAsync();

    void ShowLogin();

    void OnLoggedIn(UserIdentity user);

    void ShowShell();

    void Lock();

    void Unlock();
}

public sealed partial class MainWindowViewModel : ObservableObject, IAppNavigator
{
    private readonly IServiceProvider _services;
    private readonly StartupCoordinator _startup;
    private readonly SessionState _session;

    public MainWindowViewModel(IServiceProvider services, StartupCoordinator startup, SessionState session, IConnectionStatus connection)
    {
        _services = services;
        _startup = startup;
        _session = session;
        IsOnline = connection.IsOnline;
        connection.Changed += (_, online) => System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => IsOnline = online);
    }

    [ObservableProperty]
    public partial object? CurrentView { get; set; }

    [ObservableProperty]
    public partial LockViewModel? LockOverlay { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OfflineBannerVisibility))]
    public partial bool IsOnline { get; set; }

    public Visibility OfflineBannerVisibility => IsOnline ? Visibility.Collapsed : Visibility.Visible;

    public string Title => Strings.App_Title;

    public async Task RestartAsync()
    {
        LockOverlay = null;
        var startup = new StartupViewModel(this) { Message = Strings.Startup_Checking, IsChecking = true };
        CurrentView = startup;
        var outcome = await _startup.StartAsync();
        if (outcome.IsReady)
        {
            ShowLogin();
            return;
        }

        startup.IsChecking = false;
        startup.Message = outcome.Failure switch
        {
            StartupFailure.NotConfigured => Strings.Startup_NotConfigured,
            StartupFailure.ConfigUnreadable => Strings.Startup_ConfigUnreadable,
            StartupFailure.DatabaseUnreachable => Strings.Startup_DbUnreachable,
            _ => ErrorText.For(outcome.Error!),
        };
    }

    public void ShowLogin()
    {
        LockOverlay = null;
        CurrentView = _services.GetRequiredService<LoginViewModel>();
    }

    public void OnLoggedIn(UserIdentity user)
    {
        if (user.MustChangePassword)
        {
            var change = _services.GetRequiredService<ChangePasswordViewModel>();
            change.IsForced = true;
            CurrentView = change;
            return;
        }

        ShowShell();
    }

    public void ShowShell() => CurrentView = _services.GetRequiredService<ShellViewModel>();

    public void Lock()
    {
        if (_session.User is not null && LockOverlay is null && CurrentView is ShellViewModel)
        {
            LockOverlay = _services.GetRequiredService<LockViewModel>();
        }
    }

    public void Unlock() => LockOverlay = null;
}

public sealed partial class StartupViewModel(IAppNavigator navigator) : ObservableObject
{
    [ObservableProperty]
    public partial string? Message { get; set; }

    [ObservableProperty]
    public partial bool IsChecking { get; set; }

    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private Task RetryAsync() => navigator.RestartAsync();
}
