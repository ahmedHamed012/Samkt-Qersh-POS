using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Platform;

/// <summary>Schema version this build expects. Bump with every release that adds a migration (architecture §10).</summary>
public static class SchemaVersions
{
    public const int Current = 2;

    /// <summary>Oldest app version that may connect to a database at <see cref="Current"/>; written to SchemaInfo by Setup.</summary>
    public const string MinAppVersion = "0.2.0";
}

public static class SchemaCompatibility
{
    /// <summary>EC-12: a station refuses to run against a schema it does not understand.</summary>
    public static Result Check(SchemaInfo? info, int supportedMin, int supportedMax, Version appVersion)
    {
        if (info is null)
        {
            return DomainErrors.Platform.SchemaMissing;
        }

        if (info.SchemaVersion < supportedMin)
        {
            return DomainErrors.Platform.SchemaTooOld.With("db", info.SchemaVersion).With("app", supportedMin);
        }

        if (info.SchemaVersion > supportedMax
            || (Version.TryParse(info.MinAppVersion, out var minApp) && appVersion < minApp))
        {
            return DomainErrors.Platform.AppTooOld.With("db", info.SchemaVersion).With("minApp", info.MinAppVersion);
        }

        return Result.Success();
    }
}

public sealed class PlatformStatusService(ISchemaInfoReader schemaInfo)
{
    [AllowAnonymous("Runs at startup, before anyone logs in.")]
    public async Task<Result> CheckSchemaAsync(Version appVersion, CancellationToken cancellationToken = default) =>
        SchemaCompatibility.Check(await schemaInfo.GetAsync(cancellationToken), SchemaVersions.Current, SchemaVersions.Current, appVersion);
}
