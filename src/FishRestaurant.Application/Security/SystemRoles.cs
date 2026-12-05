namespace FishRestaurant.Application.Security;

/// <summary>Seeded roles and their default permissions. Setup applies the defaults only when it creates a role.</summary>
public static class SystemRoles
{
    public const string Manager = "Manager";
    public const string Cashier = "Cashier";

    public static IReadOnlyList<SystemRoleDefinition> All { get; } =
    [
        new(Manager, "مدير", Permissions.All.Select(p => p.Code).ToArray()),
        new(Cashier, "كاشير", [Permissions.Pos.Floor1Sell, Permissions.Pos.Floor2Sell]),
    ];
}

public sealed record SystemRoleDefinition(string Code, string NameAr, IReadOnlyList<string> DefaultPermissions);
