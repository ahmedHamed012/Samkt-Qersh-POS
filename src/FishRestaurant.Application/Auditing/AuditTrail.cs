using System.Text.Encodings.Web;
using System.Text.Json;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Auditing;

namespace FishRestaurant.Application.Auditing;

/// <summary>Adds audit rows to the current unit of work, so they commit (or roll back) with the change itself (FR-AUD-01).</summary>
public interface IAuditTrail
{
    void Record(
        string action,
        string entityType,
        object? entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? authorizedByUserId = null,
        int? actingUserId = null);
}

/// <summary>Persistence port: Infrastructure adds the row to the DbContext of the current scope.</summary>
public interface IAuditStore
{
    void Add(AuditLog entry);
}

internal sealed class AuditTrail(IAuditStore store, ICurrentUser user, ICurrentStation station, IClock clock, IOperationContext operation)
    : IAuditTrail
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keep Arabic readable in the audit viewer
        WriteIndented = false,
    };

    public void Record(
        string action,
        string entityType,
        object? entityId,
        object? oldValues = null,
        object? newValues = null,
        string? reason = null,
        int? authorizedByUserId = null,
        int? actingUserId = null)
    {
        store.Add(new AuditLog(
            clock.UtcNow,
            actingUserId ?? (user.IsAuthenticated ? user.UserId : null),
            authorizedByUserId,
            station.IsKnown ? station.WorkstationId : null,
            action,
            entityType,
            entityId?.ToString(),
            oldValues is null ? null : JsonSerializer.Serialize(oldValues, Json),
            newValues is null ? null : JsonSerializer.Serialize(newValues, Json),
            reason,
            operation.CorrelationId));
    }
}
