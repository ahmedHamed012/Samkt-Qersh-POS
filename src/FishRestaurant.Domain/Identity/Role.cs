using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Identity;

public sealed class Role : Entity<int>
{
    private readonly List<RolePermission> _permissions = [];

    private Role()
    {
        Code = string.Empty;
        NameAr = string.Empty;
    }

    public Role(string code, string nameAr, bool isSystem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(nameAr);
        Code = code;
        NameAr = nameAr;
        IsSystem = isSystem;
    }

    public string Code { get; private set; }

    public string NameAr { get; private set; }

    /// <summary>System roles (Manager, Cashier) cannot be deleted or renamed.</summary>
    public bool IsSystem { get; private set; }

    public IReadOnlyCollection<RolePermission> Permissions => _permissions;

    public bool Grants(int permissionId) => _permissions.Exists(p => p.PermissionId == permissionId);

    /// <summary>Replaces the set of granted permissions. Returns true when something changed.</summary>
    public bool SetPermissions(IEnumerable<int> permissionIds)
    {
        var wanted = permissionIds.ToHashSet();
        var removed = _permissions.RemoveAll(p => !wanted.Contains(p.PermissionId));
        var existing = _permissions.Select(p => p.PermissionId).ToHashSet();
        var added = 0;
        foreach (var id in wanted.Where(id => !existing.Contains(id)))
        {
            _permissions.Add(new RolePermission(Id, id));
            added++;
        }

        return removed + added > 0;
    }
}

public sealed class RolePermission
{
    private RolePermission()
    {
    }

    internal RolePermission(int roleId, int permissionId)
    {
        RoleId = roleId;
        PermissionId = permissionId;
    }

    public int RoleId { get; private set; }

    public int PermissionId { get; private set; }

    public Permission? Permission { get; private set; }
}
