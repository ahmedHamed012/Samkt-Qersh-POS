using System.Reflection;
using FishRestaurant.Application.Catalog;
using FishRestaurant.Domain.Catalog;
using FishRestaurant.Infrastructure.Provisioning;
using FishRestaurant.Shared.Text;

namespace FishRestaurant.UnitTests.Domain;

public sealed class ArabicTextTests
{
    [Theory]
    [InlineData("جمبرى", "جمبري")]
    [InlineData("جَمْبَري", "جمبري")]
    [InlineData("أرز  بسمتي", "ارز بسمتي")]
    [InlineData("إستاكوزا", "استاكوزا")]
    [InlineData("آيس", "ايس")]
    [InlineData("سلطة", "سلطه")]
    [InlineData("شـــوربة", "شوربه")]
    [InlineData("Fish And Chips", "fish and chips")]
    [InlineData("١٢٣ ۴۵", "123 45")]
    [InlineData("  ", "")]
    public void Normalisation_unifies_common_spelling_variants(string input, string expected) =>
        ArabicText.NormalizeForSearch(input).ShouldBe(expected);

    [Theory]
    [InlineData("جمبري", "وجبة جمبري", true)]
    [InlineData("جمبرى وجبه", "وجبة جمبري", true)]
    [InlineData("سبيط", "وجبة جمبري", false)]
    [InlineData("", "وجبة جمبري", true)]
    public void Search_matches_every_word(string query, string name, bool expected) =>
        ArabicText.Matches(ArabicText.NormalizeForSearch(name), query).ShouldBe(expected);

    [Theory]
    [InlineData("120", 120)]
    [InlineData("١٢٠٫٥٠", 120.50)]
    [InlineData("99,5", 99.5)]
    [InlineData("۲۵۰", 250)]
    public void Prices_typed_with_arabic_digits_parse(string text, decimal expected)
    {
        ArabicText.TryParseDecimal(text, out var value).ShouldBeTrue();
        value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,000.50")]
    public void Garbage_does_not_parse(string text) => ArabicText.TryParseDecimal(text, out _).ShouldBeFalse();
}

public sealed class ProductTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

    internal static ProductDetails Details(int categoryId = 1, SalesChannels channels = SalesChannels.Takeaway | SalesChannels.DineIn, string name = "وجبة بلطي") =>
        new(categoryId, name, null, null, UnitOfMeasure.Plate, false, true, false, false, false, channels, null, 10);

    [Fact]
    public void New_product_has_one_active_default_variant()
    {
        var product = new Product(Details(), 120m, Now, 1);
        product.Variants.Count.ShouldBe(1);
        product.DefaultVariant.Price.ShouldBe(120m);
        product.DefaultVariant.NameAr.ShouldBeEmpty();
        product.HasValidVariants().ShouldBeTrue();
        product.SearchName.ShouldBe("وجبه بلطي");
    }

    [Fact]
    public void Price_change_appends_one_history_row_with_old_and_new_price()
    {
        var variant = new Product(Details(), 250m, Now, 1).DefaultVariant;
        variant.ChangePrice(270m, Now, 7, "سعر السوق").ShouldBeTrue();
        variant.ChangePrice(270m, Now, 7, null).ShouldBeFalse("unchanged price writes no history");
        variant.Price.ShouldBe(270m);
        var row = variant.PriceHistory.ShouldHaveSingleItem();
        (row.OldPrice, row.NewPrice, row.ChangedByUserId, row.Reason).ShouldBe((250m, 270m, (int?)7, "سعر السوق"));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10.555)]
    [InlineData(1_000_000)]
    public void Invalid_prices_are_rejected(decimal price)
    {
        var variant = new Product(Details(), 10m, Now, 1).DefaultVariant;
        Should.Throw<ArgumentOutOfRangeException>(() => variant.ChangePrice(price, Now, 1, null));
        variant.PriceHistory.ShouldBeEmpty();
    }

    [Fact]
    public void Several_active_variants_need_distinct_names()
    {
        var product = new Product(Details(name: "سندوتش سبيط"), 60m, Now, 1);
        product.DefaultVariant.Rename("بلدي", 0);
        var french = product.AddVariant("فرنساوي", 70m, 1);
        product.HasValidVariants().ShouldBeTrue();

        french.Rename("بلدى", 1); // same name after normalisation
        product.HasValidVariants().ShouldBeFalse();

        french.SetActive(false);
        product.HasValidVariants().ShouldBeTrue("an inactive duplicate does not matter");
    }

    [Fact]
    public void Default_variant_must_be_active_and_unique()
    {
        var product = new Product(Details(), 60m, Now, 1);
        var large = product.AddVariant("كبير", 80m, 1);
        product.DefaultVariant.Rename("وسط", 0);
        product.SetDefaultVariant(large);
        product.Variants.Count(v => v.IsDefault).ShouldBe(1);
        large.SetActive(false);
        product.HasValidVariants().ShouldBeFalse();
    }

    [Fact]
    public void Option_groups_keep_the_given_order()
    {
        var product = new Product(Details(), 60m, Now, 1);
        product.SetOptionGroups([3, 1, 3]);
        product.OptionGroups.Select(l => (l.OptionGroupId, l.SortOrder)).ShouldBe([(3, 0), (1, 1)]);
        product.SetOptionGroups([1]);
        product.OptionGroups.ShouldHaveSingleItem().SortOrder.ShouldBe(0);
    }

    [Fact]
    public void Preparation_fee_change_keeps_history()
    {
        var grilled = new PreparationMethod("مشوي", PreparationKind.Cooking, 0m, true, 1);
        grilled.ChangeFee(25m, Now, 1).ShouldBeTrue();
        grilled.FixedFeePerOrder.ShouldBe(25m);
        grilled.FeeHistory.ShouldHaveSingleItem().OldFee.ShouldBe(0m);
    }
}

public sealed class ChannelVisibilityTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc);

    private static Category Category(int id, SalesChannels channels, bool active = true)
    {
        var category = new Category("قسم " + id, null, id, "#1667C7", channels, false, Now, 1);
        typeof(Category).GetProperty(nameof(FishRestaurant.Domain.Catalog.Category.Id))!.SetValue(category, id);
        category.SetActive(active, Now, 1);
        return category;
    }

    private static Product Product(int categoryId, SalesChannels channels, string name, bool active = true)
    {
        var product = new Product(ProductTests.Details(categoryId, channels, name), 50m, Now, 1);
        product.SetActive(active, Now, 1);
        return product;
    }

    [Fact]
    public void Raw_fish_shows_only_on_the_raw_fish_channel()
    {
        Category[] categories = [Category(1, SalesChannels.RawFish), Category(2, SalesChannels.Takeaway | SalesChannels.DineIn | SalesChannels.Delivery)];
        Product[] products = [Product(1, SalesChannels.RawFish, "بلطي"), Product(2, SalesChannels.All, "وجبة بلطي")];

        MenuBuilder.Build(categories, products, SalesChannels.RawFish).ShouldHaveSingleItem().Products.ShouldHaveSingleItem().NameAr.ShouldBe("بلطي");
        MenuBuilder.Build(categories, products, SalesChannels.DineIn).ShouldHaveSingleItem().Products.ShouldHaveSingleItem().NameAr.ShouldBe("وجبة بلطي");
    }

    [Fact]
    public void A_product_needs_both_its_own_and_its_category_channel()
    {
        Category[] categories = [Category(1, SalesChannels.Takeaway | SalesChannels.DineIn)];
        Product[] products = [Product(1, SalesChannels.Takeaway, "تيك أواي فقط"), Product(1, SalesChannels.All, "الكل")];
        MenuBuilder.Build(categories, products, SalesChannels.DineIn).Single().Products.Select(p => p.NameAr).ShouldBe(["الكل"]);
        MenuBuilder.Build(categories, products, SalesChannels.Delivery).ShouldBeEmpty();
    }

    [Fact]
    public void Deactivated_products_and_categories_disappear_from_the_menu()
    {
        Category[] categories = [Category(1, SalesChannels.All), Category(2, SalesChannels.All, active: false)];
        Product[] products = [Product(1, SalesChannels.All, "نشط"), Product(1, SalesChannels.All, "موقوف", active: false), Product(2, SalesChannels.All, "في قسم موقوف")];
        MenuBuilder.Build(categories, products, SalesChannels.Takeaway).Single().Products.Select(p => p.NameAr).ShouldBe(["نشط"]);
    }

    [Fact]
    public void Only_active_variants_are_offered_and_tax_exemption_is_inherited()
    {
        var category = Category(1, SalesChannels.All);
        var product = Product(1, SalesChannels.All, "سندوتش");
        product.DefaultVariant.Rename("بلدي", 0);
        product.AddVariant("فرنساوي", 70m, 1).SetActive(false);
        var item = MenuBuilder.Build([category], [product], SalesChannels.Takeaway).Single().Products.Single();
        item.Variants.Select(v => v.NameAr).ShouldBe(["بلدي"]);
        item.IsTaxExempt.ShouldBeFalse();
    }
}

public sealed class MenuSeedTests
{
    [Fact]
    public void Seed_file_is_embedded_and_complete()
    {
        var seed = MenuSeeder.Load();
        seed.Categories.Count.ShouldBe(10);
        seed.Categories.Sum(c => c.Products.Count).ShouldBe(118);
        seed.Categories[0].Channels.ShouldBe([SalesChannels.RawFish]);
        seed.Categories[0].Products.Count.ShouldBe(27);
        seed.PreparationMethods.Count(p => p.Kind == PreparationKind.Cooking).ShouldBe(4);
    }

    [Fact]
    public void Seed_names_are_unique_per_category_and_prices_valid()
    {
        var seed = MenuSeeder.Load();
        foreach (var category in seed.Categories)
        {
            category.Products.Select(p => ArabicText.NormalizeForSearch(p.NameAr)).ShouldBeUnique(category.NameAr);
            category.Color.ShouldMatch("^#[0-9A-F]{6}$");
            foreach (var product in category.Products)
            {
                var prices = product.Variants?.Select(v => v.Price) ?? [product.Price];
                prices.Where(p => p is not null).ShouldAllBe(p => CatalogRules.IsValidPrice(p!.Value));
                CatalogRules.IsValidName(product.NameAr).ShouldBeTrue();
            }
        }

        var groupKeys = seed.OptionGroups.Select(g => g.Key).ToHashSet();
        seed.Categories.SelectMany(c => c.Products).SelectMany(p => p.OptionGroups ?? []).ShouldAllBe(k => groupKeys.Contains(k));
    }

    [Fact]
    public void Image_type_is_detected_from_the_file_header()
    {
        var detect = typeof(CatalogAdministrationService).GetMethod("DetectImageType", BindingFlags.Static | BindingFlags.NonPublic)!;
        detect.Invoke(null, [new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0 }]).ShouldBe("image/png");
        detect.Invoke(null, [new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }]).ShouldBe("image/jpeg");
        detect.Invoke(null, [new byte[] { 0x47, 0x49, 0x46 }]).ShouldBeNull();
    }
}
