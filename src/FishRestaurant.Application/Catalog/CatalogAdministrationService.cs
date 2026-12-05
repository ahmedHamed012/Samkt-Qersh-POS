using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Shared.Results;
using FishRestaurant.Shared.Text;
using FluentValidation;

namespace FishRestaurant.Application.Catalog;

/// <summary>Manager catalog screens: categories, products, variants, prices and product images (FR-CAT-01…07).</summary>
public sealed class CatalogAdministrationService(
    IAuthorizationService authorization,
    ICatalogRepository catalog,
    IBinaryAssetRepository assets,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser,
    IValidator<SaveCategoryCommand> categoryValidator,
    IValidator<SaveProductCommand> productValidator)
{
    public const string ProductImageKind = "ProductImage";

    // ----- Categories -----
    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var counts = await catalog.CountProductsByCategoryAsync(cancellationToken);
        var list = await catalog.ListCategoriesAsync(cancellationToken);
        return list
            .OrderBy(c => c.SortOrder).ThenBy(c => c.NameAr, StringComparer.CurrentCulture)
            .Select(c => new CategoryDto(c.Id, c.NameAr, c.NameEn, c.SortOrder, c.ColorHex, c.Channels, c.IsTaxExempt, c.IsActive, counts.GetValueOrDefault(c.Id), c.RowVersion))
            .ToList();
    }

    public async Task<Result<int>> SaveCategoryAsync(SaveCategoryCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.Manage);
        var validation = await categoryValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        if (await catalog.CategoryNameExistsAsync(command.NameAr.Trim(), command.Id, cancellationToken))
        {
            return DomainErrors.Catalog.DuplicateName;
        }

        var now = clock.UtcNow;
        var userId = currentUser.UserId;
        if (command.Id is not { } id)
        {
            var created = new Category(command.NameAr, command.NameEn, command.SortOrder, command.ColorHex, command.Channels, command.IsTaxExempt, now, userId);
            created.SetActive(command.IsActive, now, userId);
            return await unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    catalog.Add(created);
                    await unitOfWork.SaveChangesAsync(ct);
                    audit.Record(AuditActions.CategoryCreated, nameof(Category), created.Id, newValues: Snapshot(created));
                    await unitOfWork.SaveChangesAsync(ct);
                    return created.Id;
                },
                cancellationToken);
        }

        var category = await catalog.GetCategoryAsync(id, cancellationToken);
        if (category is null)
        {
            return DomainErrors.Catalog.CategoryNotFound;
        }

        ExpectVersion(category, command.RowVersion);
        var before = Snapshot(category);
        category.Update(command.NameAr, command.NameEn, command.SortOrder, command.ColorHex, command.Channels, command.IsTaxExempt, now, userId);
        category.SetActive(command.IsActive, now, userId);
        audit.Record(AuditActions.CategoryUpdated, nameof(Category), category.Id, before, Snapshot(category));
        var saved = await unitOfWork.TrySaveAsync(cancellationToken);
        return saved.IsSuccess ? category.Id : saved.Error;
    }

    // ----- Products -----
    public async Task<IReadOnlyList<ProductListItem>> ListProductsAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var products = await catalog.ListProductsAsync(cancellationToken);
        return products
            .OrderBy(p => p.SortOrder).ThenBy(p => p.NameAr, StringComparer.CurrentCulture)
            .Select(p => new ProductListItem(
                p.Id,
                p.CategoryId,
                p.NameAr,
                p.SearchName,
                p.DefaultVariant.Price,
                p.Variants.Count(v => v.IsActive),
                p.Unit,
                p.SoldByWeight,
                p.Channels,
                p.IsActive,
                p.ImageAssetId is not null,
                p.SortOrder))
            .ToList();
    }

    public async Task<ProductDto?> GetProductAsync(int productId, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var p = await catalog.GetProductAsync(productId, cancellationToken);
        return p is null ? null : ToDto(p);
    }

    public async Task<Result<int>> SaveProductAsync(SaveProductCommand command, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.Manage);
        var validation = await productValidator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return validation.ToError();
        }

        if (await catalog.GetCategoryAsync(command.Details.CategoryId, cancellationToken) is null)
        {
            return DomainErrors.Catalog.CategoryNotFound;
        }

        // "جمبرى" and "جمبري" are the same item to a cashier: compare normalised names.
        var normalizedName = ArabicText.NormalizeForSearch(command.Details.NameAr);
        var siblings = await catalog.ListProductNamesAsync(command.Details.CategoryId, cancellationToken);
        if (siblings.Any(p => p.Id != command.Id && ArabicText.NormalizeForSearch(p.NameAr) == normalizedName))
        {
            return DomainErrors.Catalog.DuplicateName;
        }

        var groupIds = command.OptionGroupIds.Distinct().ToList();
        if (groupIds.Count > 0 && await catalog.CountOptionGroupsAsync(groupIds, cancellationToken) != groupIds.Count)
        {
            return DomainErrors.Catalog.OptionGroupNotFound;
        }

        return command.Id is { } id
            ? await UpdateProductAsync(id, command, groupIds, cancellationToken)
            : await CreateProductAsync(command, groupIds, cancellationToken);
    }

    public async Task<IReadOnlyList<PriceHistoryEntry>> GetPriceHistoryAsync(int variantId, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        return await catalog.GetPriceHistoryAsync(variantId, 50, cancellationToken);
    }

    // ----- Images -----
    public async Task<byte[]?> GetProductImageAsync(int productId, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.View);
        var product = await catalog.GetProductAsync(productId, cancellationToken);
        if (product?.ImageAssetId is not { } assetId)
        {
            return null;
        }

        return (await assets.GetAsync(assetId, cancellationToken))?.Data;
    }

    /// <summary>Sets (PNG or JPEG, up to 2 MB) or clears (<paramref name="image"/> = null) the product picture.</summary>
    public async Task<Result> SetProductImageAsync(int productId, byte[]? image, byte[]? rowVersion, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Catalog.Manage);
        string? contentType = null;
        if (image is not null && (image.Length > CatalogRules.MaxImageBytes || (contentType = DetectImageType(image)) is null))
        {
            return DomainErrors.Catalog.InvalidImage;
        }

        var product = await catalog.GetProductAsync(productId, cancellationToken);
        if (product is null)
        {
            return DomainErrors.Catalog.ProductNotFound;
        }

        ExpectVersion(product, rowVersion);
        var oldAsset = product.ImageAssetId is { } oldId ? await assets.GetAsync(oldId, cancellationToken) : null;
        try
        {
            return await unitOfWork.ExecuteInTransactionAsync<Result>(
                async ct =>
                {
                    int? newId = null;
                    if (image is not null)
                    {
                        var asset = new BinaryAsset(ProductImageKind, contentType!, image, clock.UtcNow);
                        assets.Add(asset);
                        await unitOfWork.SaveChangesAsync(ct);
                        newId = asset.Id;
                    }

                    product.SetImage(newId, clock.UtcNow, currentUser.UserId);
                    await unitOfWork.SaveChangesAsync(ct);
                    if (oldAsset is not null)
                    {
                        assets.Remove(oldAsset);
                    }

                    audit.Record(AuditActions.ProductImageChanged, nameof(Product), product.Id, newValues: new { HasImage = newId is not null, Bytes = image?.Length });
                    await unitOfWork.SaveChangesAsync(ct);
                    return Result.Success();
                },
                cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return DomainErrors.Common.ConcurrencyConflict;
        }
    }

    internal static string? DetectImageType(byte[] data) => data switch
    {
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => "image/png",
        [0xFF, 0xD8, 0xFF, ..] => "image/jpeg",
        _ => null,
    };

    private async Task<Result<int>> CreateProductAsync(SaveProductCommand command, List<int> groupIds, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var userId = currentUser.UserId;
        var defaultInput = command.Variants.FirstOrDefault(v => v.IsDefault) ?? command.Variants[0];
        var product = new Product(command.Details, defaultInput.Price, now, userId);
        for (var i = 0; i < command.Variants.Count; i++)
        {
            var input = command.Variants[i];
            var variant = ReferenceEquals(input, defaultInput) ? product.DefaultVariant : product.AddVariant(input.NameAr, input.Price, i);
            variant.Rename(input.NameAr, i);
            variant.SetActive(input.IsActive);
        }

        product.SetActive(command.IsActive, now, userId);
        product.SetOptionGroups(groupIds);
        if (!product.HasValidVariants())
        {
            return DomainErrors.Catalog.InvalidVariants;
        }

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                catalog.Add(product);
                await unitOfWork.SaveChangesAsync(ct);
                audit.Record(AuditActions.ProductCreated, nameof(Product), product.Id, newValues: Snapshot(product));
                await unitOfWork.SaveChangesAsync(ct);
                return product.Id;
            },
            cancellationToken);
    }

    private async Task<Result<int>> UpdateProductAsync(int id, SaveProductCommand command, List<int> groupIds, CancellationToken cancellationToken)
    {
        var product = await catalog.GetProductAsync(id, cancellationToken);
        if (product is null)
        {
            return DomainErrors.Catalog.ProductNotFound;
        }

        // Price edits need their own permission (FR-CAT-07); decided before anything changes.
        foreach (var input in command.Variants.Where(v => v.Id is not null))
        {
            var existing = product.Variants.FirstOrDefault(v => v.Id == input.Id);
            if (existing is null)
            {
                return DomainErrors.Catalog.VariantNotFound;
            }

            if (existing.Price != input.Price)
            {
                authorization.Demand(Permissions.Catalog.PriceManage);
            }
        }

        ExpectVersion(product, command.RowVersion);
        var now = clock.UtcNow;
        var userId = currentUser.UserId;
        var before = Snapshot(product);
        var priceChanges = new List<(int VariantId, decimal OldPrice, decimal NewPrice)>();
        product.UpdateDetails(command.Details, now, userId);
        ProductVariant? defaultVariant = null;
        var kept = new HashSet<ProductVariant>();
        for (var i = 0; i < command.Variants.Count; i++)
        {
            var input = command.Variants[i];
            ProductVariant variant;
            if (input.Id is { } variantId)
            {
                variant = product.Variants.First(v => v.Id == variantId);
                if (input.RowVersion is not null)
                {
                    unitOfWork.ExpectVersion(variant, input.RowVersion);
                }

                var oldPrice = variant.Price;
                if (variant.ChangePrice(input.Price, now, userId, command.PriceChangeReason))
                {
                    priceChanges.Add((variant.Id, oldPrice, input.Price));
                }
            }
            else
            {
                variant = product.AddVariant(input.NameAr, input.Price, i);
            }

            variant.Rename(input.NameAr, i);
            variant.SetActive(input.IsActive);
            kept.Add(variant);
            if (input.IsDefault)
            {
                defaultVariant ??= variant;
            }
        }

        // Variants dropped from the editor are deactivated, never deleted (order lines point at them).
        foreach (var variant in product.Variants.Where(v => !kept.Contains(v)))
        {
            variant.SetActive(false);
        }

        product.SetDefaultVariant(defaultVariant ?? product.Variants.FirstOrDefault(v => v.IsActive) ?? product.DefaultVariant);
        product.SetActive(command.IsActive, now, userId);
        product.SetOptionGroups(groupIds);
        if (!product.HasValidVariants())
        {
            return DomainErrors.Catalog.InvalidVariants;
        }

        audit.Record(AuditActions.ProductUpdated, nameof(Product), product.Id, before, Snapshot(product));
        foreach (var (variantId, oldPrice, newPrice) in priceChanges)
        {
            audit.Record(AuditActions.PriceChanged, nameof(ProductVariant), variantId, new { Price = oldPrice }, new { Price = newPrice, ProductId = product.Id }, command.PriceChangeReason);
        }

        var saved = await unitOfWork.TrySaveAsync(cancellationToken);
        return saved.IsSuccess ? product.Id : saved.Error;
    }

    private void ExpectVersion(IHasRowVersion entity, byte[]? rowVersion)
    {
        if (rowVersion is { Length: > 0 })
        {
            unitOfWork.ExpectVersion(entity, rowVersion);
        }
    }

    private static ProductDto ToDto(Product p) => new(
        p.Id,
        new ProductDetails(p.CategoryId, p.NameAr, p.NameEn, p.DescriptionAr, p.Unit, p.SoldByWeight, p.RequiresKitchen, p.TrackInventory, p.AllowOpenPrice, p.AllowsPreparation, p.Channels, p.IsTaxExempt, p.SortOrder),
        p.IsActive,
        p.ImageAssetId is not null,
        p.Variants.OrderBy(v => v.SortOrder).Select(v => new VariantDto(v.Id, v.NameAr, v.Price, v.IsDefault, v.SortOrder, v.IsActive, v.RowVersion)).ToList(),
        p.OptionGroups.OrderBy(l => l.SortOrder).Select(l => l.OptionGroupId).ToList(),
        p.RowVersion);

    private static object Snapshot(Category c) => new { c.NameAr, c.NameEn, c.SortOrder, c.ColorHex, Channels = c.Channels.ToString(), c.IsTaxExempt, c.IsActive };

    private static object Snapshot(Product p) => new
    {
        p.CategoryId,
        p.NameAr,
        p.NameEn,
        p.DescriptionAr,
        Unit = p.Unit.ToString(),
        p.SoldByWeight,
        p.RequiresKitchen,
        p.TrackInventory,
        p.AllowOpenPrice,
        p.AllowsPreparation,
        Channels = p.Channels.ToString(),
        p.IsTaxExempt,
        p.SortOrder,
        p.IsActive,
        Variants = p.Variants.Select(v => new { v.NameAr, v.Price, v.IsDefault, v.IsActive }).ToList(),
        OptionGroups = p.OptionGroups.Select(l => l.OptionGroupId).ToList(),
    };
}
