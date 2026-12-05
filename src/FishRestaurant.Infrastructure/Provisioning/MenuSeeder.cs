using System.Text.Json;
using System.Text.Json.Serialization;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FishRestaurant.Infrastructure.Provisioning;

/// <summary>
/// FR-CAT-10: imports the menu transcribed from the menu photos (<c>Seed/menu-seed.json</c>) into an empty catalog.
/// Runs from Setup only, never touches a catalog that already has categories, and imports everything in one
/// transaction. Items without a readable price are imported inactive with price 0 for the owner to complete.
/// </summary>
public static class MenuSeeder
{
    private const string ResourceName = "FishRestaurant.Infrastructure.Provisioning.Seed.menu-seed.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>The seed shipped with this build.</summary>
    public static MenuSeed Load()
    {
        using var stream = typeof(MenuSeeder).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        return JsonSerializer.Deserialize<MenuSeed>(stream, Json) ?? throw new InvalidOperationException("The menu seed is empty.");
    }

    /// <summary>Imports the menu when the catalog is empty. Returns the number of products imported (0 when skipped).</summary>
    internal static async Task<int> SeedIfEmptyAsync(AppDbContext db, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (await db.Categories.AnyAsync(cancellationToken))
        {
            return 0;
        }

        var seed = Load();
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var groups = new Dictionary<string, OptionGroup>(StringComparer.Ordinal);
            for (var i = 0; i < seed.OptionGroups.Count; i++)
            {
                var g = seed.OptionGroups[i];
                var group = new OptionGroup(g.NameAr, g.Required, g.MaxSelect, i);
                for (var j = 0; j < g.Options.Count; j++)
                {
                    group.AddOption(g.Options[j], 0m, j);
                }

                db.OptionGroups.Add(group);
                groups.Add(g.Key, group);
            }

            for (var i = 0; i < seed.PreparationMethods.Count; i++)
            {
                var m = seed.PreparationMethods[i];
                db.PreparationMethods.Add(new PreparationMethod(m.NameAr, m.Kind, m.Fee, m.RequiresKitchen, i));
            }

            var categories = new List<(Category Category, MenuSeedCategory Seed)>();
            for (var i = 0; i < seed.Categories.Count; i++)
            {
                var c = seed.Categories[i];
                var channels = c.Channels.Aggregate(SalesChannels.None, (all, ch) => all | ch);
                var category = new Category(c.NameAr, c.NameEn, (i + 1) * 10, c.Color, channels, isTaxExempt: false, nowUtc, byUserId: null);
                db.Categories.Add(category);
                categories.Add((category, c));
            }

            await db.SaveChangesAsync(ct);

            var count = 0;
            foreach (var (category, c) in categories)
            {
                for (var i = 0; i < c.Products.Count; i++)
                {
                    db.Products.Add(BuildProduct(category, c, c.Products[i], (i + 1) * 10, groups, nowUtc));
                    count++;
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return count;
        }, cancellationToken);
    }

    private static Product BuildProduct(Category category, MenuSeedCategory c, MenuSeedProduct p, int sortOrder, Dictionary<string, OptionGroup> groups, DateTime nowUtc)
    {
        var d = c.Defaults;
        var unit = p.Unit ?? d.Unit;
        var details = new ProductDetails(
            category.Id,
            p.NameAr,
            NameEn: null,
            p.Description,
            unit,
            SoldByWeight: p.SoldByWeight ?? d.SoldByWeight,
            RequiresKitchen: d.RequiresKitchen,
            TrackInventory: d.TrackInventory,
            AllowOpenPrice: false,
            AllowsPreparation: d.AllowsPreparation,
            Channels: category.Channels,
            IsTaxExempt: null,
            SortOrder: sortOrder);

        var variants = p.Variants is { Count: > 0 } list ? list : [new MenuSeedVariant(string.Empty, p.Price)];
        var product = new Product(details, variants[0].Price ?? 0m, nowUtc, byUserId: null);
        product.DefaultVariant.Rename(variants[0].NameAr, 0);
        for (var i = 1; i < variants.Count; i++)
        {
            product.AddVariant(variants[i].NameAr, variants[i].Price ?? 0m, i);
        }

        // Raw fish is priced every morning on the daily price sheet; menu items with no price wait for the owner.
        var priceMissing = !d.DailyPrice && variants.Any(v => v.Price is null);
        product.SetActive(!priceMissing, nowUtc, byUserId: null);
        if (p.OptionGroups is { Count: > 0 })
        {
            product.SetOptionGroups(p.OptionGroups.Select(key => groups[key].Id).ToList());
        }

        return product;
    }
}

public sealed record MenuSeed(
    string Source,
    IReadOnlyList<MenuSeedOptionGroup> OptionGroups,
    IReadOnlyList<MenuSeedPreparation> PreparationMethods,
    IReadOnlyList<MenuSeedCategory> Categories);

public sealed record MenuSeedOptionGroup(string Key, string NameAr, bool Required, int MaxSelect, IReadOnlyList<string> Options);

public sealed record MenuSeedPreparation(string NameAr, PreparationKind Kind, decimal Fee, bool RequiresKitchen);

public sealed record MenuSeedDefaults(
    UnitOfMeasure Unit,
    bool SoldByWeight = false,
    bool AllowsPreparation = false,
    bool TrackInventory = false,
    bool RequiresKitchen = false,
    bool DailyPrice = false);

public sealed record MenuSeedCategory(
    string NameAr,
    string? NameEn,
    string Color,
    IReadOnlyList<SalesChannels> Channels,
    MenuSeedDefaults Defaults,
    IReadOnlyList<MenuSeedProduct> Products);

public sealed record MenuSeedProduct(
    string NameAr,
    string? Description = null,
    decimal? Price = null,
    IReadOnlyList<MenuSeedVariant>? Variants = null,
    IReadOnlyList<string>? OptionGroups = null,
    UnitOfMeasure? Unit = null,
    bool? SoldByWeight = null,
    string? Verify = null);

public sealed record MenuSeedVariant(string NameAr, decimal? Price);
