using FishRestaurant.Shared.Results;

namespace FishRestaurant.Domain.Common;

/// <summary>Stable error codes. The UI maps each code to an Arabic message (resource key <c>Error_XXX_NNN</c>).</summary>
public static class DomainErrors
{
    public static class Common
    {
        /// <summary>Someone else changed the same record first (rowversion). Reload and retry.</summary>
        public static readonly Error ConcurrencyConflict = new("GEN-001");
    }

    public static class Identity
    {
        public static readonly Error InvalidCredentials = new("IAM-001");
        public static readonly Error UserInactive = new("IAM-002");
        public static readonly Error LockedOut = new("IAM-003");
        public static readonly Error UsernameTaken = new("IAM-004");
        public static readonly Error UserNotFound = new("IAM-005");
        public static readonly Error RoleNotFound = new("IAM-006");
        public static readonly Error LastActiveManager = new("IAM-007");
        public static readonly Error UsersAlreadyExist = new("IAM-008");
        public static readonly Error CannotDeactivateSelf = new("IAM-009");
        public static readonly Error Validation = new("IAM-010");
        public static readonly Error ProtectedPermission = new("IAM-011");
        public static readonly Error OverrideNotPermitted = new("IAM-012");
        public static readonly Error WrongCurrentPassword = new("IAM-013");
    }

    public static class Stations
    {
        public static readonly Error NotRegistered = new("STN-001");
        public static readonly Error Inactive = new("STN-002");
        public static readonly Error WrongStationType = new("STN-003");
    }

    public static class Settings
    {
        public static readonly Error Validation = new("SET-001");
        public static readonly Error ConcurrencyConflict = new("SET-002");
    }

    public static class Catalog
    {
        public static readonly Error CategoryNotFound = new("CAT-001");
        public static readonly Error ProductNotFound = new("CAT-002");
        public static readonly Error DuplicateName = new("CAT-003");
        public static readonly Error OptionGroupNotFound = new("CAT-004");
        public static readonly Error PreparationMethodNotFound = new("CAT-005");
        public static readonly Error VariantNotFound = new("CAT-006");
        public static readonly Error InvalidImage = new("CAT-007");
        public static readonly Error InvalidVariants = new("CAT-008");
    }

    public static class Platform
    {
        public static readonly Error SchemaTooOld = new("SYS-001");
        public static readonly Error AppTooOld = new("SYS-002");
        public static readonly Error SchemaMissing = new("SYS-003");
    }
}
