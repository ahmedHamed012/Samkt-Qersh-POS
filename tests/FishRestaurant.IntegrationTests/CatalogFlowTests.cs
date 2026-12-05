using FishRestaurant.Application.Catalog;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Stations;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.IntegrationTests;

/// <summary>Phase 2 acceptance through the real services and SQL Server.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class CatalogFlowTests(DatabaseFixture db) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        _services = db.CreateServices();
        await RunAsync<StationStartupService, object>(async s => (await s.IdentifyAsync(db.Floor1WorkstationId, "TEST-PC1", "0.2.0")).Value);
        var login = await RunAsync<AuthenticationService, Result<UserIdentity>>(s => s.LoginAsync(DatabaseFixture.OwnerUsername, DatabaseFixture.OwnerPassword));
        login.IsSuccess.ShouldBeTrue(login.IsFailure ? login.Error.ToString() : null);
    }

    [Fact]
    public async Task Setup_imports_the_full_menu_once()
    {
        db.Provisioning.MenuProductsImported.ShouldBe(118);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.Categories")).ShouldBe(10);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.Products")).ShouldBe(118);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.ProductVariants WHERE IsDefault = 1")).ShouldBe(118);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.PreparationMethods")).ShouldBe(6);

        var again = await db.Provisioner.ProvisionAsync(new FishRestaurant.Infrastructure.Provisioning.ProvisioningRequest(db.Server, db.Database, FishRestaurant.Infrastructure.Stations.DatabaseAuthMode.Windows));
        again.MenuProductsImported.ShouldBe(0, "an upgrade never re-imports or overwrites the catalog");
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.Products")).ShouldBe(118);
    }

    [Fact]
    public async Task Daily_price_sheet_lists_raw_fish_and_save_all_writes_history_and_audit()
    {
        var sheet = await RunAsync<DailyPriceService, IReadOnlyList<DailyPriceRow>>(s => s.GetDailyPriceSheetAsync());
        sheet.Count.ShouldBe(27);
        sheet.ShouldContain(r => r.ProductNameAr == "بلطي");
        sheet.ShouldNotContain(r => r.ProductNameAr == "وجبة بلطي");

        var tilapia = sheet.Single(r => r.ProductNameAr == "بلطي");
        var mullet = sheet.Single(r => r.ProductNameAr == "بوري");
        var newTilapia = 95m + (DateTime.UtcNow.Millisecond % 50);
        var saved = await RunAsync<DailyPriceService, Result<int>>(s => s.SaveDailyPricesAsync(
        [
            new DailyPriceChange(tilapia.VariantId, newTilapia, tilapia.RowVersion),
            new DailyPriceChange(mullet.VariantId, mullet.Price, mullet.RowVersion), // unchanged
        ]));
        saved.Value.ShouldBe(1);

        (await db.ScalarAsync($"SELECT Price FROM dbo.ProductVariants WHERE Id = {tilapia.VariantId}")).ShouldBe(newTilapia);
        (await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.ProductPriceHistory WHERE ProductVariantId = {tilapia.VariantId} AND NewPrice = {newTilapia}")).ShouldBe(1);
        (await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.ProductPriceHistory WHERE ProductVariantId = {mullet.VariantId}")).ShouldBe(0);
        (await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action = 'Price.Changed' AND EntityId = '{tilapia.VariantId}'")).ShouldNotBe(0);

        var reloaded = await RunAsync<DailyPriceService, IReadOnlyList<DailyPriceRow>>(s => s.GetDailyPriceSheetAsync());
        reloaded.Single(r => r.VariantId == tilapia.VariantId).LastChangedUtc.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_stale_daily_price_sheet_is_rejected_instead_of_overwriting()
    {
        var sheet = await RunAsync<DailyPriceService, IReadOnlyList<DailyPriceRow>>(s => s.GetDailyPriceSheetAsync());
        var row = sheet.Single(r => r.ProductNameAr == "دنيس");
        (await RunAsync<DailyPriceService, Result<int>>(s => s.SaveDailyPricesAsync([new DailyPriceChange(row.VariantId, 300m, row.RowVersion)]))).IsSuccess.ShouldBeTrue();

        // Second station still holds the old sheet.
        var stale = await RunAsync<DailyPriceService, Result<int>>(s => s.SaveDailyPricesAsync([new DailyPriceChange(row.VariantId, 310m, row.RowVersion)]));
        stale.Error.ShouldBe(DomainErrors.Common.ConcurrencyConflict);
        (await db.ScalarAsync($"SELECT Price FROM dbo.ProductVariants WHERE Id = {row.VariantId}")).ShouldBe(300m);
    }

    [Fact]
    public async Task Product_with_variants_is_created_edited_and_deactivated()
    {
        var categories = await RunAsync<CatalogAdministrationService, IReadOnlyList<CategoryDto>>(s => s.ListCategoriesAsync());
        var sandwiches = categories.Single(c => c.NameAr == "السندوتشات");
        var name = "سندوتش تجربة " + Guid.NewGuid().ToString("N")[..4];
        var details = new ProductDetails(sandwiches.Id, name, null, null, UnitOfMeasure.Piece, false, true, false, false, false, SalesChannels.Takeaway | SalesChannels.DineIn, null, 99);

        var created = await RunAsync<CatalogAdministrationService, Result<int>>(s => s.SaveProductAsync(new SaveProductCommand(
            null, details, true, [new VariantInput(null, "بلدي", 55m, true, true), new VariantInput(null, "فرنساوي", 65m, false, true)], [], null)));
        created.IsSuccess.ShouldBeTrue(created.IsFailure ? created.Error.ToString() : null);

        var product = (await RunAsync<CatalogAdministrationService, ProductDto?>(s => s.GetProductAsync(created.Value)))!;
        product.Variants.Select(v => (v.NameAr, v.Price, v.IsDefault)).ShouldBe([("بلدي", 55m, true), ("فرنساوي", 65m, false)]);

        // Raise the French bread price, drop nothing, then deactivate the product.
        var french = product.Variants.Single(v => v.NameAr == "فرنساوي");
        var edit = new SaveProductCommand(
            product.Id,
            product.Details,
            false,
            product.Variants.Select(v => new VariantInput(v.Id, v.NameAr, v.Id == french.Id ? 75m : v.Price, v.IsDefault, v.IsActive, v.RowVersion)).ToList(),
            [],
            product.RowVersion,
            "زيادة سعر العيش");
        var updated = await RunAsync<CatalogAdministrationService, Result<int>>(s => s.SaveProductAsync(edit));
        updated.IsSuccess.ShouldBeTrue(updated.IsFailure ? updated.Error.ToString() : null);

        var history = await RunAsync<CatalogAdministrationService, IReadOnlyList<PriceHistoryEntry>>(s => s.GetPriceHistoryAsync(french.Id));
        var entry = history.ShouldHaveSingleItem();
        (entry.OldPrice, entry.NewPrice, entry.Reason, entry.ChangedBy).ShouldBe((65m, 75m, "زيادة سعر العيش", "صاحب المطعم"));

        // Deactivated: gone from the POS menu, still in the catalog and its history.
        await RunAsync<StationStartupService, object>(async s => (await s.IdentifyAsync(db.Floor1WorkstationId, "TEST-PC1", "0.2.0")).Value);
        var menu = await RunAsync<MenuQueryService, IReadOnlyList<MenuCategory>>(s => s.GetSellableMenuAsync(SalesChannels.Takeaway));
        menu.SelectMany(c => c.Products).ShouldNotContain(p => p.Id == product.Id);
        menu.SelectMany(c => c.Products).ShouldContain(p => p.NameAr == "سندوتش سبيط" && p.Variants.Count == 2);
        (await RunAsync<CatalogAdministrationService, ProductDto?>(s => s.GetProductAsync(product.Id)))!.IsActive.ShouldBeFalse();
        (await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action IN ('Product.Created', 'Product.Updated') AND EntityId = '{product.Id}'")).ShouldBe(2);
    }

    [Fact]
    public async Task Duplicate_names_and_broken_variants_are_refused()
    {
        var categories = await RunAsync<CatalogAdministrationService, IReadOnlyList<CategoryDto>>(s => s.ListCategoriesAsync());
        var meals = categories.Single(c => c.NameAr == "الوجبات");
        var details = new ProductDetails(meals.Id, "وجبه بلطى", null, null, UnitOfMeasure.Plate, false, true, false, false, false, SalesChannels.All, null, 1);
        var duplicate = await RunAsync<CatalogAdministrationService, Result<int>>(s => s.SaveProductAsync(new SaveProductCommand(
            null, details, true, [new VariantInput(null, "", 100m, true, true)], [], null)));
        duplicate.Error.ShouldBe(DomainErrors.Catalog.DuplicateName, "names are compared after Arabic normalisation");

        var twoUnnamed = await RunAsync<CatalogAdministrationService, Result<int>>(s => s.SaveProductAsync(new SaveProductCommand(
            null, details with { NameAr = "وجبة جديدة " + Guid.NewGuid().ToString("N")[..4] }, true,
            [new VariantInput(null, "", 100m, true, true), new VariantInput(null, "", 110m, false, true)], [], null)));
        twoUnnamed.Error.ShouldBe(DomainErrors.Catalog.InvalidVariants);
    }

    [Fact]
    public async Task Floor2_station_cannot_load_the_raw_fish_menu()
    {
        await RunAsync<StationStartupService, object>(async s => (await s.IdentifyAsync(db.Floor2WorkstationId, "TEST-PC2", "0.2.0")).Value);
        try
        {
            await Should.ThrowAsync<AuthorizationException>(() => RunAsync<MenuQueryService, IReadOnlyList<MenuCategory>>(s => s.GetSellableMenuAsync(SalesChannels.RawFish)));
            var dineIn = await RunAsync<MenuQueryService, IReadOnlyList<MenuCategory>>(s => s.GetSellableMenuAsync(SalesChannels.DineIn));
            dineIn.ShouldNotContain(c => c.NameAr == "الأسماك والقشريات");
            dineIn.SelectMany(c => c.Products).ShouldNotContain(p => p.NameAr == "تونة", "items imported without a price stay inactive");
        }
        finally
        {
            await RunAsync<StationStartupService, object>(async s => (await s.IdentifyAsync(db.Floor1WorkstationId, "TEST-PC1", "0.2.0")).Value);
        }
    }

    [Fact]
    public async Task Preparation_fee_change_is_recorded()
    {
        var methods = await RunAsync<MenuOptionsService, IReadOnlyList<PreparationMethodDto>>(s => s.ListPreparationMethodsAsync());
        var grilled = methods.Single(m => m.NameAr == "مشوي");
        var fee = 20m + (DateTime.UtcNow.Second % 10);
        var result = await RunAsync<MenuOptionsService, Result<int>>(s => s.SavePreparationMethodAsync(
            new SavePreparationMethodCommand(grilled.Id, grilled.NameAr, grilled.Kind, fee, grilled.RequiresKitchen, grilled.SortOrder, true, grilled.RowVersion)));
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : null);
        (await db.ScalarAsync($"SELECT TOP (1) NewFee FROM dbo.PreparationMethodPriceHistory WHERE PreparationMethodId = {grilled.Id} ORDER BY Id DESC")).ShouldBe(fee);
    }

    private async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async ValueTask DisposeAsync()
    {
        if (_services.GetRequiredService<SessionState>().User is not null)
        {
            await RunAsync<AuthenticationService, object?>(async s =>
            {
                await s.LogoutAsync();
                return null;
            });
        }

        await _services.DisposeAsync();
    }
}
