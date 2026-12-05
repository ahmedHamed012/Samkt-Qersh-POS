using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Catalog;

/// <summary>
/// FR-CAT-06: the "today's fish prices" sheet. One grid for every raw-fish item and one "save all"
/// that writes one history row and one audit row per changed price, in a single transaction.
/// </summary>
public sealed class DailyPriceService(
    IAuthorizationService authorization,
    ICatalogRepository catalog,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    public async Task<IReadOnlyList<DailyPriceRow>> GetDailyPriceSheetAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var categories = (await catalog.ListCategoriesAsync(cancellationToken)).ToDictionary(c => c.Id);
        var products = await catalog.ListProductsAsync(cancellationToken);
        var sheet = products
            .Where(p => categories.TryGetValue(p.CategoryId, out var c) && IsDailyPriced(p, c))
            .OrderBy(p => categories[p.CategoryId].SortOrder)
            .ThenBy(p => p.SortOrder)
            .ThenBy(p => p.NameAr, StringComparer.CurrentCulture)
            .SelectMany(p => p.Variants.Where(v => v.IsActive).OrderBy(v => v.SortOrder).Select(v => (Product: p, Variant: v)))
            .ToList();

        var lastChanges = await catalog.GetLastPriceChangesAsync(sheet.Select(r => r.Variant.Id).ToList(), cancellationToken);
        return sheet
            .Select(r => new DailyPriceRow(
                r.Product.Id,
                r.Variant.Id,
                r.Product.NameAr,
                r.Variant.NameAr,
                categories[r.Product.CategoryId].NameAr,
                r.Variant.Price,
                r.Product.IsActive && categories[r.Product.CategoryId].IsActive,
                lastChanges.TryGetValue(r.Variant.Id, out var at) ? at : null,
                r.Variant.RowVersion))
            .ToList();
    }

    /// <summary>Applies all changed prices atomically. Returns how many prices changed.</summary>
    public async Task<Result<int>> SaveDailyPricesAsync(IReadOnlyList<DailyPriceChange> changes, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.PriceManage);
        if (changes.Any(c => !CatalogRules.IsValidPrice(c.NewPrice)))
        {
            return new Error("VAL-PRICE");
        }

        var ids = changes.Select(c => c.VariantId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        var variants = (await catalog.GetVariantsAsync(ids, cancellationToken)).ToDictionary(v => v.Id);
        if (variants.Count != ids.Count)
        {
            return DomainErrors.Catalog.VariantNotFound;
        }

        var now = clock.UtcNow;
        var changed = 0;
        foreach (var change in changes)
        {
            var variant = variants[change.VariantId];
            unitOfWork.ExpectVersion(variant, change.RowVersion);
            var oldPrice = variant.Price;
            if (variant.ChangePrice(change.NewPrice, now, currentUser.UserId, reason: null))
            {
                audit.Record(AuditActions.PriceChanged, nameof(ProductVariant), variant.Id, new { Price = oldPrice }, new { Price = change.NewPrice, variant.ProductId }, "DailyPrices");
                changed++;
            }
        }

        if (changed == 0)
        {
            return 0;
        }

        var saved = await unitOfWork.TrySaveAsync(cancellationToken);
        return saved.IsSuccess ? changed : saved.Error;
    }

    /// <summary>Raw fish sold by the kilo: the items whose price follows the market every day.</summary>
    public static bool IsDailyPriced(Product product, Category category)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(category);
        return product.SoldByWeight
            && (product.Channels & SalesChannels.RawFish) != 0
            && (category.Channels & SalesChannels.RawFish) != 0;
    }
}
