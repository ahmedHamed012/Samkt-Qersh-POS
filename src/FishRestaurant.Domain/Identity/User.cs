using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Identity;

public sealed class User : Entity<int>, IHasRowVersion
{
    private readonly List<UserRole> _roles = [];

    private User()
    {
        Username = string.Empty;
        DisplayName = string.Empty;
        PasswordHash = string.Empty;
        RowVersion = [];
    }

    public User(string username, string displayName, string passwordHash, DateTime createdAtUtc, int? createdByUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        Username = NormalizeUsername(username);
        DisplayName = displayName.Trim();
        PasswordHash = passwordHash;
        IsActive = true;
        CreatedAtUtc = createdAtUtc;
        CreatedByUserId = createdByUserId;
        RowVersion = [];
    }

    public string Username { get; private set; }

    public string DisplayName { get; private set; }

    public string PasswordHash { get; private set; }

    /// <summary>Hashed PIN used for on-the-spot manager overrides (FR-IAM-05). Optional.</summary>
    public string? OverridePinHash { get; private set; }

    public int? EmployeeId { get; private set; }

    public bool IsActive { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTime? LockoutEndUtc { get; private set; }

    public DateTime? LastLoginUtc { get; private set; }

    public bool MustChangePassword { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public int? CreatedByUserId { get; private set; }

    public DateTime? UpdatedAtUtc { get; private set; }

    public int? UpdatedByUserId { get; private set; }

    public byte[] RowVersion { get; private set; }

    public IReadOnlyCollection<UserRole> Roles => _roles;

    public static string NormalizeUsername(string username) => username.Trim().ToLowerInvariant();

    public bool IsLockedOut(DateTime nowUtc) => LockoutEndUtc is { } end && end > nowUtc;

    /// <summary>Records a failed password attempt. Returns true when this attempt triggered a lockout.</summary>
    public bool RegisterFailedLogin(DateTime nowUtc, LockoutPolicy policy)
    {
        if (LockoutEndUtc is { } end && end <= nowUtc)
        {
            // The previous lockout expired: start counting again.
            LockoutEndUtc = null;
            FailedLoginCount = 0;
        }

        FailedLoginCount++;
        if (FailedLoginCount >= policy.MaxFailedAttempts)
        {
            LockoutEndUtc = nowUtc + policy.LockoutDuration;
            return true;
        }

        return false;
    }

    public void RegisterSuccessfulLogin(DateTime nowUtc)
    {
        FailedLoginCount = 0;
        LockoutEndUtc = null;
        LastLoginUtc = nowUtc;
    }

    public void Unlock(DateTime nowUtc, int byUserId)
    {
        FailedLoginCount = 0;
        LockoutEndUtc = null;
        Touch(nowUtc, byUserId);
    }

    public void ChangePasswordHash(string passwordHash, bool mustChangeOnNextLogin, DateTime nowUtc, int? byUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(passwordHash);
        PasswordHash = passwordHash;
        MustChangePassword = mustChangeOnNextLogin;
        Touch(nowUtc, byUserId);
    }

    public void RequirePasswordChange() => MustChangePassword = true;

    /// <summary>Silent upgrade of the stored hash format (no audit-relevant change).</summary>
    public void UpgradePasswordHash(string passwordHash) => PasswordHash = passwordHash;

    public void SetOverridePinHash(string? pinHash, DateTime nowUtc, int byUserId)
    {
        OverridePinHash = pinHash;
        Touch(nowUtc, byUserId);
    }

    public void Rename(string displayName, DateTime nowUtc, int byUserId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        DisplayName = displayName.Trim();
        Touch(nowUtc, byUserId);
    }

    public void SetActive(bool isActive, DateTime nowUtc, int byUserId)
    {
        IsActive = isActive;
        Touch(nowUtc, byUserId);
    }

    public bool HasRole(int roleId) => _roles.Exists(r => r.RoleId == roleId);

    public void SetRoles(IEnumerable<int> roleIds, DateTime nowUtc, int? byUserId)
    {
        var wanted = roleIds.ToHashSet();
        _roles.RemoveAll(r => !wanted.Contains(r.RoleId));
        foreach (var id in wanted.Where(id => !HasRole(id)))
        {
            _roles.Add(new UserRole(Id, id));
        }

        Touch(nowUtc, byUserId);
    }

    private void Touch(DateTime nowUtc, int? byUserId)
    {
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = byUserId;
    }
}

public sealed class UserRole
{
    private UserRole()
    {
    }

    internal UserRole(int userId, int roleId)
    {
        UserId = userId;
        RoleId = roleId;
    }

    public int UserId { get; private set; }

    public int RoleId { get; private set; }

    public Role? Role { get; private set; }
}
