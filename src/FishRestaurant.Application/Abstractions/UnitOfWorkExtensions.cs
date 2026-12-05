using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Abstractions;

internal static class UnitOfWorkExtensions
{
    /// <summary>Saves and turns a rowversion conflict into <see cref="DomainErrors.Common.ConcurrencyConflict"/> (GEN-001).</summary>
    public static async Task<Result> TrySaveAsync(this IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (ConcurrencyConflictException)
        {
            return DomainErrors.Common.ConcurrencyConflict;
        }
    }
}
