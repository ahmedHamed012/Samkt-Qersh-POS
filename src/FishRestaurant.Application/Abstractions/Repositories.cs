using FishRestaurant.Domain.Configuration;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Domain.Stations;

namespace FishRestaurant.Application.Abstractions;

public interface IUserRepository
{
    Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default);

    Task<bool> UsernameExistsAsync(string normalizedUsername, CancellationToken cancellationToken = default);

    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlySet<string>> GetPermissionCodesAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Counts active users who hold <paramref name="permissionCode"/> through any role, optionally ignoring one user.</summary>
    Task<int> CountActiveUsersWithPermissionAsync(string permissionCode, int? excludingUserId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken = default);

    void Add(User user);
}

public interface IRoleRepository
{
    Task<IReadOnlyList<Role>> ListWithPermissionsAsync(CancellationToken cancellationToken = default);

    Task<Role?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
}

public interface IPermissionRepository
{
    Task<IReadOnlyList<Permission>> ListAsync(CancellationToken cancellationToken = default);
}

public interface IUserSessionRepository
{
    Task<UserSession?> GetOpenForWorkstationAsync(int workstationId, CancellationToken cancellationToken = default);

    Task<UserSession?> GetByIdAsync(long id, CancellationToken cancellationToken = default);

    void Add(UserSession session);
}

public interface IWorkstationRepository
{
    Task<Workstation?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Workstation>> ListAsync(CancellationToken cancellationToken = default);
}

public interface ISettingsRepository
{
    Task<IReadOnlyList<ApplicationSetting>> ListAsync(CancellationToken cancellationToken = default);

    Task<ApplicationSetting?> GetAsync(string key, CancellationToken cancellationToken = default);

    void Add(ApplicationSetting setting);
}

public interface ISchemaInfoReader
{
    /// <summary>Returns null when the table or row does not exist (empty or foreign database).</summary>
    Task<SchemaInfo?> GetAsync(CancellationToken cancellationToken = default);
}
