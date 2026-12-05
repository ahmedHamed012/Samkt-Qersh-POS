using System.Reflection;

namespace FishRestaurant.Application.Security;

/// <summary>
/// Permission codes (FR-IAM-02). Code is the source of truth; Setup synchronises them into the
/// <c>Permissions</c> table. Later phases add their own nested classes.
/// </summary>
public static class Permissions
{
    public static class Users
    {
        [PermissionDescription("عرض المستخدمين")]
        public const string View = "Users.View";

        [PermissionDescription("إضافة وتعديل المستخدمين وتعيين الأدوار")]
        public const string Manage = "Users.Manage";

        [PermissionDescription("إعادة تعيين كلمات المرور وفك القفل")]
        public const string ResetPassword = "Users.ResetPassword";
    }

    public static class Roles
    {
        [PermissionDescription("تعديل صلاحيات الأدوار")]
        public const string Manage = "Roles.Manage";
    }

    public static class Settings
    {
        [PermissionDescription("عرض الإعدادات")]
        public const string View = "Settings.View";

        [PermissionDescription("تعديل بيانات المطعم والإعدادات العامة")]
        public const string Manage = "Settings.Manage";

        [PermissionDescription("تعديل إعدادات الضريبة")]
        public const string TaxManage = "Settings.Tax.Manage";
    }

    public static class Catalog
    {
        [PermissionDescription("عرض الأقسام والأصناف والأسعار")]
        public const string View = "Catalog.View";

        [PermissionDescription("إضافة وتعديل الأقسام والأصناف والإضافات وطرق التسوية")]
        public const string Manage = "Catalog.Manage";

        [PermissionDescription("تعديل الأسعار ورسوم التسوية (ومنها أسعار السمك اليومية)")]
        public const string PriceManage = "Catalog.PriceManage";
    }

    public static class Pos
    {
        [PermissionDescription("البيع في الدور الأول (سمك نيء، تيك أواي، توصيل)")]
        public const string Floor1Sell = "Pos.Floor1.Sell";

        [PermissionDescription("البيع في الدور الثاني (الصالة)")]
        public const string Floor2Sell = "Pos.Floor2.Sell";
    }

    public static class Manager
    {
        [PermissionDescription("الدخول إلى لوحة المدير")]
        public const string Dashboard = "Manager.Dashboard";

        [PermissionDescription("الموافقة على العمليات التي تحتاج مديرًا")]
        public const string Override = "Manager.Override";
    }

    public static class Audit
    {
        [PermissionDescription("عرض سجل المراجعة")]
        public const string View = "Audit.View";
    }

    private static readonly Lazy<IReadOnlyList<PermissionDefinition>> AllLazy = new(Discover);

    /// <summary>Every permission defined in code, with its Arabic description.</summary>
    public static IReadOnlyList<PermissionDefinition> All => AllLazy.Value;

    private static List<PermissionDefinition> Discover() =>
        typeof(Permissions)
            .GetNestedTypes(BindingFlags.Public | BindingFlags.Static)
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
            .Where(f => f is { IsLiteral: true, IsInitOnly: false } && f.FieldType == typeof(string))
            .Select(f => new PermissionDefinition(
                (string)f.GetRawConstantValue()!,
                f.GetCustomAttribute<PermissionDescriptionAttribute>()?.DescriptionAr ?? (string)f.GetRawConstantValue()!))
            .OrderBy(p => p.Code, StringComparer.Ordinal)
            .ToList();
}

public sealed record PermissionDefinition(string Code, string DescriptionAr);

[AttributeUsage(AttributeTargets.Field)]
public sealed class PermissionDescriptionAttribute(string descriptionAr) : Attribute
{
    public string DescriptionAr { get; } = descriptionAr;
}
