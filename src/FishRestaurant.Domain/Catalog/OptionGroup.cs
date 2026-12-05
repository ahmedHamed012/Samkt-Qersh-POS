using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Catalog;

/// <summary>
/// A choice offered with a product (FR-CAT-05), for example the sauce, pasta type or rice. Required groups
/// need one pick; <see cref="MaxSelect"/> = 1 means a single choice.
/// </summary>
public sealed class OptionGroup : Entity<int>, IHasRowVersion
{
    private readonly List<Option> _options = [];

    private OptionGroup()
    {
        NameAr = string.Empty;
        RowVersion = [];
    }

    public OptionGroup(string nameAr, bool isRequired, int maxSelect, int sortOrder)
        : this()
    {
        IsActive = true;
        Update(nameAr, isRequired, maxSelect, sortOrder);
    }

    public string NameAr { get; private set; }

    public bool IsRequired { get; private set; }

    public byte MinSelect { get; private set; }

    public byte MaxSelect { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public byte[] RowVersion { get; private set; }

    public IReadOnlyList<Option> Options => _options;

    public void Update(string nameAr, bool isRequired, int maxSelect, int sortOrder)
    {
        if (maxSelect is < 1 or > CatalogRules.MaxSelectLimit)
        {
            throw new ArgumentOutOfRangeException(nameof(maxSelect));
        }

        NameAr = CatalogRules.CleanName(nameAr);
        IsRequired = isRequired;
        MinSelect = (byte)(isRequired ? 1 : 0);
        MaxSelect = (byte)maxSelect;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    public Option AddOption(string nameAr, decimal priceDelta, int sortOrder)
    {
        var option = new Option(nameAr, priceDelta, sortOrder);
        _options.Add(option);
        return option;
    }
}

/// <summary>One choice inside an option group, with an optional price added to the line.</summary>
public sealed class Option : Entity<int>
{
    private Option()
    {
        NameAr = string.Empty;
    }

    internal Option(string nameAr, decimal priceDelta, int sortOrder)
        : this()
    {
        IsActive = true;
        Update(nameAr, priceDelta, sortOrder);
    }

    public int OptionGroupId { get; private set; }

    public string NameAr { get; private set; }

    public decimal PriceDelta { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(string nameAr, decimal priceDelta, int sortOrder)
    {
        NameAr = CatalogRules.CleanName(nameAr);
        PriceDelta = CatalogRules.CheckPrice(priceDelta, nameof(priceDelta));
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;
}

/// <summary>
/// Raw-fish preparation (FR-CAT-08): cleaning, marination or a cooking method. D-02: the fee is fixed per order,
/// not per kilo. Fee changes keep a history.
/// </summary>
public sealed class PreparationMethod : Entity<int>, IHasRowVersion
{
    private readonly List<PreparationMethodPriceHistory> _feeHistory = [];

    private PreparationMethod()
    {
        NameAr = string.Empty;
        RowVersion = [];
    }

    public PreparationMethod(string nameAr, PreparationKind kind, decimal fixedFeePerOrder, bool requiresKitchen, int sortOrder)
        : this()
    {
        FixedFeePerOrder = CatalogRules.CheckPrice(fixedFeePerOrder, nameof(fixedFeePerOrder));
        IsActive = true;
        Update(nameAr, kind, requiresKitchen, sortOrder);
    }

    public string NameAr { get; private set; }

    public PreparationKind Kind { get; private set; }

    public decimal FixedFeePerOrder { get; private set; }

    public bool RequiresKitchen { get; private set; }

    public int SortOrder { get; private set; }

    public bool IsActive { get; private set; }

    public byte[] RowVersion { get; private set; }

    public IReadOnlyList<PreparationMethodPriceHistory> FeeHistory => _feeHistory;

    public void Update(string nameAr, PreparationKind kind, bool requiresKitchen, int sortOrder)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        NameAr = CatalogRules.CleanName(nameAr);
        Kind = kind;
        RequiresKitchen = requiresKitchen;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    /// <summary>Changes the fee and appends a history row. Returns false when unchanged.</summary>
    public bool ChangeFee(decimal newFee, DateTime nowUtc, int? byUserId)
    {
        CatalogRules.CheckPrice(newFee, nameof(newFee));
        if (newFee == FixedFeePerOrder)
        {
            return false;
        }

        _feeHistory.Add(new PreparationMethodPriceHistory(FixedFeePerOrder, newFee, nowUtc, byUserId));
        FixedFeePerOrder = newFee;
        return true;
    }
}

/// <summary>Append-only record of a preparation fee change.</summary>
public sealed class PreparationMethodPriceHistory : Entity<long>
{
    private PreparationMethodPriceHistory()
    {
    }

    internal PreparationMethodPriceHistory(decimal oldFee, decimal newFee, DateTime changedAtUtc, int? changedByUserId)
    {
        OldFee = oldFee;
        NewFee = newFee;
        ChangedAtUtc = changedAtUtc;
        ChangedByUserId = changedByUserId;
    }

    public int PreparationMethodId { get; private set; }

    public decimal OldFee { get; private set; }

    public decimal NewFee { get; private set; }

    public DateTime ChangedAtUtc { get; private set; }

    public int? ChangedByUserId { get; private set; }
}
