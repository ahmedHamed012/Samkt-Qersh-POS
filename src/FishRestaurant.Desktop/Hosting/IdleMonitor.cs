using System.Windows.Input;
using System.Windows.Threading;
using FishRestaurant.Application.Settings;
using FishRestaurant.Desktop.ViewModels;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.Hosting;

/// <summary>FR-IAM-07: locks the screen after <c>Security.IdleLockMinutes</c> without keyboard, mouse or touch input.</summary>
public sealed class IdleMonitor(IAppNavigator navigator, IUseCaseRunner runner, ILogger<IdleMonitor> logger)
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private DateTime _lastInputUtc = DateTime.UtcNow;
    private TimeSpan _idleLimit = TimeSpan.Zero;

    public void Start()
    {
        InputManager.Current.PreProcessInput += (_, e) =>
        {
            if (e.StagingItem.Input is MouseButtonEventArgs or KeyEventArgs or TouchEventArgs or MouseWheelEventArgs)
            {
                _lastInputUtc = DateTime.UtcNow;
            }
        };
        _timer.Tick += (_, _) =>
        {
            if (_idleLimit > TimeSpan.Zero && DateTime.UtcNow - _lastInputUtc >= _idleLimit)
            {
                navigator.Lock();
            }
        };
        _timer.Start();
    }

    /// <summary>Re-reads the idle limit (after login or a settings change).</summary>
    public async Task RefreshAsync()
    {
        try
        {
            var minutes = await runner.RunAsync<ISettingsReader, int>((r, ct) => r.GetAsync(SettingKeys.Security.IdleLockMinutes, ct));
            _idleLimit = TimeSpan.FromMinutes(minutes);
            _lastInputUtc = DateTime.UtcNow;
        }
        catch (Exception ex) when (ex is System.Data.Common.DbException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Could not read the idle-lock setting; keeping {Limit}", _idleLimit);
        }
    }
}
