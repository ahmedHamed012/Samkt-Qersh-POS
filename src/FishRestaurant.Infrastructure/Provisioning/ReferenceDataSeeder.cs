using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FishRestaurant.Infrastructure.Provisioning;

/// <summary>
/// Synchronises code-defined reference data into the database (idempotent, safe on every upgrade):
/// permissions from <see cref="Permissions.All"/> and the system roles. Newly introduced permissions are
/// granted to the Manager role; existing role customisations are left alone.
/// </summary>
internal static class ReferenceDataSeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken cancellationToken = default)
    {
        var existing = await db.Permissions.ToDictionaryAsync(p => p.Code, StringComparer.Ordinal, cancellationToken);
        var added = new List<Permission>();
        foreach (var definition in Permissions.All)
        {
            if (existing.TryGetValue(definition.Code, out var row))
            {
                row.Describe(definition.DescriptionAr);
            }
            else
            {
                var permission = new Permission(definition.Code, definition.DescriptionAr);
                db.Permissions.Add(permission);
                added.Add(permission);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        var all = await db.Permissions.ToDictionaryAsync(p => p.Code, p => p.Id, StringComparer.Ordinal, cancellationToken);

        foreach (var definition in SystemRoles.All)
        {
            var role = await db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Code == definition.Code, cancellationToken);
            if (role is null)
            {
                role = new Role(definition.Code, definition.NameAr, isSystem: true);
                db.Roles.Add(role);
                role.SetPermissions(definition.DefaultPermissions.Select(c => all[c]));
            }
            else if (definition.Code == SystemRoles.Manager && added.Count > 0)
            {
                var current = role.Permissions.Select(p => p.PermissionId);
                role.SetPermissions(current.Concat(added.Select(p => p.Id)));
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
