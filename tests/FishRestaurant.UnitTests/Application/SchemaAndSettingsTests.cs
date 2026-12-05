using FishRestaurant.Application.Platform;
using FishRestaurant.Application.Settings;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Platform;

namespace FishRestaurant.UnitTests.Application;

public sealed class SchemaAndSettingsTests
{
    private static readonly Version App = new(0, 1, 0);

    [Fact]
    public void Missing_schema_blocks_startup() =>
        SchemaCompatibility.Check(null, 1, 1, App).Error.ShouldBe(DomainErrors.Platform.SchemaMissing);

    [Fact]
    public void Older_schema_blocks_startup() =>
        SchemaCompatibility.Check(Info(1, "0.1.0"), 2, 2, App).Error.Code.ShouldBe(DomainErrors.Platform.SchemaTooOld.Code);

    [Fact]
    public void Newer_schema_blocks_startup() =>
        SchemaCompatibility.Check(Info(3, "0.1.0"), 2, 2, App).Error.Code.ShouldBe(DomainErrors.Platform.AppTooOld.Code);

    [Fact]
    public void App_older_than_the_minimum_is_blocked() =>
        SchemaCompatibility.Check(Info(1, "0.2.0"), 1, 1, App).Error.Code.ShouldBe(DomainErrors.Platform.AppTooOld.Code);

    [Fact]
    public void Matching_schema_is_accepted() =>
        SchemaCompatibility.Check(Info(1, "0.1.0"), 1, 1, App).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Setting_keys_are_unique_and_defaults_are_valid()
    {
        SettingKeys.All.Select(s => s.Key).ShouldBeUnique();
        SettingKeys.All.ShouldAllBe(s => s.IsValid(s.DefaultText));
    }

    [Theory]
    [InlineData("Security.MaxFailedLogins", "2", false)]
    [InlineData("Security.MaxFailedLogins", "5", true)]
    [InlineData("Security.MaxFailedLogins", "abc", false)]
    [InlineData("Business.DayCutoff", "05:00", true)]
    [InlineData("Business.DayCutoff", "25:00", false)]
    [InlineData("Tax.RatePercent", "14.0000", true)]
    [InlineData("Tax.RatePercent", "101", false)]
    [InlineData("Tax.Enabled", "true", true)]
    [InlineData("Tax.Enabled", "yes", false)]
    public void Setting_validation(string key, string value, bool valid) =>
        SettingKeys.All.Single(s => s.Key == key).IsValid(value).ShouldBe(valid);

    [Fact]
    public void Vat_is_off_and_inclusive_by_default()
    {
        SettingKeys.Tax.Enabled.Default.ShouldBeFalse();
        SettingKeys.Tax.PricesIncludeTax.Default.ShouldBeTrue();
        SettingKeys.Tax.RatePercent.Default.ShouldBe(14.00m);
    }

    private static SchemaInfo Info(int version, string minApp) => new(version, minApp, "m", DateTime.UtcNow);
}
