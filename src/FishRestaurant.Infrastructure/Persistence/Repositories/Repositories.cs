using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Domain.Auditing;
using FishRestaurant.Domain.Configuration;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Domain.Stations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace FishRestaurant.Infrastructure.Persistence.Repositories;

internal sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default) =>
        db.Users.Include(u => u.Roles).FirstOrDefaultAsync(u => u.Username == normalizedUsername, cancellationToken);

    public Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken cancellationToken = default) =>
        db.Users.AnyAsync(u => u.Username == normalizedUsername, cancellationToken);

    public Task<bool> AnyAsync(CancellationToken cancellationToken = default) => db.Users.AnyAsync(cancellationToken);

    public async Task<IReadOnlySet<string>> GetPermissionCodesAsync(int userId, CancellationToken cancellationToken = default)
    {
        var codes = await (
                from ur in db.UserRoles
                join rp in db.RolePermissions on ur.RoleId equals rp.RoleId
                join p in db.Permissions on rp.PermissionId equals p.Id
                where ur.UserId == userId
                select p.Code)
            .Distinct()
            .ToListAsync(cancellationToken);
        return codes.ToHashSet(StringComparer.Ordinal);
    }

    public Task<int> CountActiveUsersWithPermissionAsync(string permissionCode, int? excludingUserId, CancellationToken cancellationToken = default) =>
        db.Users
            .Where(u => u.IsActive && (excludingUserId == null || u.Id != excludingUserId))
            .Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id
                && db.RolePermissions.Any(rp => rp.RoleId == ur.RoleId && rp.Permission!.Code == permissionCode)))
            .CountAsync(cancellationToken);

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Users.Include(u => u.Roles).AsNoTracking().ToListAsync(cancellationToken);

    public void Add(User user) => db.Users.Add(user);
}

internal sealed class RoleRepository(AppDbContext db) : IRoleRepository
{
    public async Task<IReadOnlyList<Role>> ListWithPermissionsAsync(CancellationToken cancellationToken = default) =>
        await db.Roles.Include(r => r.Permissions).ThenInclude(p => p.Permission).OrderBy(r => r.Id).ToListAsync(cancellationToken);

    public Task<Role?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        db.Roles.Include(r => r.Permissions).FirstOrDefaultAsync(r => r.Code == code, cancellationToken);
}

internal sealed class PermissionRepository(AppDbContext db) : IPermissionRepository
{
    public async Task<IReadOnlyList<Permission>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Permissions.ToListAsync(cancellationToken);
}

internal sealed class UserSessionRepository(AppDbContext db) : IUserSessionRepository
{
    public Task<UserSession?> GetOpenForWorkstationAsync(int workstationId, CancellationToken cancellationToken = default) =>
        db.UserSessions.FirstOrDefaultAsync(s => s.WorkstationId == workstationId && s.LogoutUtc == null, cancellationToken);

    public Task<UserSession?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        db.UserSessions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public void Add(UserSession session) => db.UserSessions.Add(session);
}

internal sealed class WorkstationRepository(AppDbContext db) : IWorkstationRepository
{
    public Task<Workstation?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        db.Workstations.FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Workstation>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.Workstations.OrderBy(w => w.Id).ToListAsync(cancellationToken);
}

internal sealed class SettingsRepository(AppDbContext db) : ISettingsRepository
{
    public async Task<IReadOnlyList<ApplicationSetting>> ListAsync(CancellationToken cancellationToken = default) =>
        await db.ApplicationSettings.ToListAsync(cancellationToken);

    public Task<ApplicationSetting?> GetAsync(string key, CancellationToken cancellationToken = default) =>
        db.ApplicationSettings.FirstOrDefaultAsync(s => s.Key == key, cancellationToken);

    public void Add(ApplicationSetting setting) => db.ApplicationSettings.Add(setting);
}

internal sealed class AuditStore(AppDbContext db) : IAuditStore
{
    public void Add(AuditLog entry) => db.AuditLogs.Add(entry);
}

internal sealed class SchemaInfoReader(AppDbContext db) : ISchemaInfoReader
{
    private const int InvalidObjectName = 208;

    public async Task<SchemaInfo?> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await db.SchemaInfo.AsNoTracking().OrderBy(s => s.Id).FirstOrDefaultAsync(cancellationToken);
        }
        catch (SqlException ex) when (ex.Number == InvalidObjectName)
        {
            return null;
        }
    }
}
