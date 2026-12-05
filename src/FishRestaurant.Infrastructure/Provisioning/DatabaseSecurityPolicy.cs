namespace FishRestaurant.Infrastructure.Provisioning;

/// <summary>
/// ADR-005 / architecture §8: the application role. DML only (no DDL); DENY rules protect ledgers and history.
/// Re-applied idempotently on every provisioning run; later phases extend the lists.
/// </summary>
public static class DatabaseSecurityPolicy
{
    public const string AppRole = "app_rw";
    public const string AppLogin = "fishpos_app";

    /// <summary>Append-only tables: no UPDATE, no DELETE.</summary>
    public static IReadOnlyList<string> AppendOnlyTables { get; } = ["AuditLogs", "ProductPriceHistory", "PreparationMethodPriceHistory"];

    /// <summary>Rows are never deleted (financial/history); updates allowed.</summary>
    public static IReadOnlyList<string> NoDeleteTables { get; } =
    [
        "UserSessions", "Users", "Workstations",
        "Categories", "Products", "ProductVariants", "OptionGroups", "Options", "PreparationMethods",
    ];

    /// <summary>Maintained only by Setup.</summary>
    public static IReadOnlyList<string> ReadOnlyTables { get; } = ["SchemaInfo", "__EFMigrationsHistory"];

    public static string BuildRoleScript()
    {
        var lines = new List<string>
        {
            $"IF DATABASE_PRINCIPAL_ID(N'{AppRole}') IS NULL CREATE ROLE [{AppRole}];",
            $"GRANT SELECT, INSERT, UPDATE, DELETE, EXECUTE ON SCHEMA::[dbo] TO [{AppRole}];",
        };
        lines.AddRange(AppendOnlyTables.Select(t => $"DENY UPDATE, DELETE ON OBJECT::[dbo].[{t}] TO [{AppRole}];"));
        lines.AddRange(NoDeleteTables.Select(t => $"DENY DELETE ON OBJECT::[dbo].[{t}] TO [{AppRole}];"));
        lines.AddRange(ReadOnlyTables.Select(t => $"DENY INSERT, UPDATE, DELETE ON OBJECT::[dbo].[{t}] TO [{AppRole}];"));
        return string.Join(Environment.NewLine, lines);
    }
}
