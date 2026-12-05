namespace FishRestaurant.StationAgent;

/// <summary>Placeholder loop. Phase 4 replaces it with the print-queue worker and heartbeat.</summary>
internal sealed class AgentWorker(ILogger<AgentWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Station Agent started (Phase 1 skeleton: no workers yet)");
        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation("Station Agent stopping");
        }
    }
}
