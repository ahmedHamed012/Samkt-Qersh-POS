using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Settings;
using FishRestaurant.Domain.Time;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Application.Time;

/// <summary>Current business date and local time, from settings (BR-TIME-01/02).</summary>
public interface IBusinessCalendar
{
    Task<BusinessDateResolver> GetResolverAsync(CancellationToken cancellationToken = default);

    Task<DateOnly> GetCurrentBusinessDateAsync(CancellationToken cancellationToken = default);
}

internal sealed class BusinessCalendar(ISettingsReader settings, IClock clock, ILogger<BusinessCalendar> logger) : IBusinessCalendar
{
    public async Task<BusinessDateResolver> GetResolverAsync(CancellationToken cancellationToken = default)
    {
        var zoneId = await settings.GetAsync(SettingKeys.Business.TimeZoneId, cancellationToken);
        var cutoff = await settings.GetAsync(SettingKeys.Business.DayCutoff, cancellationToken);
        return new BusinessDateResolver(ResolveTimeZone(zoneId, logger), cutoff);
    }

    public async Task<DateOnly> GetCurrentBusinessDateAsync(CancellationToken cancellationToken = default) =>
        (await GetResolverAsync(cancellationToken)).Resolve(clock.UtcNow);

    internal static TimeZoneInfo ResolveTimeZone(string zoneId, ILogger logger)
    {
        // "Africa/Cairo" (IANA) resolves on Windows through ICU; "Egypt Standard Time" is the Windows id.
        foreach (var id in new[] { zoneId, "Africa/Cairo", "Egypt Standard Time" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone))
            {
                return zone;
            }
        }

        logger.LogError("Time zone {ZoneId} not found; falling back to the machine's local time zone", zoneId);
        return TimeZoneInfo.Local;
    }
}
