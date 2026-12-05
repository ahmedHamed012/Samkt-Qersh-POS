namespace FishRestaurant.Domain.Common;

/// <summary>Marks an aggregate that uses a SQL Server <c>rowversion</c> optimistic concurrency token.</summary>
public interface IHasRowVersion
{
    byte[] RowVersion { get; }
}
