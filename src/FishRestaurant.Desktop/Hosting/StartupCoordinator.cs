using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Platform;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Stations;
using FishRestaurant.Infrastructure.Persistence;
using FishRestaurant.Infrastructure.Stations;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.Hosting;

public enum StartupFailure
{
    None,
    NotConfigured,
    ConfigUnreadable,
    DatabaseUnreachable,
    BusinessError,
}

public sealed record StartupOutcome(StartupFailure Failure, StationIdentity? Station = null, Error? Error = null)
{
    public bool IsReady => Failure == StartupFailure.None;
}

/// <summary>
/// Composition-root helper: station.json → connection → reachability → schema compatibility (EC-12) → workstation identity.
/// </summary>
public sealed class StartupCoordinator(
    IStationConfigStore configStore,
    ISecretProtector protector,
    ConnectionStringProvider connection,
    DatabaseHealthProbe probe,
    IUseCaseRunner runner,
    ILogger<StartupCoordinator> logger)
{
    public static Version AppVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public async Task<StartupOutcome> StartAsync(CancellationToken cancellationToken = default)
    {
        StationConfig? config;
        try
        {
            config = configStore.Load();
        }
        catch (Exception ex) when (ex is JsonException or System.IO.IOException or UnauthorizedAccessException)
        {
            logger.LogError(ex, "station.json at {Path} cannot be read", configStore.FilePath);
            return new StartupOutcome(StartupFailure.ConfigUnreadable);
        }

        if (config is null || config.WorkstationId <= 0)
        {
            logger.LogWarning("No station configuration at {Path}", configStore.FilePath);
            return new StartupOutcome(StartupFailure.NotConfigured);
        }

        try
        {
            connection.Set(ConnectionStrings.Build(config, protector, "FishRestaurant.Desktop"));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or InvalidOperationException)
        {
            logger.LogError(ex, "The station connection secret cannot be decrypted on this machine");
            return new StartupOutcome(StartupFailure.ConfigUnreadable);
        }

        var health = await probe.ProbeAsync(TimeSpan.FromSeconds(5), cancellationToken);
        if (!health.IsHealthy)
        {
            logger.LogWarning("Database unreachable at startup: {Failure}", health.Failure);
            return new StartupOutcome(StartupFailure.DatabaseUnreachable);
        }

        var schema = await runner.RunAsync<PlatformStatusService, Result>((s, ct) => s.CheckSchemaAsync(AppVersion, ct), cancellationToken);
        if (schema.IsFailure)
        {
            logger.LogError("Schema compatibility check failed: {Error}", schema.Error);
            return new StartupOutcome(StartupFailure.BusinessError, Error: schema.Error);
        }

        var station = await runner.RunAsync<StationStartupService, Result<StationIdentity>>(
            (s, ct) => s.IdentifyAsync(config.WorkstationId, Environment.MachineName, AppVersion.ToString(3), ct),
            cancellationToken);
        if (station.IsFailure)
        {
            return new StartupOutcome(StartupFailure.BusinessError, Error: station.Error);
        }

        logger.LogInformation("Station {Name} ({Type}) ready, app {Version}", station.Value.Name, station.Value.StationType, AppVersion);
        return new StartupOutcome(StartupFailure.None, station.Value);
    }
}
