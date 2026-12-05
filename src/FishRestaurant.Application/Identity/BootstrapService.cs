using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Shared.Results;
using FluentValidation;

namespace FishRestaurant.Application.Identity;

/// <summary>First-run: creates the first manager. Refuses once any user exists, so it cannot be used to add accounts later.</summary>
public sealed class BootstrapService(
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasher hasher,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    IValidator<CreateFirstManagerCommand> validator)
{
    [AllowAnonymous("Only valid while the Users table is empty (first run from Setup).")]
    public async Task<bool> NeedsFirstManagerAsync(CancellationToken cancellationToken = default) =>
        !await users.AnyAsync(cancellationToken);

    [AllowAnonymous("Only valid while the Users table is empty (first run from Setup).")]
    public async Task<Result<int>> CreateFirstManagerAsync(CreateFirstManagerCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        if (await users.AnyAsync(cancellationToken))
        {
            return DomainErrors.Identity.UsersAlreadyExist;
        }

        var managerRole = await roles.GetByCodeAsync(SystemRoles.Manager, cancellationToken);
        if (managerRole is null)
        {
            return DomainErrors.Identity.RoleNotFound;
        }

        var now = clock.UtcNow;
        var user = new User(command.Username, command.DisplayName, hasher.Hash(command.Password), now, createdByUserId: null);
        user.SetRoles([managerRole.Id], now, byUserId: null);
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                users.Add(user);
                await unitOfWork.SaveChangesAsync(ct);
                audit.Record(AuditActions.FirstManagerCreated, nameof(User), user.Id, newValues: new { user.Username, user.DisplayName });
                await unitOfWork.SaveChangesAsync(ct);
                return user.Id;
            },
            cancellationToken);
    }
}
