using FishRestaurant.Application.Catalog;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Platform;

namespace FishRestaurant.Application.Abstractions;

/// <summary>
/// Catalog persistence. "List" methods return detached snapshots for reading; "Get" methods return tracked
/// aggregates for editing. Name checks use the database collation (Arabic, case- and accent-insensitive).
/// </summary>
public interface ICatalogRepository
{
    Task<IReadOnlyList<Category>> ListCategoriesAsync(CancellationToken cancellationToken = default);

    Task<Category?> GetCategoryAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> CategoryNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<int, int>> CountProductsByCategoryAsync(CancellationToken cancellationToken = default);

    void Add(Category category);

    /// <summary>All products with their variants and option-group links.</summary>
    Task<IReadOnlyList<Product>> ListProductsAsync(CancellationToken cancellationToken = default);

    Task<Product?> GetProductAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Id and Arabic name of every product in a category (duplicate checks compare normalised names).</summary>
    Task<IReadOnlyList<(int Id, string NameAr)>> ListProductNamesAsync(int categoryId, CancellationToken cancellationToken = default);

    void Add(Product product);

    Task<IReadOnlyList<ProductVariant>> GetVariantsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PriceHistoryEntry>> GetPriceHistoryAsync(int variantId, int take, CancellationToken cancellationToken = default);

    /// <summary>Time of the latest price change per variant (variants never changed are absent).</summary>
    Task<IReadOnlyDictionary<int, DateTime>> GetLastPriceChangesAsync(IReadOnlyCollection<int> variantIds, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OptionGroup>> ListOptionGroupsAsync(CancellationToken cancellationToken = default);

    Task<OptionGroup?> GetOptionGroupAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> OptionGroupNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default);

    Task<int> CountOptionGroupsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    void Add(OptionGroup group);

    Task<IReadOnlyList<PreparationMethod>> ListPreparationMethodsAsync(CancellationToken cancellationToken = default);

    Task<PreparationMethod?> GetPreparationMethodAsync(int id, CancellationToken cancellationToken = default);

    Task<bool> PreparationMethodNameExistsAsync(string nameAr, int? exceptId, CancellationToken cancellationToken = default);

    void Add(PreparationMethod method);
}

public interface IBinaryAssetRepository
{
    Task<BinaryAsset?> GetAsync(int id, CancellationToken cancellationToken = default);

    void Add(BinaryAsset asset);

    void Remove(BinaryAsset asset);
}
