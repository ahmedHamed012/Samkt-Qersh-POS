namespace FishRestaurant.Application.Abstractions;

/// <summary>Per-operation (DI scope) context: one correlation id for the logs and audit rows of a use case.</summary>
public interface IOperationContext
{
    Guid CorrelationId { get; }
}

internal sealed class OperationContext : IOperationContext
{
    public Guid CorrelationId { get; } = Guid.NewGuid();
}
