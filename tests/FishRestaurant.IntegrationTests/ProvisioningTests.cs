using FishRestaurant.Application.Platform;
using FishRestaurant.Application.Security;
using FishRestaurant.Infrastructure.Provisioning;
using FishRestaurant.Infrastructure.Stations;
using Microsoft.Data.SqlClient;

namespace FishRestaurant.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public sealed class ProvisioningTests(DatabaseFixture db)
{
    [Fact]
    public void Migrations_apply_on_an_empty_database()
    {
        db.Provisioning.CreatedDatabase.ShouldBeTrue();
        db.Provisioning.AppliedMigrations.ShouldContain(m => m.EndsWith("_InitialFoundation", StringComparison.Ordinal));
        db.Provisioning.SchemaVersion.ShouldBe(SchemaVersions.Current);
    }

    [Fact]
    public async Task Database_uses_the_arabic_collation_and_read_committed_snapshot()
    {
        (await db.ScalarAsync("SELECT CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS nvarchar(128))")).ShouldBe("Arabic_100_CI_AI");
        (await db.ScalarAsync("SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = DB_NAME()")).ShouldBe(true);
    }

    [Fact]
    public async Task SchemaInfo_records_the_current_version()
    {
        (await db.ScalarAsync("SELECT SchemaVersion FROM dbo.SchemaInfo WHERE Id = 1")).ShouldBe(SchemaVersions.Current);
    }

    [Fact]
    public async Task Provisioning_is_idempotent()
    {
        var again = await db.Provisioner.ProvisionAsync(new ProvisioningRequest(db.Server, db.Database, DatabaseAuthMode.Windows));
        again.CreatedDatabase.ShouldBeFalse();
        again.AppliedMigrations.ShouldBeEmpty();
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.Permissions")).ShouldBe(Permissions.All.Count);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.Roles")).ShouldBe(SystemRoles.All.Count);
    }

    [Fact]
    public async Task Every_code_permission_is_seeded_and_granted_to_the_manager_role()
    {
        var managerPermissionCount = await db.ScalarAsync("""
            SELECT COUNT(*) FROM dbo.RolePermissions rp JOIN dbo.Roles r ON r.Id = rp.RoleId WHERE r.Code = 'Manager'
            """);
        managerPermissionCount.ShouldBe(Permissions.All.Count);
    }

    [Theory]
    [InlineData("UX_UserSessions_OpenPerWorkstation", "UserSessions", "([LogoutUtc] IS NULL)")]
    [InlineData("UX_Workstations_SinglePrimary", "Workstations", "([IsPrimary]=(1))")]
    public async Task Filtered_unique_indexes_exist(string index, string table, string filter)
    {
        var definition = await db.ScalarAsync($"""
            SELECT i.filter_definition FROM sys.indexes i
            WHERE i.name = N'{index}' AND i.object_id = OBJECT_ID(N'dbo.{table}') AND i.is_unique = 1 AND i.has_filter = 1
            """);
        definition.ShouldBe(filter);
    }

    [Fact]
    public async Task A_second_primary_workstation_is_rejected()
    {
        var ex = await Should.ThrowAsync<SqlException>(() => db.ExecuteAsync("""
            INSERT INTO dbo.Workstations (Name, StationType, MachineName, IsPrimary, IsActive, CreatedAtUtc)
            VALUES (N'second primary', 1, N'OTHER', 1, 1, SYSUTCDATETIME())
            """));
        ex.Number.ShouldBe(2601); // duplicate key in unique index
    }

    [Fact]
    public async Task Only_one_open_login_session_per_workstation()
    {
        var userId = await EnsureProbeUserAsync();
        var insert = $"INSERT INTO dbo.UserSessions (UserId, WorkstationId, LoginUtc) VALUES ({userId}, {db.Floor2WorkstationId}, SYSUTCDATETIME())";
        await db.ExecuteAsync(insert);
        var ex = await Should.ThrowAsync<SqlException>(() => db.ExecuteAsync(insert));
        ex.Number.ShouldBe(2601);
        await db.ExecuteAsync($"UPDATE dbo.UserSessions SET LogoutUtc = SYSUTCDATETIME(), EndReason = 1 WHERE WorkstationId = {db.Floor2WorkstationId} AND LogoutUtc IS NULL");
    }

    [Theory]
    [InlineData("DELETE FROM dbo.AuditLogs WHERE 1 = 0")]
    [InlineData("UPDATE dbo.AuditLogs SET Reason = N'x' WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.UserSessions WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.Users WHERE 1 = 0")]
    [InlineData("UPDATE dbo.SchemaInfo SET SchemaVersion = 99 WHERE 1 = 0")]
    [InlineData("CREATE TABLE dbo.Sneaky (Id int)")]
    [InlineData("UPDATE dbo.ProductPriceHistory SET NewPrice = 0 WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.ProductPriceHistory WHERE 1 = 0")]
    [InlineData("UPDATE dbo.PreparationMethodPriceHistory SET NewFee = 0 WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.Products WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.ProductVariants WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.Categories WHERE 1 = 0")]
    public async Task App_role_is_denied_ledger_changes_and_ddl(string statement)
    {
        var ex = await Should.ThrowAsync<SqlException>(() => RunAsAppRoleAsync(statement));
        ex.Number.ShouldBeOneOf(229, 262); // permission denied on object / in database
    }

    [Theory]
    [InlineData("SELECT TOP (1) Id FROM dbo.Users")]
    [InlineData("UPDATE dbo.Users SET DisplayName = DisplayName WHERE 1 = 0")]
    [InlineData("INSERT INTO dbo.AuditLogs (AtUtc, Action, EntityType, CorrelationId) VALUES (SYSUTCDATETIME(), 'Probe', 'Probe', NEWID())")]
    [InlineData("DELETE FROM dbo.UserRoles WHERE 1 = 0")]
    [InlineData("UPDATE dbo.ProductVariants SET Price = Price WHERE 1 = 0")]
    [InlineData("DELETE FROM dbo.ProductOptionGroupLinks WHERE 1 = 0")]
    public async Task App_role_can_do_normal_work(string statement) => await RunAsAppRoleAsync(statement);

    private async Task RunAsAppRoleAsync(string statement)
    {
        await db.ExecuteAsync($"""
            IF DATABASE_PRINCIPAL_ID(N'role_probe') IS NULL CREATE USER role_probe WITHOUT LOGIN;
            ALTER ROLE [{DatabaseSecurityPolicy.AppRole}] ADD MEMBER role_probe;
            """);
        await using var connection = new SqlConnection(db.AdminConnectionString);
        await connection.OpenAsync();
        await using (var impersonate = connection.CreateCommand())
        {
            impersonate.CommandText = "EXECUTE AS USER = N'role_probe'";
            await impersonate.ExecuteNonQueryAsync();
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = statement;
            await cmd.ExecuteNonQueryAsync();
        }
        finally
        {
            await using var revert = connection.CreateCommand();
            revert.CommandText = "REVERT";
            await revert.ExecuteNonQueryAsync();
        }
    }

    private async Task<int> EnsureProbeUserAsync()
    {
        var id = await db.ScalarAsync("SELECT Id FROM dbo.Users WHERE Username = 'probe'");
        if (id is int existing)
        {
            return existing;
        }

        return (int)(await db.ScalarAsync("""
            INSERT INTO dbo.Users (Username, DisplayName, PasswordHash, IsActive, FailedLoginCount, MustChangePassword, CreatedAtUtc)
            OUTPUT inserted.Id VALUES ('probe', N'Probe', 'x', 1, 0, 0, SYSUTCDATETIME())
            """))!;
    }
}
