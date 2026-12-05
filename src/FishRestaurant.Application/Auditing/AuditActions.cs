namespace FishRestaurant.Application.Auditing;

public static class AuditActions
{
    public const string LoginSucceeded = "Login.Succeeded";
    public const string LoginFailed = "Login.Failed";
    public const string LoginLockedOut = "Login.LockedOut";
    public const string LoginRejectedInactive = "Login.RejectedInactive";
    public const string Logout = "Logout";
    public const string UnlockSucceeded = "Session.Unlocked";
    public const string UnlockFailed = "Session.UnlockFailed";
    public const string PasswordChanged = "User.PasswordChanged";
    public const string PasswordReset = "User.PasswordReset";
    public const string UserCreated = "User.Created";
    public const string UserUpdated = "User.Updated";
    public const string UserUnlocked = "User.Unlocked";
    public const string OverridePinChanged = "User.OverridePinChanged";
    public const string FirstManagerCreated = "User.FirstManagerCreated";
    public const string RolePermissionsChanged = "Role.PermissionsChanged";
    public const string SettingChanged = "Setting.Changed";
    public const string OverrideGranted = "Override.Granted";
    public const string OverrideDenied = "Override.Denied";
    public const string CategoryCreated = "Category.Created";
    public const string CategoryUpdated = "Category.Updated";
    public const string ProductCreated = "Product.Created";
    public const string ProductUpdated = "Product.Updated";
    public const string ProductImageChanged = "Product.ImageChanged";
    public const string PriceChanged = "Price.Changed";
    public const string OptionGroupCreated = "OptionGroup.Created";
    public const string OptionGroupUpdated = "OptionGroup.Updated";
    public const string PreparationMethodCreated = "PreparationMethod.Created";
    public const string PreparationMethodUpdated = "PreparationMethod.Updated";
    public const string PreparationFeeChanged = "PreparationMethod.FeeChanged";
}
