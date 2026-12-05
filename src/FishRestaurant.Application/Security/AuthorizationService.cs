using FishRestaurant.Domain.Stations;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Application.Security;

/// <summary>Use-case authorization (FR-IAM-03/04). Called as the first statement of every application-service method.</summary>
public interface IAuthorizationService
{
    /// <summary>Throws <see cref="AuthorizationException"/> unless a user is logged in and holds <paramref name="permission"/>.</summary>
    void Demand(string permission);

    /// <summary>Throws unless a user is logged in (any permission).</summary>
    void DemandAuthenticated();

    /// <summary>Throws unless this workstation may run the given capability (station policy).</summary>
    void DemandCapability(StationCapability capability);

    bool Has(string permission);
}

/// <summary>Use-case groups that are bound to a type of station (D-03: the floors are separate).</summary>
public enum StationCapability
{
    RawFishSales,
    TakeawaySales,
    DeliverySales,
    DineInSales,
}

public static class StationPolicy
{
    public static bool Allows(StationType stationType, StationCapability capability) => capability switch
    {
        StationCapability.RawFishSales or StationCapability.TakeawaySales or StationCapability.DeliverySales
            => stationType == StationType.Floor1RawTakeaway,
        StationCapability.DineInSales => stationType == StationType.Floor2Indoor,
        _ => false,
    };
}

internal sealed class AuthorizationService(ICurrentUser currentUser, ICurrentStation currentStation, ILogger<AuthorizationService> logger)
    : IAuthorizationService
{
    public void Demand(string permission)
    {
        DemandAuthenticated();
        if (!currentUser.Permissions.Contains(permission))
        {
            logger.LogWarning("Authorization denied: user {UserId} lacks {Permission}", currentUser.UserId, permission);
            throw new AuthorizationException($"Permission '{permission}' is required.") { Permission = permission };
        }
    }

    public void DemandAuthenticated()
    {
        if (!currentUser.IsAuthenticated)
        {
            logger.LogWarning("Authorization denied: no user is logged in");
            throw new AuthorizationException("A logged-in user is required.");
        }
    }

    public void DemandCapability(StationCapability capability)
    {
        if (!currentStation.IsKnown || !StationPolicy.Allows(currentStation.StationType, capability))
        {
            logger.LogWarning(
                "Station policy denied {Capability} on station {Station}",
                capability,
                currentStation.IsKnown ? currentStation.Name : "(unknown)");
            throw new AuthorizationException($"This workstation cannot perform '{capability}'.");
        }
    }

    public bool Has(string permission) => currentUser.IsAuthenticated && currentUser.Permissions.Contains(permission);
}
