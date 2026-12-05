using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Auditing;

/// <summary>Append-only audit row (FR-AUD-01). The app DB role is denied UPDATE and DELETE on this table.</summary>
public sealed class AuditLog : Entity<long>
{
    private AuditLog()
    {
        Action = string.Empty;
        EntityType = string.Empty;
    }

    public AuditLog(
        DateTime atUtc,
        int? userId,
        int? authorizedByUserId,
        int? workstationId,
        string action,
        string entityType,
        string? entityId,
        string? oldValuesJson,
        string? newValuesJson,
        string? reason,
        Guid correlationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        AtUtc = atUtc;
        UserId = userId;
        AuthorizedByUserId = authorizedByUserId;
        WorkstationId = workstationId;
        Action = action;
        EntityType = entityType;
        EntityId = entityId;
        OldValuesJson = oldValuesJson;
        NewValuesJson = newValuesJson;
        Reason = reason;
        CorrelationId = correlationId;
    }

    public DateTime AtUtc { get; private set; }

    public int? UserId { get; private set; }

    public int? AuthorizedByUserId { get; private set; }

    public int? WorkstationId { get; private set; }

    public string Action { get; private set; }

    public string EntityType { get; private set; }

    public string? EntityId { get; private set; }

    public string? OldValuesJson { get; private set; }

    public string? NewValuesJson { get; private set; }

    public string? Reason { get; private set; }

    public Guid CorrelationId { get; private set; }
}
