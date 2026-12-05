using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Catalog;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Desktop.Services;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Shared.Results;
using FishRestaurant.Shared.Text;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public enum CatalogEditorMode
{
    None,
    Category,
    Product,
}

public sealed record CategoryItem(CategoryDto? Category, string Title)
{
    public string Subtitle => Category is null ? string.Empty : Formats.Channels(Category.Channels);

    public bool IsInactive => Category is { IsActive: false };
}

public sealed record ProductRow(ProductListItem Item, string CategoryName)
{
    public string PriceText => Item.ActiveVariantCount > 1
        ? string.Format(Strings.Culture, Strings.Catalog_FromPrice, Formats.Money(Item.DefaultPrice))
        : Formats.Money(Item.DefaultPrice) + (Item.SoldByWeight ? " / " + Strings.Unit_Kg : string.Empty);

    public string StatusText => Item.IsActive ? Strings.Common_Active : Strings.Common_Inactive;
}

/// <summary>One editable variant row. The price is typed as text so Arabic digits work.</summary>
public sealed partial class VariantRow : ObservableObject
{
    private readonly Action<VariantRow> _onDefaultChecked;

    public VariantRow(Action<VariantRow> onDefaultChecked, VariantDto? dto = null)
    {
        _onDefaultChecked = onDefaultChecked;
        Id = dto?.Id;
        RowVersion = dto?.RowVersion;
        OriginalPrice = dto?.Price;
        NameAr = dto?.NameAr ?? string.Empty;
        PriceText = dto is null ? string.Empty : Formats.Money(dto.Price);
        IsDefault = dto?.IsDefault ?? false;
        IsActive = dto?.IsActive ?? true;
    }

    public int? Id { get; }

    public byte[]? RowVersion { get; }

    public decimal? OriginalPrice { get; }

    [ObservableProperty]
    public partial string NameAr { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPriceInvalid))]
    public partial string PriceText { get; set; }

    [ObservableProperty]
    public partial bool IsDefault { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    public bool IsPriceInvalid => !TryGetPrice(out _);

    public bool TryGetPrice(out decimal price) => ArabicText.TryParseDecimal(PriceText, out price) && CatalogRules.IsValidPrice(price);

    partial void OnIsDefaultChanged(bool value)
    {
        if (value)
        {
            _onDefaultChecked(this);
        }
    }
}

public sealed partial class OptionGroupChoice(OptionGroupDto group) : ObservableObject
{
    public OptionGroupDto Group { get; } = group;

    public string Title => Group.IsActive ? Group.NameAr : Group.NameAr + " (" + Strings.Common_Inactive + ")";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>Manager catalog screen (FR-CAT-01…05, 07): categories, products, variants, options and pictures.</summary>
public sealed partial class CatalogViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;
    private readonly IFilePicker _filePicker;
    private List<ProductRow> _allProducts = [];
    private List<CategoryDto> _categories = [];
    private int? _editCategoryId;
    private byte[]? _editCategoryVersion;
    private int? _editProductId;
    private byte[]? _editProductVersion;

    public CatalogViewModel(IUseCaseRunner runner, IAuthorizationService authorization, IFilePicker filePicker, ILogger<CatalogViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        _filePicker = filePicker;
        CanManage = authorization.Has(Permissions.Catalog.Manage);
        CanEditPrices = authorization.Has(Permissions.Catalog.PriceManage);
        _ = LoadAsync();
    }

    public bool CanManage { get; }

    public bool CanEditPrices { get; }

    public IReadOnlyList<Choice<UnitOfMeasure>> Units => Formats.Units;

    public IReadOnlyList<Choice<bool?>> TaxModes => Formats.TaxModes;

    public ObservableCollection<CategoryItem> Categories { get; } = [];

    public ObservableCollection<CategoryDto> CategoryChoices { get; } = [];

    public ObservableCollection<ProductRow> Products { get; } = [];

    public ObservableCollection<VariantRow> Variants { get; } = [];

    public ObservableCollection<OptionGroupChoice> OptionGroupChoices { get; } = [];

    public ObservableCollection<PriceHistoryEntry> PriceHistory { get; } = [];

    [ObservableProperty]
    public partial CategoryItem? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial ProductRow? SelectedProduct { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowInactive { get; set; } = true;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCategoryEditor), nameof(IsProductEditor), nameof(IsEditorEmpty))]
    public partial CatalogEditorMode Mode { get; set; }

    public bool IsCategoryEditor => Mode == CatalogEditorMode.Category;

    public bool IsProductEditor => Mode == CatalogEditorMode.Product;

    public bool IsEditorEmpty => Mode == CatalogEditorMode.None;

    // ----- Category editor -----
    [ObservableProperty]
    public partial string EditorTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CatNameAr { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CatNameEn { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int CatSortOrder { get; set; }

    [ObservableProperty]
    public partial string CatColor { get; set; } = "#1667C7";

    [ObservableProperty]
    public partial bool CatRawFish { get; set; }

    [ObservableProperty]
    public partial bool CatTakeaway { get; set; }

    [ObservableProperty]
    public partial bool CatDineIn { get; set; }

    [ObservableProperty]
    public partial bool CatDelivery { get; set; }

    [ObservableProperty]
    public partial bool CatTaxExempt { get; set; }

    [ObservableProperty]
    public partial bool CatActive { get; set; } = true;

    // ----- Product editor -----
    [ObservableProperty]
    public partial string PNameAr { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PNameEn { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial CategoryDto? PCategory { get; set; }

    [ObservableProperty]
    public partial Choice<UnitOfMeasure>? PUnit { get; set; }

    [ObservableProperty]
    public partial bool PSoldByWeight { get; set; }

    [ObservableProperty]
    public partial bool PRequiresKitchen { get; set; }

    [ObservableProperty]
    public partial bool PTrackInventory { get; set; }

    [ObservableProperty]
    public partial bool PAllowOpenPrice { get; set; }

    [ObservableProperty]
    public partial bool PAllowsPreparation { get; set; }

    [ObservableProperty]
    public partial bool PRawFish { get; set; }

    [ObservableProperty]
    public partial bool PTakeaway { get; set; }

    [ObservableProperty]
    public partial bool PDineIn { get; set; }

    [ObservableProperty]
    public partial bool PDelivery { get; set; }

    [ObservableProperty]
    public partial Choice<bool?>? PTaxMode { get; set; }

    [ObservableProperty]
    public partial int PSortOrder { get; set; }

    [ObservableProperty]
    public partial bool PActive { get; set; } = true;

    [ObservableProperty]
    public partial string PriceChangeReason { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage))]
    public partial BitmapSource? ProductImage { get; set; }

    public bool HasImage => ProductImage is not null;

    [ObservableProperty]
    public partial bool IsExistingProduct { get; set; }

    [ObservableProperty]
    public partial VariantRow? SelectedVariant { get; set; }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    partial void OnShowInactiveChanged(bool value) => ApplyFilter();

    partial void OnSelectedCategoryChanged(CategoryItem? value) => ApplyFilter();

    partial void OnSelectedProductChanged(ProductRow? value)
    {
        if (value is not null)
        {
            _ = OpenProductAsync(value.Item.Id);
        }
    }

    partial void OnSelectedVariantChanged(VariantRow? value) => _ = LoadPriceHistoryAsync(value);

    [RelayCommand]
    private Task LoadAsync() => ExecuteAsync(ReloadAsync);

    [RelayCommand]
    private void NewCategory()
    {
        SelectedProduct = null;
        _editCategoryId = null;
        _editCategoryVersion = null;
        EditorTitle = Strings.Catalog_NewCategory;
        (CatNameAr, CatNameEn, CatSortOrder, CatColor, CatTaxExempt, CatActive) = (string.Empty, string.Empty, (_categories.Count + 1) * 10, "#1667C7", false, true);
        (CatRawFish, CatTakeaway, CatDineIn, CatDelivery) = (false, true, true, true);
        Mode = CatalogEditorMode.Category;
    }

    [RelayCommand]
    private void EditCategory()
    {
        if (SelectedCategory?.Category is not { } c)
        {
            return;
        }

        SelectedProduct = null;
        _editCategoryId = c.Id;
        _editCategoryVersion = c.RowVersion;
        EditorTitle = string.Format(Strings.Culture, Strings.Catalog_EditCategory, c.NameAr);
        (CatNameAr, CatNameEn, CatSortOrder, CatColor, CatTaxExempt, CatActive) = (c.NameAr, c.NameEn ?? string.Empty, c.SortOrder, c.ColorHex, c.IsTaxExempt, c.IsActive);
        (CatRawFish, CatTakeaway, CatDineIn, CatDelivery) = (
            c.Channels.HasFlag(SalesChannels.RawFish), c.Channels.HasFlag(SalesChannels.Takeaway), c.Channels.HasFlag(SalesChannels.DineIn), c.Channels.HasFlag(SalesChannels.Delivery));
        Mode = CatalogEditorMode.Category;
    }

    [RelayCommand]
    private Task SaveCategoryAsync() => ExecuteAsync(async () =>
    {
        var command = new SaveCategoryCommand(
            _editCategoryId, CatNameAr, CatNameEn, CatSortOrder, CatColor, ChannelsOf(CatRawFish, CatTakeaway, CatDineIn, CatDelivery), CatTaxExempt, CatActive, _editCategoryVersion);
        var result = await _runner.RunAsync<CatalogAdministrationService, Result<int>>((s, ct) => s.SaveCategoryAsync(command, ct));
        if (ShowIfFailed(result))
        {
            return;
        }

        await ReloadAsync();
        SelectedCategory = Categories.FirstOrDefault(c => c.Category?.Id == result.Value);
        EditCategory();
        InfoMessage = Strings.Common_Saved;
    });

    [RelayCommand]
    private void NewProduct()
    {
        SelectedProduct = null;
        _editProductId = null;
        _editProductVersion = null;
        IsExistingProduct = false;
        EditorTitle = Strings.Catalog_NewProduct;
        var category = SelectedCategory?.Category ?? _categories.FirstOrDefault();
        PCategory = category is null ? null : CategoryChoices.FirstOrDefault(c => c.Id == category.Id);
        var rawFish = category?.Channels.HasFlag(SalesChannels.RawFish) == true;
        (PNameAr, PNameEn, PDescription, PriceChangeReason) = (string.Empty, string.Empty, string.Empty, string.Empty);
        PUnit = Units.First(u => u.Value == (rawFish ? UnitOfMeasure.Kg : UnitOfMeasure.Plate));
        (PSoldByWeight, PAllowsPreparation, PTrackInventory, PRequiresKitchen, PAllowOpenPrice) = (rawFish, rawFish, rawFish, !rawFish, false);
        var channels = category?.Channels ?? SalesChannels.Takeaway | SalesChannels.DineIn | SalesChannels.Delivery;
        (PRawFish, PTakeaway, PDineIn, PDelivery) = (
            channels.HasFlag(SalesChannels.RawFish), channels.HasFlag(SalesChannels.Takeaway), channels.HasFlag(SalesChannels.DineIn), channels.HasFlag(SalesChannels.Delivery));
        PTaxMode = TaxModes[0];
        PSortOrder = (_allProducts.Count(p => p.Item.CategoryId == category?.Id) + 1) * 10;
        PActive = true;
        ProductImage = null;
        Variants.Clear();
        Variants.Add(new VariantRow(OnDefaultChecked) { IsDefault = true });
        foreach (var choice in OptionGroupChoices)
        {
            choice.IsSelected = false;
        }

        PriceHistory.Clear();
        Mode = CatalogEditorMode.Product;
    }

    [RelayCommand]
    private void AddVariant() => Variants.Add(new VariantRow(OnDefaultChecked) { IsDefault = Variants.Count == 0 });

    [RelayCommand]
    private void RemoveVariant(VariantRow? row)
    {
        if (row is null)
        {
            return;
        }

        // Saved variants are kept for history and only switched off; unsaved ones simply go.
        if (row.Id is null)
        {
            Variants.Remove(row);
        }
        else
        {
            row.IsActive = false;
        }
    }

    [RelayCommand]
    private Task SaveProductAsync() => ExecuteAsync(async () =>
    {
        if (PCategory is null || PUnit is null)
        {
            ErrorMessage = Strings.Error_VAL_NAME;
            return;
        }

        var inputs = new List<VariantInput>();
        foreach (var row in Variants)
        {
            if (!row.TryGetPrice(out var price))
            {
                ErrorMessage = Strings.Error_VAL_PRICE;
                return;
            }

            inputs.Add(new VariantInput(row.Id, row.NameAr, price, row.IsDefault, row.IsActive, row.RowVersion));
        }

        var details = new ProductDetails(
            PCategory.Id,
            PNameAr,
            PNameEn,
            PDescription,
            PUnit.Value,
            PSoldByWeight,
            PRequiresKitchen,
            PTrackInventory,
            PAllowOpenPrice,
            PAllowsPreparation,
            ChannelsOf(PRawFish, PTakeaway, PDineIn, PDelivery),
            PTaxMode?.Value,
            PSortOrder);
        var command = new SaveProductCommand(
            _editProductId,
            details,
            PActive,
            inputs,
            OptionGroupChoices.Where(c => c.IsSelected).Select(c => c.Group.Id).ToList(),
            _editProductVersion,
            string.IsNullOrWhiteSpace(PriceChangeReason) ? null : PriceChangeReason);
        var result = await _runner.RunAsync<CatalogAdministrationService, Result<int>>((s, ct) => s.SaveProductAsync(command, ct));
        if (ShowIfFailed(result))
        {
            return;
        }

        await ReloadAsync();
        await LoadProductAsync(result.Value);
        InfoMessage = Strings.Common_Saved;
    });

    [RelayCommand]
    private Task ChooseImageAsync() => ExecuteAsync(async () =>
    {
        if (_editProductId is not { } id || _filePicker.PickImage() is not { } bytes)
        {
            return;
        }

        if (ShowIfFailed(await _runner.RunAsync<CatalogAdministrationService, Result>((s, ct) => s.SetProductImageAsync(id, bytes, _editProductVersion, ct))))
        {
            return;
        }

        await LoadProductAsync(id);
        InfoMessage = Strings.Common_Saved;
    });

    [RelayCommand]
    private Task ClearImageAsync() => ExecuteAsync(async () =>
    {
        if (_editProductId is not { } id)
        {
            return;
        }

        if (ShowIfFailed(await _runner.RunAsync<CatalogAdministrationService, Result>((s, ct) => s.SetProductImageAsync(id, null, _editProductVersion, ct))))
        {
            return;
        }

        await LoadProductAsync(id);
    });

    [RelayCommand]
    private void CloseEditor()
    {
        SelectedProduct = null;
        Mode = CatalogEditorMode.None;
    }

    private Task OpenProductAsync(int productId) => ExecuteAsync(() => LoadProductAsync(productId));

    private async Task LoadProductAsync(int productId)
    {
        var dto = await _runner.RunAsync<CatalogAdministrationService, ProductDto?>((s, ct) => s.GetProductAsync(productId, ct));
        if (dto is null)
        {
            Mode = CatalogEditorMode.None;
            return;
        }

        var d = dto.Details;
        _editProductId = dto.Id;
        _editProductVersion = dto.RowVersion;
        IsExistingProduct = true;
        EditorTitle = string.Format(Strings.Culture, Strings.Catalog_EditProduct, d.NameAr);
        (PNameAr, PNameEn, PDescription, PriceChangeReason) = (d.NameAr, d.NameEn ?? string.Empty, d.DescriptionAr ?? string.Empty, string.Empty);
        PCategory = CategoryChoices.FirstOrDefault(c => c.Id == d.CategoryId);
        PUnit = Units.FirstOrDefault(u => u.Value == d.Unit);
        (PSoldByWeight, PRequiresKitchen, PTrackInventory, PAllowOpenPrice, PAllowsPreparation) = (d.SoldByWeight, d.RequiresKitchen, d.TrackInventory, d.AllowOpenPrice, d.AllowsPreparation);
        (PRawFish, PTakeaway, PDineIn, PDelivery) = (
            d.Channels.HasFlag(SalesChannels.RawFish), d.Channels.HasFlag(SalesChannels.Takeaway), d.Channels.HasFlag(SalesChannels.DineIn), d.Channels.HasFlag(SalesChannels.Delivery));
        PTaxMode = TaxModes.First(t => t.Value == d.IsTaxExempt);
        (PSortOrder, PActive) = (d.SortOrder, dto.IsActive);
        Variants.Clear();
        foreach (var v in dto.Variants)
        {
            Variants.Add(new VariantRow(OnDefaultChecked, v));
        }

        foreach (var choice in OptionGroupChoices)
        {
            choice.IsSelected = dto.OptionGroupIds.Contains(choice.Group.Id);
        }

        ProductImage = dto.HasImage
            ? Formats.ToImage(await _runner.RunAsync<CatalogAdministrationService, byte[]?>((s, ct) => s.GetProductImageAsync(dto.Id, ct)))
            : null;
        SelectedVariant = Variants.FirstOrDefault(v => v.IsDefault);
        Mode = CatalogEditorMode.Product;
    }

    private async Task LoadPriceHistoryAsync(VariantRow? row)
    {
        PriceHistory.Clear();
        if (row?.Id is not { } variantId)
        {
            return;
        }

        try
        {
            var history = await _runner.RunAsync<CatalogAdministrationService, IReadOnlyList<PriceHistoryEntry>>((s, ct) => s.GetPriceHistoryAsync(variantId, ct));
            foreach (var entry in history)
            {
                PriceHistory.Add(entry);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Logger.LogWarning(ex, "Could not load price history for variant {VariantId}", variantId);
        }
    }

    private async Task ReloadAsync()
    {
        var selectedCategoryId = SelectedCategory?.Category?.Id;
        _categories = (await _runner.RunAsync<CatalogAdministrationService, IReadOnlyList<CategoryDto>>((s, ct) => s.ListCategoriesAsync(ct))).ToList();
        var products = await _runner.RunAsync<CatalogAdministrationService, IReadOnlyList<ProductListItem>>((s, ct) => s.ListProductsAsync(ct));
        var groups = await _runner.RunAsync<MenuOptionsService, IReadOnlyList<OptionGroupDto>>((s, ct) => s.ListOptionGroupsAsync(ct));
        var names = _categories.ToDictionary(c => c.Id, c => c.NameAr);
        _allProducts = products
            .OrderBy(p => _categories.FindIndex(c => c.Id == p.CategoryId))
            .ThenBy(p => p.SortOrder)
            .Select(p => new ProductRow(p, names.GetValueOrDefault(p.CategoryId, "?")))
            .ToList();

        Categories.Clear();
        Categories.Add(new CategoryItem(null, Strings.Catalog_AllCategories));
        CategoryChoices.Clear();
        foreach (var c in _categories)
        {
            Categories.Add(new CategoryItem(c, $"{c.NameAr} ({c.ProductCount})"));
            CategoryChoices.Add(c);
        }

        var selectedGroups = OptionGroupChoices.Where(c => c.IsSelected).Select(c => c.Group.Id).ToHashSet();
        OptionGroupChoices.Clear();
        foreach (var g in groups)
        {
            OptionGroupChoices.Add(new OptionGroupChoice(g) { IsSelected = selectedGroups.Contains(g.Id) });
        }

        SelectedCategory = Categories.FirstOrDefault(c => c.Category?.Id == selectedCategoryId) ?? Categories[0];
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var categoryId = SelectedCategory?.Category?.Id;
        var rows = _allProducts
            .Where(p => categoryId is null || p.Item.CategoryId == categoryId)
            .Where(p => ShowInactive || p.Item.IsActive)
            .Where(p => ArabicText.Matches(p.Item.SearchName, SearchText))
            .ToList();
        Products.Clear();
        foreach (var row in rows)
        {
            Products.Add(row);
        }

        CountText = string.Format(Strings.Culture, Strings.Catalog_Count, rows.Count, rows.Count(r => !r.Item.IsActive));
    }

    private void OnDefaultChecked(VariantRow row)
    {
        foreach (var other in Variants.Where(v => !ReferenceEquals(v, row)))
        {
            other.IsDefault = false;
        }
    }

    private static SalesChannels ChannelsOf(bool rawFish, bool takeaway, bool dineIn, bool delivery) =>
        (rawFish ? SalesChannels.RawFish : SalesChannels.None)
        | (takeaway ? SalesChannels.Takeaway : SalesChannels.None)
        | (dineIn ? SalesChannels.DineIn : SalesChannels.None)
        | (delivery ? SalesChannels.Delivery : SalesChannels.None);
}
