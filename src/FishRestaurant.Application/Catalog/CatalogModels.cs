using FishRestaurant.Domain.Catalog;

namespace FishRestaurant.Application.Catalog;

// ----- Categories -----
public sealed record CategoryDto(
    int Id, string NameAr, string? NameEn, int SortOrder, string ColorHex, SalesChannels Channels, bool IsTaxExempt, bool IsActive, int ProductCount, byte[] RowVersion);

public sealed record SaveCategoryCommand(
    int? Id, string NameAr, string? NameEn, int SortOrder, string ColorHex, SalesChannels Channels, bool IsTaxExempt, bool IsActive, byte[]? RowVersion);

// ----- Products -----
public sealed record ProductListItem(
    int Id,
    int CategoryId,
    string NameAr,
    string SearchName,
    decimal DefaultPrice,
    int ActiveVariantCount,
    UnitOfMeasure Unit,
    bool SoldByWeight,
    SalesChannels Channels,
    bool IsActive,
    bool HasImage,
    int SortOrder);

public sealed record VariantDto(int Id, string NameAr, decimal Price, bool IsDefault, int SortOrder, bool IsActive, byte[] RowVersion);

public sealed record ProductDto(
    int Id,
    ProductDetails Details,
    bool IsActive,
    bool HasImage,
    IReadOnlyList<VariantDto> Variants,
    IReadOnlyList<int> OptionGroupIds,
    byte[] RowVersion);

/// <summary>A variant row from the editor. Id null = new. The list order becomes the display order.</summary>
public sealed record VariantInput(int? Id, string NameAr, decimal Price, bool IsDefault, bool IsActive, byte[]? RowVersion = null);

public sealed record SaveProductCommand(
    int? Id,
    ProductDetails Details,
    bool IsActive,
    IReadOnlyList<VariantInput> Variants,
    IReadOnlyList<int> OptionGroupIds,
    byte[]? RowVersion,
    string? PriceChangeReason = null);

public sealed record PriceHistoryEntry(DateTime ChangedAtUtc, decimal OldPrice, decimal NewPrice, string? ChangedBy, string? Reason);

// ----- Daily price sheet (FR-CAT-06) -----
public sealed record DailyPriceRow(
    int ProductId, int VariantId, string ProductNameAr, string VariantNameAr, string CategoryNameAr, decimal Price, bool IsActive, DateTime? LastChangedUtc, byte[] RowVersion);

public sealed record DailyPriceChange(int VariantId, decimal NewPrice, byte[] RowVersion);

// ----- Option groups and preparation -----
public sealed record OptionDto(int Id, string NameAr, decimal PriceDelta, bool IsActive);

public sealed record OptionGroupDto(int Id, string NameAr, bool IsRequired, int MaxSelect, int SortOrder, bool IsActive, IReadOnlyList<OptionDto> Options, byte[] RowVersion);

public sealed record OptionInput(int? Id, string NameAr, decimal PriceDelta, bool IsActive);

public sealed record SaveOptionGroupCommand(
    int? Id, string NameAr, bool IsRequired, int MaxSelect, int SortOrder, bool IsActive, IReadOnlyList<OptionInput> Options, byte[]? RowVersion);

public sealed record PreparationMethodDto(int Id, string NameAr, PreparationKind Kind, decimal Fee, bool RequiresKitchen, int SortOrder, bool IsActive, byte[] RowVersion);

public sealed record SavePreparationMethodCommand(
    int? Id, string NameAr, PreparationKind Kind, decimal Fee, bool RequiresKitchen, int SortOrder, bool IsActive, byte[]? RowVersion);

// ----- Sellable menu (read model for the POS, Phase 3) -----
public sealed record MenuVariant(int Id, string NameAr, decimal Price, bool IsDefault);

public sealed record MenuProduct(
    int Id,
    string NameAr,
    string? DescriptionAr,
    string SearchName,
    UnitOfMeasure Unit,
    bool SoldByWeight,
    bool RequiresKitchen,
    bool AllowOpenPrice,
    bool AllowsPreparation,
    bool IsTaxExempt,
    bool HasImage,
    IReadOnlyList<MenuVariant> Variants,
    IReadOnlyList<int> OptionGroupIds);

public sealed record MenuCategory(int Id, string NameAr, string ColorHex, IReadOnlyList<MenuProduct> Products);
