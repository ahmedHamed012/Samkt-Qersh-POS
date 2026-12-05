using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Domain.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FishRestaurant.Infrastructure.Persistence.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> b)
    {
        b.ToTable("Categories", t =>
        {
            t.HasCheckConstraint("CK_Categories_ChannelMask", "[ChannelMask] BETWEEN 0 AND 15");
            t.HasCheckConstraint("CK_Categories_ColorHex", "[ColorHex] LIKE '#[0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]'");
        });
        b.HasKey(c => c.Id);
        b.Property(c => c.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.HasIndex(c => c.NameAr).IsUnique();
        b.Property(c => c.NameEn).HasMaxLength(CatalogRules.NameMaxLength);
        b.Property(c => c.ColorHex).HasMaxLength(7).IsRequired().IsUnicode(false);
        b.Property(c => c.Channels).HasColumnName("ChannelMask");
        b.Property(c => c.RowVersion).IsRowVersion();
        b.HasOne<User>().WithMany().HasForeignKey(c => c.UpdatedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products", t =>
        {
            t.HasCheckConstraint("CK_Products_ChannelMask", "[ChannelMask] BETWEEN 0 AND 15");
            t.HasCheckConstraint("CK_Products_Unit", "[UnitOfMeasure] BETWEEN 1 AND 5");
        });
        b.HasKey(p => p.Id);
        b.Property(p => p.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.Property(p => p.NameEn).HasMaxLength(CatalogRules.NameMaxLength);
        b.Property(p => p.DescriptionAr).HasMaxLength(CatalogRules.DescriptionMaxLength);
        b.Property(p => p.SearchName).HasMaxLength((CatalogRules.NameMaxLength * 2) + 1).IsRequired();
        b.Property(p => p.Unit).HasColumnName("UnitOfMeasure");
        b.Property(p => p.Channels).HasColumnName("ChannelMask");
        b.Property(p => p.RowVersion).IsRowVersion();
        b.HasIndex(p => new { p.CategoryId, p.NameAr }).IsUnique();
        b.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<BinaryAsset>().WithMany().HasForeignKey(p => p.ImageAssetId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<User>().WithMany().HasForeignKey(p => p.UpdatedByUserId).OnDelete(DeleteBehavior.NoAction);

        b.HasMany(p => p.Variants).WithOne().HasForeignKey(v => v.ProductId).OnDelete(DeleteBehavior.NoAction);
        b.Navigation(p => p.Variants).HasField("_variants").UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(p => p.DefaultVariant);

        b.HasMany(p => p.OptionGroups).WithOne().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(p => p.OptionGroups).HasField("_optionGroups").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ProductVariantConfiguration : IEntityTypeConfiguration<ProductVariant>
{
    public void Configure(EntityTypeBuilder<ProductVariant> b)
    {
        b.ToTable("ProductVariants", t => t.HasCheckConstraint("CK_ProductVariants_Price", "[Price] >= 0"));
        b.HasKey(v => v.Id);
        b.Property(v => v.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.Property(v => v.RowVersion).IsRowVersion();
        b.HasIndex(v => v.ProductId);
        b.HasMany(v => v.PriceHistory).WithOne().HasForeignKey(h => h.ProductVariantId).OnDelete(DeleteBehavior.NoAction);
        b.Navigation(v => v.PriceHistory).HasField("_priceHistory").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ProductPriceHistoryConfiguration : IEntityTypeConfiguration<ProductPriceHistory>
{
    public void Configure(EntityTypeBuilder<ProductPriceHistory> b)
    {
        b.ToTable("ProductPriceHistory");
        b.HasKey(h => h.Id);
        b.Property(h => h.Reason).HasMaxLength(CatalogRules.ReasonMaxLength);
        b.HasIndex(h => new { h.ProductVariantId, h.ChangedAtUtc });
        b.HasOne<User>().WithMany().HasForeignKey(h => h.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class ProductOptionGroupLinkConfiguration : IEntityTypeConfiguration<ProductOptionGroupLink>
{
    public void Configure(EntityTypeBuilder<ProductOptionGroupLink> b)
    {
        b.ToTable("ProductOptionGroupLinks");
        b.HasKey(l => new { l.ProductId, l.OptionGroupId });
        b.HasOne<OptionGroup>().WithMany().HasForeignKey(l => l.OptionGroupId).OnDelete(DeleteBehavior.NoAction);
    }
}

internal sealed class OptionGroupConfiguration : IEntityTypeConfiguration<OptionGroup>
{
    public void Configure(EntityTypeBuilder<OptionGroup> b)
    {
        b.ToTable("OptionGroups", t => t.HasCheckConstraint("CK_OptionGroups_Select", "[MaxSelect] >= 1 AND [MinSelect] <= [MaxSelect]"));
        b.HasKey(g => g.Id);
        b.Property(g => g.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.HasIndex(g => g.NameAr).IsUnique();
        b.Property(g => g.RowVersion).IsRowVersion();
        b.HasMany(g => g.Options).WithOne().HasForeignKey(o => o.OptionGroupId).OnDelete(DeleteBehavior.NoAction);
        b.Navigation(g => g.Options).HasField("_options").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class OptionConfiguration : IEntityTypeConfiguration<Option>
{
    public void Configure(EntityTypeBuilder<Option> b)
    {
        b.ToTable("Options", t => t.HasCheckConstraint("CK_Options_PriceDelta", "[PriceDelta] >= 0"));
        b.HasKey(o => o.Id);
        b.Property(o => o.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.HasIndex(o => o.OptionGroupId);
    }
}

internal sealed class PreparationMethodConfiguration : IEntityTypeConfiguration<PreparationMethod>
{
    public void Configure(EntityTypeBuilder<PreparationMethod> b)
    {
        b.ToTable("PreparationMethods", t =>
        {
            t.HasCheckConstraint("CK_PreparationMethods_Kind", "[Kind] BETWEEN 1 AND 3");
            t.HasCheckConstraint("CK_PreparationMethods_Fee", "[FixedFeePerOrder] >= 0");
        });
        b.HasKey(m => m.Id);
        b.Property(m => m.NameAr).HasMaxLength(CatalogRules.NameMaxLength).IsRequired();
        b.HasIndex(m => m.NameAr).IsUnique();
        b.Property(m => m.RowVersion).IsRowVersion();
        b.HasMany(m => m.FeeHistory).WithOne().HasForeignKey(h => h.PreparationMethodId).OnDelete(DeleteBehavior.NoAction);
        b.Navigation(m => m.FeeHistory).HasField("_feeHistory").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class PreparationMethodPriceHistoryConfiguration : IEntityTypeConfiguration<PreparationMethodPriceHistory>
{
    public void Configure(EntityTypeBuilder<PreparationMethodPriceHistory> b)
    {
        b.ToTable("PreparationMethodPriceHistory");
        b.HasKey(h => h.Id);
        b.HasIndex(h => new { h.PreparationMethodId, h.ChangedAtUtc });
        b.HasOne<User>().WithMany().HasForeignKey(h => h.ChangedByUserId).OnDelete(DeleteBehavior.NoAction);
    }
}
