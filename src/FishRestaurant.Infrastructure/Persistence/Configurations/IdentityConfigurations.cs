using FishRestaurant.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FishRestaurant.Infrastructure.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> b)
    {
        b.ToTable("Users");
        b.HasKey(u => u.Id);
        b.Property(u => u.Username).HasMaxLength(32).IsRequired();
        b.HasIndex(u => u.Username).IsUnique();
        b.Property(u => u.DisplayName).HasMaxLength(100).IsRequired();
        b.Property(u => u.PasswordHash).HasMaxLength(256).IsRequired().IsUnicode(false);
        b.Property(u => u.OverridePinHash).HasMaxLength(256).IsUnicode(false);
        b.Property(u => u.RowVersion).IsRowVersion();

        // Employees arrive in Phase 8; the FK is added then.
        b.Property(u => u.EmployeeId);

        b.HasMany(u => u.Roles).WithOne().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(u => u.Roles).HasField("_roles").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.HasOne<User>().WithMany().HasForeignKey(u => u.CreatedByUserId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<User>().WithMany().HasForeignKey(u => u.UpdatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> b)
    {
        b.ToTable("UserRoles");
        b.HasKey(r => new { r.UserId, r.RoleId });
        b.HasOne(r => r.Role).WithMany().HasForeignKey(r => r.RoleId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> b)
    {
        b.ToTable("Roles");
        b.HasKey(r => r.Id);
        b.Property(r => r.Code).HasMaxLength(50).IsRequired().IsUnicode(false);
        b.HasIndex(r => r.Code).IsUnique();
        b.Property(r => r.NameAr).HasMaxLength(100).IsRequired();
        b.HasMany(r => r.Permissions).WithOne().HasForeignKey(p => p.RoleId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(r => r.Permissions).HasField("_permissions").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("RolePermissions");
        b.HasKey(p => new { p.RoleId, p.PermissionId });
        b.HasOne(p => p.Permission).WithMany().HasForeignKey(p => p.PermissionId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> b)
    {
        b.ToTable("Permissions");
        b.HasKey(p => p.Id);
        b.Property(p => p.Code).HasMaxLength(100).IsRequired().IsUnicode(false);
        b.HasIndex(p => p.Code).IsUnique();
        b.Property(p => p.DescriptionAr).HasMaxLength(200).IsRequired();
    }
}

internal sealed class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> b)
    {
        b.ToTable("UserSessions", t => t.HasCheckConstraint("CK_UserSessions_EndReason", "[EndReason] IS NULL OR [EndReason] BETWEEN 1 AND 4"));
        b.HasKey(s => s.Id);
        b.Ignore(s => s.IsOpen);
        b.HasOne<User>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<FishRestaurant.Domain.Stations.Workstation>().WithMany().HasForeignKey(s => s.WorkstationId).OnDelete(DeleteBehavior.NoAction);

        // One open login per workstation.
        b.HasIndex(s => s.WorkstationId).IsUnique().HasFilter("[LogoutUtc] IS NULL").HasDatabaseName("UX_UserSessions_OpenPerWorkstation");
        b.HasIndex(s => new { s.UserId, s.LoginUtc });
    }
}
