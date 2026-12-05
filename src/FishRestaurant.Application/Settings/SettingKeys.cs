using static FishRestaurant.Application.Settings.SettingTypes;

namespace FishRestaurant.Application.Settings;

/// <summary>All business settings (FR-SET-01). Nothing here is hardcoded elsewhere in the app.</summary>
public static class SettingKeys
{
    public static class Restaurant
    {
        public static readonly SettingDefinition<string> NameAr = Text("Restaurant.NameAr", "سمكة قرش", 100, required: true);
        public static readonly SettingDefinition<string> Tagline = Text("Restaurant.Tagline", "البحر في طبقك... والطعم في قلبك", 200);
        public static readonly SettingDefinition<string> Address = Text("Restaurant.Address", string.Empty, 300);
        public static readonly SettingDefinition<string> Phone1 = Text("Restaurant.Phone1", string.Empty, 30);
        public static readonly SettingDefinition<string> Phone2 = Text("Restaurant.Phone2", string.Empty, 30);
        public static readonly SettingDefinition<string> ReceiptFooter = Text("Receipt.Footer", "شكرًا لزيارتكم", 300);
    }

    public static class Business
    {
        public static readonly SettingDefinition<TimeOnly> DayCutoff = TimeOfDay("Business.DayCutoff", new TimeOnly(5, 0));
        public static readonly SettingDefinition<string> TimeZoneId = Text("Business.TimeZone", "Africa/Cairo", 100, required: true);
    }

    public static class Security
    {
        public static readonly SettingDefinition<int> MaxFailedLogins = Int("Security.MaxFailedLogins", 5, 3, 20);
        public static readonly SettingDefinition<int> LockoutMinutes = Int("Security.LockoutMinutes", 15, 1, 1440);

        /// <summary>Idle minutes before the screen locks (FR-IAM-07). 0 disables the lock.</summary>
        public static readonly SettingDefinition<int> IdleLockMinutes = Int("Security.IdleLockMinutes", 10, 0, 240);
    }

    /// <summary>VAT (D-05, FR-SET-03). The settings screen arrives in Phase 4; the keys exist from the start.</summary>
    public static class Tax
    {
        public static readonly SettingDefinition<bool> Enabled = Bool("Tax.Enabled", false);
        public static readonly SettingDefinition<decimal> RatePercent = Decimal("Tax.RatePercent", 14.00m, 0m, 100m);
        public static readonly SettingDefinition<bool> PricesIncludeTax = Bool("Tax.PricesIncludeTax", true);
        public static readonly SettingDefinition<string> NameAr = Text("Tax.NameAr", "ضريبة القيمة المضافة", 100, required: true);
        public static readonly SettingDefinition<string> RegistrationNo = Text("Tax.RegistrationNo", string.Empty, 50);
        public static readonly SettingDefinition<bool> ApplyToCharges = Bool("Tax.ApplyToCharges", true);
    }

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        Restaurant.NameAr, Restaurant.Tagline, Restaurant.Address, Restaurant.Phone1, Restaurant.Phone2, Restaurant.ReceiptFooter,
        Business.DayCutoff, Business.TimeZoneId,
        Security.MaxFailedLogins, Security.LockoutMinutes, Security.IdleLockMinutes,
        Tax.Enabled, Tax.RatePercent, Tax.PricesIncludeTax, Tax.NameAr, Tax.RegistrationNo, Tax.ApplyToCharges,
    ];
}
