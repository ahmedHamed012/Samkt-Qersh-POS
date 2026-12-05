using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Catalog;

/// <summary>A menu section (FR-CAT-01). Never deleted; deactivated instead.</summary>
public sealed class Category : Entity<int>, IHasRowVersion
{
    private Category()
    {
        NameAr = string.Empty;
        ColorHex = string.Empty;
        RowVersion = [];
    }

    public Category(string nameAr, string? nameEn, int sortOrder, string colorHex, SalesChannels channels, bool isTaxExempt, DateTime nowUtc, int? byUserId)
        : this()
    {
        CreatedAtUtc = nowUtc;
        IsActive = true;
        Update(nameAr, nameEn, sortOrder, colorHex, channels, isTaxExempt, nowUtc, byUserId);
    }

    public string NameAr { get; private set; }

    public string? NameEn { get; private set; }

    public int SortOrder { get; private set; }

    /// <summary>#RRGGBB used for the POS tab and product cards.</summary>
    public string ColorHex { get; private set; }

    public SalesChannels Channels { get; private set; }

    /// <summary>D-05: products inherit this unless they override it.</summary>
    public bool IsTaxExempt { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime UpdatedAtUtc { get; private set; }

    public int? UpdatedByUserId { get; private set; }

    public byte[] RowVersion { get; private set; }

    public void Update(string nameAr, string? nameEn, int sortOrder, string colorHex, SalesChannels channels, bool isTaxExempt, DateTime nowUtc, int? byUserId)
    {
        NameAr = CatalogRules.CleanName(nameAr);
        NameEn = CatalogRules.CleanOptional(nameEn);
        SortOrder = sortOrder;
        ColorHex = colorHex.Trim().ToUpperInvariant();
        Channels = channels & SalesChannels.All;
        IsTaxExempt = isTaxExempt;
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

    private void Touch(DateTime nowUtc, int? byUserId)
    {
        UpdatedAtUtc = nowUtc;
        UpdatedByUserId = byUserId;
    }
}
