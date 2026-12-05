using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Text;

namespace FishRestaurant.Domain.Catalog;

/// <summary>Editable product fields (FR-CAT-02). Prices live on the variants.</summary>
public sealed record ProductDetails(
    int CategoryId,
    string NameAr,
    string? NameEn,
    string? DescriptionAr,
    UnitOfMeasure Unit,
    bool SoldByWeight,
    bool RequiresKitchen,
    bool TrackInventory,
    bool AllowOpenPrice,
    bool AllowsPreparation,
    SalesChannels Channels,
    bool? IsTaxExempt,
    int SortOrder);

/// <summary>
/// A sellable item. Every product has at least one variant and exactly one default variant (ERD §4);
/// simple products have a single unnamed variant. Never deleted; deactivated instead.
/// </summary>
public sealed class Product : Entity<int>, IHasRowVersion
{
    private readonly List<ProductVariant> _variants = [];
    private readonly List<ProductOptionGroupLink> _optionGroups = [];

    private Product()
    {
        NameAr = string.Empty;
        SearchName = string.Empty;
        RowVersion = [];
    }

    public Product(ProductDetails details, decimal defaultPrice, DateTime nowUtc, int? byUserId)
        : this()
    {
        CreatedAtUtc = nowUtc;
        IsActive = true;
        UpdateDetails(details, nowUtc, byUserId);
        _variants.Add(new ProductVariant(string.Empty, defaultPrice, isDefault: true, sortOrder: 0));
    }

    public int CategoryId { get; private set; }

    public string NameAr { get; private set; }

    public string? NameEn { get; private set; }

    public string? DescriptionAr { get; private set; }

    /// <summary>Normalised Arabic + English name for fast POS search (<see cref="ArabicText.NormalizeForSearch"/>).</summary>
    public string SearchName { get; private set; }

    public UnitOfMeasure Unit { get; private set; }

    public bool SoldByWeight { get; private set; }

    public bool RequiresKitchen { get; private set; }

    public bool TrackInventory { get; private set; }

    public bool AllowOpenPrice { get; private set; }

    /// <summary>Raw fish: cleaning, marination and cooking can be chosen (FR-CAT-08).</summary>
    public bool AllowsPreparation { get; private set; }

    public SalesChannels Channels { get; private set; }

    /// <summary>D-05: null = inherit the category's flag.</summary>
    public bool? IsTaxExempt { get; private set; }

    public int? ImageAssetId { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public int? UpdatedByUserId { get; private set; }

    public byte[] RowVersion { get; private set; }

    public IReadOnlyList<ProductVariant> Variants => _variants;

    public IReadOnlyList<ProductOptionGroupLink> OptionGroups => _optionGroups;

    public ProductVariant DefaultVariant => _variants.Single(v => v.IsDefault);

    public void UpdateDetails(ProductDetails details, DateTime nowUtc, int? byUserId)
    {
        ArgumentNullException.ThrowIfNull(details);
        CategoryId = details.CategoryId;
        NameAr = CatalogRules.CleanName(details.NameAr);
        NameEn = CatalogRules.CleanOptional(details.NameEn);
        DescriptionAr = CatalogRules.CleanOptional(details.DescriptionAr);
        SearchName = ArabicText.NormalizeForSearch(NameAr + " " + NameEn);
        Unit = details.Unit;
        SoldByWeight = details.SoldByWeight;
        RequiresKitchen = details.RequiresKitchen;
        TrackInventory = details.TrackInventory;
        AllowOpenPrice = details.AllowOpenPrice;
        AllowsPreparation = details.AllowsPreparation;
        Channels = details.Channels & SalesChannels.All;
        IsTaxExempt = details.IsTaxExempt;
        SortOrder = details.SortOrder;
        Touch(nowUtc, byUserId);
    }

    public void SetActive(bool isActive, DateTime nowUtc, int? byUserId)
    {
        if (IsActive != isActive)
        {
            IsActive = isActive;
            Touch(nowUtc, byUserId);
        }
    }

    public void SetImage(int? imageAssetId, DateTime nowUtc, int? byUserId)
    {
        ImageAssetId = imageAssetId;
        Touch(nowUtc, byUserId);
    }

    public ProductVariant AddVariant(string nameAr, decimal price, int sortOrder)
    {
        var variant = new ProductVariant(nameAr, price, isDefault: false, sortOrder);
        _variants.Add(variant);
        return variant;
    }

    /// <summary>Makes <paramref name="variant"/> the only default variant.</summary>
    public void SetDefaultVariant(ProductVariant variant)
    {
        if (!_variants.Contains(variant))
        {
            throw new ArgumentException("The variant belongs to another product.", nameof(variant));
        }

        foreach (var v in _variants)
        {
            v.MarkDefault(ReferenceEquals(v, variant));
        }
    }

    /// <summary>Replaces the linked option groups; the list order becomes the display order.</summary>
    public void SetOptionGroups(IReadOnlyList<int> optionGroupIds)
    {
        ArgumentNullException.ThrowIfNull(optionGroupIds);
        var wanted = optionGroupIds.Distinct().ToList();
        _optionGroups.RemoveAll(l => !wanted.Contains(l.OptionGroupId));
        for (var i = 0; i < wanted.Count; i++)
        {
            var link = _optionGroups.Find(l => l.OptionGroupId == wanted[i]);
            if (link is null)
            {
                _optionGroups.Add(new ProductOptionGroupLink(wanted[i], i));
            }
            else
            {
                link.Reorder(i);
            }
        }
    }

    /// <summary>
    /// Variant invariants: at least one active variant, exactly one default, the default is active,
    /// and active variants have distinct names (a name is required when there are several).
    /// </summary>
    public bool HasValidVariants()
    {
        var active = _variants.Where(v => v.IsActive).ToList();
        if (active.Count == 0 || _variants.Count(v => v.IsDefault) != 1 || !DefaultVariant.IsActive)
        {
            return false;
        }

        if (active.Count == 1)
        {
            return true;
        }

        var names = active.Select(v => ArabicText.NormalizeForSearch(v.NameAr)).ToList();
        return names.All(n => n.Length > 0) && names.Distinct(StringComparer.Ordinal).Count() == names.Count;
    }

    /// <summary>D-05: the effective tax exemption.</summary>
    public bool IsTaxExemptIn(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        return IsTaxExempt ?? category.IsTaxExempt;
    }

    /// <summary>FR-CAT-03: a product is offered on a channel only when both it and its category allow it and both are active.</summary>
    public bool IsSellableIn(Category category, SalesChannels channel)
    {
        ArgumentNullException.ThrowIfNull(category);
        return channel != SalesChannels.None
            && IsActive
            && category.IsActive
            && category.Id == CategoryId
            && (Channels & category.Channels & channel) == channel
            && _variants.Any(v => v.IsActive);
    }

    private void Touch(DateTime nowUtc, int? byUserId)
    {
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = byUserId;
    }
}

/// <summary>A priced form of a product (FR-CAT-04): بلدي / فرنساوي, وسط / كبير, or the single default.</summary>
public sealed class ProductVariant : Entity<int>, IHasRowVersion
{
    private readonly List<ProductPriceHistory> _priceHistory = [];

    private ProductVariant()
    {
        NameAr = string.Empty;
        RowVersion = [];
    }

    internal ProductVariant(string nameAr, decimal price, bool isDefault, int sortOrder)
        : this()
    {
        NameAr = nameAr?.Trim() ?? string.Empty;
        Price = CatalogRules.CheckPrice(price, nameof(price));
        IsDefault = isDefault;
        SortOrder = sortOrder;
        IsActive = true;
    }

    public int ProductId { get; private set; }

    /// <summary>Empty for the single default variant of a simple product.</summary>
    public string NameAr { get; private set; }

    /// <summary>Current price (decimal 18,2). Order lines snapshot it, so changes never touch existing orders (EC-05).</summary>
    public decimal Price { get; private set; }

    public bool IsDefault { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public byte[] RowVersion { get; private set; }

    /// <summary>New history rows only; existing history is never loaded or modified through the aggregate.</summary>
    public IReadOnlyList<ProductPriceHistory> PriceHistory => _priceHistory;

    public void Rename(string nameAr, int sortOrder)
    {
        if ((nameAr?.Trim().Length ?? 0) > CatalogRules.NameMaxLength)
        {
            throw new ArgumentException("Name too long.", nameof(nameAr));
        }

        NameAr = nameAr?.Trim() ?? string.Empty;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    /// <summary>FR-CAT-07: changes the price and appends a history row. Returns false when the price is unchanged.</summary>
    public bool ChangePrice(decimal newPrice, DateTime nowUtc, int? byUserId, string? reason)
    {
        CatalogRules.CheckPrice(newPrice, nameof(newPrice));
        if (newPrice == Price)
        {
            return false;
        }

        _priceHistory.Add(new ProductPriceHistory(Price, newPrice, nowUtc, byUserId, reason));
        Price = newPrice;
        return true;
    }

    internal void MarkDefault(bool isDefault) => IsDefault = isDefault;
}

/// <summary>Append-only record of a variant price change (FR-CAT-07). The app role cannot update or delete it.</summary>
public sealed class ProductPriceHistory : Entity<long>
{
    private ProductPriceHistory()
    {
    }

    internal ProductPriceHistory(decimal oldPrice, decimal newPrice, DateTime changedAtUtc, int? changedByUserId, string? reason)
    {
        OldPrice = oldPrice;
        NewPrice = newPrice;
        ChangedAtUtc = changedAtUtc;
        ChangedByUserId = changedByUserId;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()[..Math.Min(reason.Trim().Length, CatalogRules.ReasonMaxLength)];
    }

    public int ProductVariantId { get; private set; }

    public decimal OldPrice { get; private set; }

    public decimal NewPrice { get; private set; }

    public DateTime ChangedAtUtc { get; private set; }

    public int? ChangedByUserId { get; private set; }

    public string? Reason { get; private set; }
}

/// <summary>Links a product to an option group, with its display order.</summary>
public sealed class ProductOptionGroupLink
{
    private ProductOptionGroupLink()
    {
    }

    internal ProductOptionGroupLink(int optionGroupId, int sortOrder)
    {
        OptionGroupId = optionGroupId;
        SortOrder = sortOrder;
    }

    public int ProductId { get; private set; }

    public int OptionGroupId { get; private set; }

    public int SortOrder { get; private set; }

    internal void Reorder(int sortOrder) => SortOrder = sortOrder;
}
