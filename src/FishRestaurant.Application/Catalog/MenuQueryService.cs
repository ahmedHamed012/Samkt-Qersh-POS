using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Catalog;

namespace FishRestaurant.Application.Catalog;

/// <summary>Read model the POS screens load (Phase 3): what can be sold on one channel, right now.</summary>
public sealed class MenuQueryService(IAuthorizationService authorization, ICatalogRepository catalog)
{
    public async Task<IReadOnlyList<MenuCategory>> GetSellableMenuAsync(SalesChannels channel, CancellationToken cancellationToken = default)
    {
        authorization.DemandAuthenticated();
        var (permission, capability) = channel switch
        {
            SalesChannels.RawFish => (Permissions.Pos.Floor1Sell, StationCapability.RawFishSales),
            SalesChannels.Takeaway => (Permissions.Pos.Floor1Sell, StationCapability.TakeawaySales),
            SalesChannels.Delivery => (Permissions.Pos.Floor1Sell, StationCapability.DeliverySales),
            SalesChannels.DineIn => (Permissions.Pos.Floor2Sell, StationCapability.DineInSales),
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, "Exactly one sales channel is required."),
        };
        authorization.Demand(permission);
        authorization.DemandCapability(capability);

        var categories = await catalog.ListCategoriesAsync(cancellationToken);
        var products = await catalog.ListProductsAsync(cancellationToken);
        return MenuBuilder.Build(categories, products, channel);
    }
}

/// <summary>FR-CAT-03: channel visibility, active flags and display order, as a pure function.</summary>
public static class MenuBuilder
{
    public static IReadOnlyList<MenuCategory> Build(IEnumerable<Category> categories, IEnumerable<Product> products, SalesChannels channel)
    {
        var byCategory = products.ToLookup(p => p.CategoryId);
        return categories
            .Where(c => c.IsActive && (c.Channels & channel) == channel)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.NameAr, StringComparer.CurrentCulture)
            .Select(c => new MenuCategory(
                c.Id,
                c.NameAr,
                c.ColorHex,
                byCategory[c.Id]
                    .Where(p => p.IsSellableIn(c, channel))
                    .OrderBy(p => p.SortOrder).ThenBy(p => p.NameAr, StringComparer.CurrentCulture)
                    .Select(p => new MenuProduct(
                        p.Id,
                        p.NameAr,
                        p.DescriptionAr,
                        p.SearchName,
                        p.Unit,
                        p.SoldByWeight,
                        p.RequiresKitchen,
                        p.AllowOpenPrice,
                        p.AllowsPreparation,
                        p.IsTaxExemptIn(c),
                        p.ImageAssetId is not null,
                        p.Variants.Where(v => v.IsActive).OrderBy(v => v.SortOrder).Select(v => new MenuVariant(v.Id, v.NameAr, v.Price, v.IsDefault)).ToList(),
                        p.OptionGroups.OrderBy(l => l.SortOrder).Select(l => l.OptionGroupId).ToList()))
                    .ToList()))
            .Where(c => c.Products.Count > 0)
            .ToList();
    }
}
