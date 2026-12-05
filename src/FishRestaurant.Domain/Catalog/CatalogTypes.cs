namespace FishRestaurant.Domain.Catalog;

/// <summary>Where a category or product is offered (FR-CAT-01/03). Stored as a tinyint bit mask.</summary>
[Flags]
#pragma warning disable CA1028 // stored as tinyint (ERD: ChannelMask)
public enum SalesChannels : byte
#pragma warning restore CA1028
{
    None = 0,
    RawFish = 1,
    Takeaway = 2,
    DineIn = 4,
    Delivery = 8,
    All = RawFish | Takeaway | DineIn | Delivery,
}

#pragma warning disable CA1028 // stored as tinyint
public enum UnitOfMeasure : byte
{
    Kg = 1,
    Piece = 2,
    Plate = 3,
    Portion = 4,
    Liter = 5,
}

/// <summary>FR-CAT-08 / D-02: raw-fish preparation. Cooking methods carry a fixed fee per order.</summary>
public enum PreparationKind : byte
{
    Cleaning = 1,
    Marination = 2,
    Cooking = 3,
}
#pragma warning restore CA1028

/// <summary>Limits shared by the domain, validators and the database configuration.</summary>
public static class CatalogRules
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 300;
    public const int ReasonMaxLength = 200;
    public const int MaxSelectLimit = 20;
    public const decimal MaxPrice = 999_999.99m;
    public const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>Money rule (ADR-010): non-negative, at most two decimals, below <see cref="MaxPrice"/>.</summary>
    public static bool IsValidPrice(decimal price) => price >= 0m && price <= MaxPrice && decimal.Round(price, 2) == price;

    public static bool IsValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= NameMaxLength;

    internal static string CleanName(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException("Name is empty or too long.", nameof(name));
        }

        return name.Trim();
    }

    internal static string? CleanOptional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    internal static decimal CheckPrice(decimal price, string paramName) =>
        IsValidPrice(price) ? price : throw new ArgumentOutOfRangeException(paramName, price, "Invalid price.");
}
