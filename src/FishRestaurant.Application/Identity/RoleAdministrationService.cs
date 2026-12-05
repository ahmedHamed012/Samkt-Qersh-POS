using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Identity;

public sealed class RoleAdministrationService(
    IAuthorizationService authorization,
    IRoleRepository roles,
    IPermissionRepository permissions,
    IAuditTrail audit,
    IUnitOfWork unitOfWork)
{
    /// <summary>Permissions the Manager role always keeps, so nobody can lock the restaurant out of administration.</summary>
    public static readonly IReadOnlySet<string> ProtectedManagerPermissions = new HashSet<string>(StringComparer.Ordinal)
    {
        Permissions.Users.Manage,
        Permissions.Users.View,
        Permissions.Roles.Manage,
    };

    public async Task<IReadOnlyList<PermissionDefinition>> ListPermissionsAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Users.View);
        var rows = await permissions.ListAsync(cancellationToken);
        return rows.Select(p => new PermissionDefinition(p.Code, p.DescriptionAr)).OrderBy(p => p.Code, StringComparer.Ordinal).ToList();
    }

    public async Task<Result> SetRolePermissionsAsync(int roleId, IReadOnlyCollection<string> permissionCodes, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Roles.Manage);
        var role = await roles.GetByIdAsync(roleId, cancellationToken);
        if (role is null)
        {
            return DomainErrors.Identity.RoleNotFound;
        }

        if (role.Code == SystemRoles.Manager && !ProtectedManagerPermissions.IsSubsetOf(permissionCodes))
        {
            return DomainErrors.Identity.ProtectedPermission;
        }

        var all = await permissions.ListAsync(cancellationToken);
        var byCode = all.ToDictionary(p => p.Code, StringComparer.Ordinal);
        var unknown = permissionCodes.FirstOrDefault(c => !byCode.ContainsKey(c));
        if (unknown is not null)
        {
            return DomainErrors.Identity.Validation.With("permission", unknown);
        }

        var before = role.Permissions.Select(p => byCode.Values.First(x => x.Id == p.PermissionId).Code).Order(StringComparer.Ordinal).ToList();
        if (!role.SetPermissions(permissionCodes.Select(c => byCode[c].Id)))
        {
            return Result.Success();
        }

        audit.Record(AuditActions.RolePermissionsChanged, nameof(Role), role.Id, before, permissionCodes.Order(StringComparer.Ordinal).ToList());
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return DomainErrors.Common.ConcurrencyConflict;
        }

        return Result.Success();
    }
}
