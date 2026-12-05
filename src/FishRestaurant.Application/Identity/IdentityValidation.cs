using System.Text.RegularExpressions;
using FluentValidation;
using FluentValidation.Results;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Identity;

/// <summary>Shared rules. Error codes map to Arabic messages in the UI (<c>Error_VAL_*</c>).</summary>
public static partial class IdentityRules
{
    public const int PasswordMinLength = 6;
    public const int PasswordMaxLength = 128;

    public static IRuleBuilderOptions<T, string> ValidUsername<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithErrorCode("VAL-USERNAME")
            .Must(u => UsernamePattern().IsMatch(u.Trim().ToLowerInvariant())).WithErrorCode("VAL-USERNAME");

    public static IRuleBuilderOptions<T, string> ValidDisplayName<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length is >= 2 and <= 100).WithErrorCode("VAL-DISPLAYNAME");

    public static IRuleBuilderOptions<T, string> ValidPassword<T>(this IRuleBuilder<T, string> rule) =>
        rule.Must(p => p is { Length: >= PasswordMinLength and <= PasswordMaxLength } && !string.IsNullOrWhiteSpace(p))
            .WithErrorCode("VAL-PASSWORD");

    public static IRuleBuilderOptions<T, string?> ValidPin<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(p => p is null || PinPattern().IsMatch(p)).WithErrorCode("VAL-PIN");

    public static Error ToError(this ValidationResult result)
    {
        var first = result.Errors[0];
        return new Error(first.ErrorCode, $"{first.PropertyName}: {first.ErrorMessage}");
    }

    [GeneratedRegex("^[a-z0-9._-]{3,32}$", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();

    [GeneratedRegex("^[0-9]{4,8}$", RegexOptions.CultureInvariant)]
    private static partial Regex PinPattern();
}
