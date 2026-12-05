using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Shared.Results;
using FluentValidation;

namespace FishRestaurant.Application.Identity;

public sealed class UserAdministrationService(
    IAuthorizationService authorization,
    IUserRepository users,
    IRoleRepository roles,
    IPasswordHasher hasher,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser,
    IValidator<CreateUserCommand> createValidator,
    IValidator<UpdateUserCommand> updateValidator)
{
    public async Task<IReadOnlyList<UserSummary>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.View);
        var now = clock.UtcNow;
        var list = await users.ListAsync(cancellationToken);
        return list
            .OrderBy(u => u.DisplayName, StringComparer.CurrentCulture)
            .Select(u => new UserSummary(
                u.Id, u.Username, u.DisplayName, u.IsActive, u.IsLockedOut(now), u.OverridePinHash is not null,
                u.Roles.Select(r => r.RoleId).ToList(), u.LastLoginUtc))
            .ToList();
    }

    public async Task<IReadOnlyList<RoleSummary>> ListRolesAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.View);
        var list = await roles.ListWithPermissionsAsync(cancellationToken);
        return list.Select(r => new RoleSummary(r.Id, r.Code, r.NameAr, r.IsSystem, r.Permissions.Select(p => p.Permission!.Code).ToList())).ToList();
    }

    public async Task<Result<int>> CreateUserAsync(CreateUserCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.Manage);
        var validation = await createValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        var username = User.NormalizeUsername(command.Username);
        if (await users.UsernameExistsAsync(username, cancellationToken))
        {
            return DomainErrors.Identity.UsernameTaken;
        }

        if (await EnsureRolesExistAsync(command.RoleIds, cancellationToken) is { } roleError)
        {
            return roleError;
        }

        var now = clock.UtcNow;
        var user = new User(username, command.DisplayName, hasher.Hash(command.Password), now, currentUser.UserId);
        if (command.MustChangePassword)
        {
            user.RequirePasswordChange();
        }

        user.SetRoles(command.RoleIds, now, currentUser.UserId);

        // The audit row needs the generated id, so two saves run inside one explicit transaction.
        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                users.Add(user);
                await unitOfWork.SaveChangesAsync(ct);
                audit.Record(AuditActions.UserCreated, nameof(User), user.Id, newValues: new { user.Username, user.DisplayName, Roles = command.RoleIds, command.MustChangePassword });
                await unitOfWork.SaveChangesAsync(ct);
                return user.Id;
            },
            cancellationToken);
    }

    public async Task<Result> UpdateUserAsync(UpdateUserCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.Manage);
        var validation = await updateValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        var user = await users.GetByIdAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.Identity.UserNotFound;
        }

        if (await EnsureRolesExistAsync(command.RoleIds, cancellationToken) is { } roleError)
        {
            return roleError;
        }

        if (user.Id == currentUser.UserId && !command.IsActive)
        {
            return DomainErrors.Identity.CannotDeactivateSelf;
        }

        // Never leave the system without an active user who can manage users.
        var allRoles = await roles.ListWithPermissionsAsync(cancellationToken);
        var stillManages = command.IsActive && allRoles
            .Where(r => command.RoleIds.Contains(r.Id))
            .Any(r => r.Permissions.Any(p => p.Permission!.Code == Permissions.Users.Manage));
        if (!stillManages && await users.CountActiveUsersWithPermissionAsync(Permissions.Users.Manage, user.Id, cancellationToken) == 0)
        {
            return DomainErrors.Identity.LastActiveManager;
        }

        var before = new { user.DisplayName, user.IsActive, Roles = user.Roles.Select(r => r.RoleId).Order().ToList() };
        var now = clock.UtcNow;
        user.Rename(command.DisplayName, now, currentUser.UserId);
        user.SetActive(command.IsActive, now, currentUser.UserId);
        user.SetRoles(command.RoleIds, now, currentUser.UserId);
        var after = new { user.DisplayName, user.IsActive, Roles = command.RoleIds.Order().ToList() };
        audit.Record(AuditActions.UserUpdated, nameof(User), user.Id, before, after);
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result> ResetPasswordAsync(int userId, string newPassword, bool mustChangeOnNextLogin, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.ResetPassword);
        if (newPassword is not { Length: >= IdentityRules.PasswordMinLength and <= IdentityRules.PasswordMaxLength } || string.IsNullOrWhiteSpace(newPassword))
        {
            return new Error("VAL-PASSWORD");
        }

        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.Identity.UserNotFound;
        }

        var now = clock.UtcNow;
        user.ChangePasswordHash(hasher.Hash(newPassword), mustChangeOnNextLogin, now, currentUser.UserId);
        user.Unlock(now, currentUser.UserId);
        audit.Record(AuditActions.PasswordReset, nameof(User), user.Id, newValues: new { mustChangeOnNextLogin });
        return await SaveAsync(cancellationToken);
    }

    public async Task<Result> UnlockUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.ResetPassword);
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.Identity.UserNotFound;
        }

        user.Unlock(clock.UtcNow, currentUser.UserId);
        audit.Record(AuditActions.UserUnlocked, nameof(User), user.Id);
        return await SaveAsync(cancellationToken);
    }

    /// <summary>Sets or clears (<paramref name="pin"/> = null) a user's manager-override PIN.</summary>
    public async Task<Result> SetOverridePinAsync(int userId, string? pin, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.Manage);
        var validator = new InlineValidator<string?>();
        validator.RuleFor(p => p).ValidPin();
        var validation = await validator.ValidateAsync(pin, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.Identity.UserNotFound;
        }

        user.SetOverridePinHash(pin is null ? null : hasher.Hash(pin), clock.UtcNow, currentUser.UserId);
        audit.Record(AuditActions.OverridePinChanged, nameof(User), user.Id, newValues: new { HasPin = pin is not null });
        return await SaveAsync(cancellationToken);
    }

    private async Task<Error?> EnsureRolesExistAsync(IReadOnlyList<int> roleIds, CancellationToken cancellationToken)
    {
        foreach (var id in roleIds.Distinct())
        {
            if (await roles.GetByIdAsync(id, cancellationToken) is null)
            {
                return DomainErrors.Identity.RoleNotFound;
            }
        }

        return null;
    }

    private async Task<Result> SaveAsync(CancellationToken cancellationToken)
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
