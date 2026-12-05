using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Catalog;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Platform;
using Microsoft.EntityFrameworkCore;

namespace FishRestaurant.Infrastructure.Persistence.Repositories;

internal sealed class CatalogRepository(AppDbContext db) : ICatalogRepository
{
    public async Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken = default) =>
        await db.Categories.AsNoTracking().ToListAsync(cancellationToken);

    public Task<Category?> GetCategoryAsync(int id, CancellationToken cancellationToken = default) =>
        db.Categories.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> CategoryNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default) =>
        db.Categories.AnyAsync(c => c.NameAr == nameAr && (exceptId == null || c.Id != exceptId), cancellationToken);

    public async Task<IReadOnlyDictionary<int, int>> CountProductsByCategoryAsync(CancellationToken cancellationToken = default) =>
        await db.Products.GroupBy(p => p.CategoryId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

    public void Add(Category category) => db.Categories.Add(category);

    public async Task<IReadOnlyList<Product>> ListProductsAsync(CancellationToken cancellationToken = default) =>
        await db.Products.Include(p => p.Variants).Include(p => p.OptionGroups).AsNoTracking().AsSplitQuery().ToListAsync(cancellationToken);

    public Task<Product?> GetProductAsync(int id, CancellationToken cancellationToken = default) =>
        db.Products.Include(p => p.Variants).Include(p => p.OptionGroups).AsSplitQuery().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public async Task<IReadOnlyList<(int Id, string NameAr)>> ListProductNamesAsync(int categoryId, CancellationToken cancellationToken = default) =>
        (await db.Products.Where(p => p.CategoryId == categoryId).Select(p => new { p.Id, p.NameAr }).ToListAsync(cancellationToken))
            .Select(p => (p.Id, p.NameAr))
            .ToList();

    public void Add(Product product) => db.Products.Add(product);

    public async Task<IReadOnlyList<ProductVariant>> GetVariantsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        await db.ProductVariants.Where(v => ids.Contains(v.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PriceHistoryEntry>> GetPriceHistoryAsync(int variantId, int take, CancellationToken cancellationToken = default) =>
        await (from h in db.ProductPriceHistory
               where h.ProductVariantId == variantId
               join u in db.Users on h.ChangedByUserId equals u.Id into users
               from u in users.DefaultIfEmpty()
               orderby h.ChangedAtUtc descending, h.Id descending
               select new PriceHistoryEntry(h.ChangedAtUtc, h.OldPrice, h.NewPrice, u != null ? u.DisplayName : null, h.Reason))
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<int, DateTime>> GetLastPriceChangesAsync(IReadOnlyCollection<int> variantIds, CancellationToken cancellationToken = default) =>
        await db.ProductPriceHistory
            .Where(h => variantIds.Contains(h.ProductVariantId))
            .GroupBy(h => h.ProductVariantId)
            .Select(g => new { g.Key, Last = g.Max(h => h.ChangedAtUtc) })
            .ToDictionaryAsync(x => x.Key, x => x.Last, cancellationToken);

    public async Task<IReadOnlyList<OptionGroup>> ListOptionGroupsAsync(CancellationToken cancellationToken = default) =>
        await db.OptionGroups.Include(g => g.Options).AsNoTracking().ToListAsync(cancellationToken);

    public Task<OptionGroup?> GetOptionGroupAsync(int id, CancellationToken cancellationToken = default) =>
        db.OptionGroups.Include(g => g.Options).FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public Task<bool> OptionGroupNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default) =>
        db.OptionGroups.AnyAsync(g => g.NameAr == nameAr && (exceptId == null || g.Id != exceptId), cancellationToken);

    public Task<int> CountOptionGroupsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        db.OptionGroups.CountAsync(g => ids.Contains(g.Id), cancellationToken);

    public void Add(OptionGroup group) => db.OptionGroups.Add(group);

    public async Task<IReadOnlyList<PreparationMethod>> ListPreparationMethodsAsync(CancellationToken cancellationToken = default) =>
        await db.PreparationMethods.AsNoTracking().ToListAsync(cancellationToken);

    public Task<PreparationMethod?> GetPreparationMethodAsync(int id, CancellationToken cancellationToken = default) =>
        db.PreparationMethods.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<bool> PreparationMethodNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default) =>
        db.PreparationMethods.AnyAsync(m => m.NameAr == nameAr && (exceptId == null || m.Id != exceptId), cancellationToken);

    public void Add(PreparationMethod method) => db.PreparationMethods.Add(method);
}

internal sealed class BinaryAssetRepository(AppDbContext db) : IBinaryAssetRepository
{
    public Task<BinaryAsset?> GetAsync(int id, CancellationToken cancellationToken = default) =>
        db.BinaryAssets.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public void Add(BinaryAsset asset) => db.BinaryAssets.Add(asset);

    public void Remove(BinaryAsset asset) => db.BinaryAssets.Remove(asset);
}
