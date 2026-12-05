namespace FishRestaurant.Domain.Platform;

/// <summary>Single-row table describing the deployed schema (architecture §10).</summary>
public sealed class SchemaInfo
{
    public const int SingletonId = 1;

    private SchemaInfo()
    {
        MinAppVersion = string.Empty;
        LastMigrationId = string.Empty;
    }

    public SchemaInfo(int schemaVersion, string minAppVersion, string lastMigrationId, DateTime appliedAtUtc)
    {
        Id = SingletonId;
        Update(schemaVersion, minAppVersion, lastMigrationId, appliedAtUtc);
        MinAppVersion ??= string.Empty;
        LastMigrationId ??= string.Empty;
    }

    public int Id { get; private set; }

    public int SchemaVersion { get; private set; }

    public string MinAppVersion { get; private set; }

    public string LastMigrationId { get; private set; }

    public DateTime AppliedAtUtc { get; private set; }

    public void Update(int schemaVersion, string minAppVersion, string lastMigrationId, DateTime appliedAtUtc)
    {
        SchemaVersion = schemaVersion;
        MinAppVersion = minAppVersion;
        LastMigrationId = lastMigrationId;
        AppliedAtUtc = appliedAtUtc;
    }
}
