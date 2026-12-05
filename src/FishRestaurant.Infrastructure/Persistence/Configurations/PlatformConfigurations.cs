using FishRestaurant.Domain.Auditing;
using FishRestaurant.Domain.Configuration;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Domain.Stations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FishRestaurant.Infrastructure.Persistence.Configurations;

internal sealed class WorkstationConfiguration : IEntityTypeConfiguration<Workstation>
{
    public void Configure(EntityTypeBuilder<Workstation> b)
    {
        b.ToTable("Workstations", t => t.HasCheckConstraint("CK_Workstations_StationType", "[StationType] IN (1, 2)"));
        b.HasKey(w => w.Id);
        b.Property(w => w.Name).HasMaxLength(50).IsRequired();
        b.HasIndex(w => w.Name).IsUnique();
        b.Property(w => w.MachineName).HasMaxLength(64).IsRequired();
        b.HasIndex(w => w.MachineName);
        b.Property(w => w.AgentVersion).HasMaxLength(32).IsUnicode(false);
        b.Property(w => w.AppVersion).HasMaxLength(32).IsUnicode(false);
        b.Property(w => w.RowVersion).IsRowVersion();

        // Only one PC hosts the database.
        b.HasIndex(w => w.IsPrimary).IsUnique().HasFilter("[IsPrimary] = 1").HasDatabaseName("UX_Workstations_SinglePrimary");
    }
}

internal sealed class ApplicationSettingConfiguration : IEntityTypeConfiguration<ApplicationSetting>
{
    public void Configure(EntityTypeBuilder<ApplicationSetting> b)
    {
        b.ToTable("ApplicationSettings");
        b.HasKey(s => s.Id);
        b.Property(s => s.Key).HasMaxLength(100).IsRequired().IsUnicode(false);
        b.HasIndex(s => s.Key).IsUnique();
        b.Property(s => s.Value).HasMaxLength(4000).IsRequired();
        b.Property(s => s.ValueType).HasMaxLength(20).IsRequired().IsUnicode(false);
        b.Property(s => s.RowVersion).IsRowVersion();
        b.HasOne<User>().WithMany().HasForeignKey(s => s.UpdatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.HasKey(a => a.Id);
        b.Property(a => a.Action).HasMaxLength(100).IsRequired().IsUnicode(false);
        b.Property(a => a.EntityType).HasMaxLength(100).IsRequired().IsUnicode(false);
        b.Property(a => a.EntityId).HasMaxLength(64);
        b.Property(a => a.Reason).HasMaxLength(500);
        b.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<User>().WithMany().HasForeignKey(a => a.AuthorizedByUserId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Workstation>().WithMany().HasForeignKey(a => a.WorkstationId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(a => a.AtUtc);
        b.HasIndex(a => new { a.EntityType, a.EntityId });
    }
}

internal sealed class SchemaInfoConfiguration : IEntityTypeConfiguration<SchemaInfo>
{
    public void Configure(EntityTypeBuilder<SchemaInfo> b)
    {
        b.ToTable("SchemaInfo", t => t.HasCheckConstraint("CK_SchemaInfo_Singleton", "[Id] = 1"));
        b.HasKey(s => s.Id);
        b.Property(s => s.Id).ValueGeneratedNever();
        b.Property(s => s.MinAppVersion).HasMaxLength(32).IsRequired().IsUnicode(false);
        b.Property(s => s.LastMigrationId).HasMaxLength(150).IsRequired().IsUnicode(false);
    }
}

internal sealed class NumberSequenceConfiguration : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> b)
    {
        b.ToTable("NumberSequences");
        b.HasKey(s => new { s.Name, s.BusinessDate });
        b.Property(s => s.Name).HasMaxLength(50).IsUnicode(false);
    }
}

internal sealed class BinaryAssetConfiguration : IEntityTypeConfiguration<BinaryAsset>
{
    public void Configure(EntityTypeBuilder<BinaryAsset> b)
    {
        b.ToTable("BinaryAssets");
        b.HasKey(a => a.Id);
        b.Property(a => a.Kind).HasMaxLength(50).IsRequired().IsUnicode(false);
        b.Property(a => a.ContentType).HasMaxLength(100).IsRequired().IsUnicode(false);
        b.Property(a => a.Sha256).HasMaxLength(64).IsRequired().IsUnicode(false);
        b.Property(a => a.Data).IsRequired();
        b.HasIndex(a => a.Kind);
    }
}
