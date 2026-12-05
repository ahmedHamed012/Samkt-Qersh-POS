using FluentValidation;

namespace FishRestaurant.Application.Identity;

public sealed record UserSummary(
    int Id,
    string Username,
    string DisplayName,
    bool IsActive,
    bool IsLockedOut,
    bool HasOverridePin,
    IReadOnlyList<int> RoleIds,
    DateTime? LastLoginUtc);

public sealed record RoleSummary(int Id, string Code, string NameAr, bool IsSystem, IReadOnlyList<string> PermissionCodes);

public sealed record CreateUserCommand(string Username, string DisplayName, string Password, IReadOnlyList<int> RoleIds, bool MustChangePassword);

public sealed record UpdateUserCommand(int UserId, string DisplayName, IReadOnlyList<int> RoleIds, bool IsActive);

public sealed record CreateFirstManagerCommand(string Username, string DisplayName, string Password);

public sealed record OverrideApproval(int ApproverUserId, string ApproverDisplayName);

public sealed class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(c => c.Username).ValidUsername();
        RuleFor(c => c.DisplayName).ValidDisplayName();
        RuleFor(c => c.Password).ValidPassword();
        RuleFor(c => c.RoleIds).NotEmpty().WithErrorCode("VAL-ROLES");
    }
}

public sealed class UpdateUserValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserValidator()
    {
        RuleFor(c => c.DisplayName).ValidDisplayName();
        RuleFor(c => c.RoleIds).NotEmpty().WithErrorCode("VAL-ROLES");
    }
}

public sealed class CreateFirstManagerValidator : AbstractValidator<CreateFirstManagerCommand>
{
    public CreateFirstManagerValidator()
    {
        RuleFor(c => c.Username).ValidUsername();
        RuleFor(c => c.DisplayName).ValidDisplayName();
        RuleFor(c => c.Password).ValidPassword();
    }
}
