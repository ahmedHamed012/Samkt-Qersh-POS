using FishRestaurant.Infrastructure.Persistence;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.Hosting;

/// <summary>
/// NFR-REL-01: probes the database every 2 s (2 s timeout) so the offline banner appears within ~5 s and clears
/// on its own when the connection is back. Financial commands are blocked by the UI while offline (ADR-014).
/// </summary>
public interface IConnectionStatus
{
    bool IsOnline { get; }

    event EventHandler<bool>? Changed;
}

internal sealed class ConnectionMonitor(DatabaseHealthProbe probe, ILogger<ConnectionMonitor> logger) : BackgroundService, IConnectionStatus
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private volatile bool _isOnline = true;

    public bool IsOnline => _isOnline;

    public event EventHandler<bool>? Changed;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var result = await probe.ProbeAsync(Timeout, stoppingToken);
            if (result.Failure == "not configured")
            {
                continue;
            }

            if (result.IsHealthy != _isOnline)
            {
                _isOnline = result.IsHealthy;
                if (result.IsHealthy)
                {
                    logger.LogInformation("Database connection restored");
                }
                else
                {
                    logger.LogWarning("Database connection lost: {Failure}", result.Failure);
                }

                Changed?.Invoke(this, result.IsHealthy);
            }
        }
    }
}
