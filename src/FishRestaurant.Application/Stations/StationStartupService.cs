using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Application.Stations;

/// <summary>Binds this process to its <c>Workstations</c> row at startup (FR-IAM-04).</summary>
public sealed class StationStartupService(
    IWorkstationRepository workstations,
    IUnitOfWork unitOfWork,
    IClock clock,
    SessionState state,
    ILogger<StationStartupService> logger)
{
    [AllowAnonymous("Runs at startup, before anyone logs in.")]
    public async Task<Result<StationIdentity>> IdentifyAsync(int workstationId, string machineName, string appVersion, CancellationToken cancellationToken = default)
    {
        var station = await workstations.GetByIdAsync(workstationId, cancellationToken);
        if (station is null)
        {
            return DomainErrors.Stations.NotRegistered;
        }

        if (!station.IsActive)
        {
            return DomainErrors.Stations.Inactive;
        }

        if (!string.Equals(station.MachineName, machineName, StringComparison.OrdinalIgnoreCase))
        {
            // Not fatal (a PC can be renamed), but worth investigating: two PCs may share one station.json.
            logger.LogWarning("Workstation {Id} is registered to {Registered} but runs on {Machine}", station.Id, station.MachineName, machineName);
        }

        station.ReportApp(appVersion, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var identity = new StationIdentity(station.Id, station.Name, station.StationType, station.IsPrimary);
        state.SetStation(identity);
        return identity;
    }
}
