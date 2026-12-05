using FishRestaurant.Domain.Auditing;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Configuration;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Domain.Stations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FishRestaurant.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>Database collation (ERD §1): Arabic, case- and accent-insensitive.</summary>
    public const string Collation = "Arabic_100_CI_AI";

    public DbSet<User> Users => Set<User>();

    public DbSet<Role> Roles => Set<Role>();

    public DbSet<Permission> Permissions => Set<Permission>();

    public DbSet<UserRole> UserRoles => Set<UserRole>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<Workstation> Workstations => Set<Workstation>();

    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<SchemaInfo> SchemaInfo => Set<SchemaInfo>();

    public DbSet<NumberSequence> NumberSequences => Set<NumberSequence>();

    public DbSet<BinaryAsset> BinaryAssets => Set<BinaryAsset>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();

    public DbSet<ProductPriceHistory> ProductPriceHistory => Set<ProductPriceHistory>();

    public DbSet<ProductOptionGroupLink> ProductOptionGroupLinks => Set<ProductOptionGroupLink>();

    public DbSet<OptionGroup> OptionGroups => Set<OptionGroup>();

    public DbSet<Option> Options => Set<Option>();

    public DbSet<PreparationMethod> PreparationMethods => Set<PreparationMethod>();

    public DbSet<PreparationMethodPriceHistory> PreparationMethodPriceHistory => Set<PreparationMethodPriceHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation(Collation);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // ADR-010: money decimal(18,2) by default; quantities/rates override per property.
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime2(3)").HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveColumnType("datetime2(3)").HaveConversion<NullableUtcDateTimeConverter>();
        configurationBuilder.Properties<string>().AreUnicode();
    }

    /// <summary>All DateTimes are UTC (BR-TIME-01): reject local times on write, mark reads as UTC.</summary>
    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        v => ToUtc(v),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? ToUtc(v.Value) : v,
        v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}
