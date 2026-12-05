using System.Text.RegularExpressions;
using FishRestaurant.Domain.Catalog;
using FluentValidation;

namespace FishRestaurant.Application.Catalog;

/// <summary>Input rules for catalog commands. Error codes map to Arabic messages (<c>Error_VAL_*</c>).</summary>
public static partial class CatalogValidationRules
{
    public static IRuleBuilderOptions<T, string> ValidCatalogName<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(CatalogRules.IsValidName).WithErrorCode("VAL-NAME");

    public static IRuleBuilderOptions<T, decimal> ValidPrice<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.Must(CatalogRules.IsValidPrice).WithErrorCode("VAL-PRICE");

    public static IRuleBuilderOptions<T, string?> ValidOptionalText<T>(this IRuleBuilder<T, string?> rule, int maxLength) =>
        rule.Must(t => t is null || t.Trim().Length <= maxLength).WithErrorCode("VAL-TEXTLENGTH");

    public static bool IsValidColor(string? color) => color is not null && ColorPattern().IsMatch(color.Trim());

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColorPattern();
}

public sealed class SaveCategoryValidator : AbstractValidator<SaveCategoryCommand>
{
    public SaveCategoryValidator()
    {
        RuleFor(c => c.NameAr).ValidCatalogName();
        RuleFor(c => c.NameEn).ValidOptionalText(CatalogRules.NameMaxLength);
        RuleFor(c => c.ColorHex).Must(CatalogValidationRules.IsValidColor).WithErrorCode("VAL-COLOR");
        RuleFor(c => c.Channels).Must(ch => (ch & SalesChannels.All) != SalesChannels.None).WithErrorCode("VAL-CHANNELS");
    }
}

public sealed class SaveProductValidator : AbstractValidator<SaveProductCommand>
{
    public SaveProductValidator()
    {
        RuleFor(c => c.Details).NotNull().WithErrorCode("VAL-NAME");
        RuleFor(c => c.Details.NameAr).ValidCatalogName();
        RuleFor(c => c.Details.NameEn).ValidOptionalText(CatalogRules.NameMaxLength);
        RuleFor(c => c.Details.DescriptionAr).ValidOptionalText(CatalogRules.DescriptionMaxLength);
        RuleFor(c => c.Details.Unit).IsInEnum().WithErrorCode("VAL-UNIT");
        RuleFor(c => c.Details.Channels).Must(ch => (ch & SalesChannels.All) != SalesChannels.None).WithErrorCode("VAL-CHANNELS");
        RuleFor(c => c.Details).Must(d => !d.SoldByWeight || d.Unit == UnitOfMeasure.Kg).WithErrorCode("VAL-WEIGHTUNIT");
        RuleFor(c => c.Variants).NotEmpty().WithErrorCode("VAL-VARIANTS");
        RuleForEach(c => c.Variants).ChildRules(v =>
        {
            v.RuleFor(x => x.Price).ValidPrice();
            v.RuleFor(x => x.NameAr).Must(n => (n?.Trim().Length ?? 0) <= CatalogRules.NameMaxLength).WithErrorCode("VAL-NAME");
        });
        RuleFor(c => c.PriceChangeReason).ValidOptionalText(CatalogRules.ReasonMaxLength);
    }
}

public sealed class SaveOptionGroupValidator : AbstractValidator<SaveOptionGroupCommand>
{
    public SaveOptionGroupValidator()
    {
        RuleFor(c => c.NameAr).ValidCatalogName();
        RuleFor(c => c.MaxSelect).InclusiveBetween(1, CatalogRules.MaxSelectLimit).WithErrorCode("VAL-MAXSELECT");
        RuleForEach(c => c.Options).ChildRules(o =>
        {
            o.RuleFor(x => x.NameAr).ValidCatalogName();
            o.RuleFor(x => x.PriceDelta).ValidPrice();
        });
        RuleFor(c => c.Options)
            .Must(options => options.Where(o => o.IsActive).Select(o => Shared.Text.ArabicText.NormalizeForSearch(o.NameAr)).Distinct(StringComparer.Ordinal).Count()
                == options.Count(o => o.IsActive))
            .WithErrorCode("VAL-DUPLICATEOPTION");
    }
}

public sealed class SavePreparationMethodValidator : AbstractValidator<SavePreparationMethodCommand>
{
    public SavePreparationMethodValidator()
    {
        RuleFor(c => c.NameAr).ValidCatalogName();
        RuleFor(c => c.Kind).IsInEnum().WithErrorCode("VAL-KIND");
        RuleFor(c => c.Fee).ValidPrice();
    }
}
