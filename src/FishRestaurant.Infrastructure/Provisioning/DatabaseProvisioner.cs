using System.Security.Cryptography;
using System.Text.RegularExpressions;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Platform;
using FishRestaurant.Domain.Platform;
using FishRestaurant.Domain.Stations;
using FishRestaurant.Infrastructure.Persistence;
using FishRestaurant.Infrastructure.Stations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Infrastructure.Provisioning;

public sealed record ServerInfo(string Version, string Edition, bool IntegratedSecurityOnly, bool IsSysAdmin);

public sealed record ProvisioningRequest(string Server, string Database, DatabaseAuthMode AppAuthMode, string? ExistingAppPassword = null);

public sealed record ProvisioningResult(
    bool CreatedDatabase,
    IReadOnlyList<string> AppliedMigrations,
    int SchemaVersion,
    string? AppLogin,
    string? AppPassword,
    int MenuProductsImported = 0);

public sealed class ProvisioningException : Exception
{
    public ProvisioningException()
    {
    }

    public ProvisioningException(string message)
        : base(message)
    {
    }

    public ProvisioningException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Creates or upgrades the database on the primary PC (R-3 minimal Setup). Runs with Windows authentication as a
/// SQL Server sysadmin (local administrator). Desktop and the Agent never call this (architecture §10).
/// </summary>
public sealed partial class DatabaseProvisioner(IClock clock, ILogger<DatabaseProvisioner> logger)
{
    public static string AdminConnectionString(string server, string database) => new SqlConnectionStringBuilder
    {
        DataSource = server,
        InitialCatalog = database,
        IntegratedSecurity = true,
        Encrypt = SqlConnectionEncryptOption.Optional,
        TrustServerCertificate = true,
        ConnectTimeout = 10,
        ApplicationName = "FishRestaurant.Setup",
    }.ConnectionString;

    public static void ValidateDatabaseName(string database)
    {
        if (!DatabaseNamePattern().IsMatch(database))
        {
            throw new ProvisioningException("Database name may contain only letters, digits and underscores (1–100).");
        }
    }

    public async Task<ServerInfo> GetServerInfoAsync(string server, CancellationToken cancellationToken = default)
    {
        await using var sql = new SqlConnection(AdminConnectionString(server, "master"));
        await sql.OpenAsync(cancellationToken);
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = """
            SELECT CAST(SERVERPROPERTY('ProductVersion') AS nvarchar(64)),
                   CAST(SERVERPROPERTY('Edition') AS nvarchar(128)),
                   CAST(SERVERPROPERTY('IsIntegratedSecurityOnly') AS int),
                   IS_SRVROLEMEMBER('sysadmin')
            """;
        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var info = new ServerInfo(reader.GetString(0), reader.GetString(1), reader.GetInt32(2) == 1, !reader.IsDBNull(3) && reader.GetInt32(3) == 1);
        logger.LogInformation("SQL Server {Server}: {Version} {Edition}, integrated-only={IntegratedOnly}, sysadmin={SysAdmin}", server, info.Version, info.Edition, info.IntegratedSecurityOnly, info.IsSysAdmin);
        return info;
    }

    public async Task<ProvisioningResult> ProvisionAsync(ProvisioningRequest request, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        ValidateDatabaseName(request.Database);
        progress?.Report("checking-server");
        var server = await GetServerInfoAsync(request.Server, cancellationToken);
        if (!server.IsSysAdmin)
        {
            throw new ProvisioningException("The current Windows account is not a SQL Server administrator (sysadmin). Run Setup as administrator.");
        }

        if (request.AppAuthMode == DatabaseAuthMode.SqlLogin && server.IntegratedSecurityOnly)
        {
            throw new ProvisioningException("SQL Server accepts Windows authentication only. Enable mixed-mode authentication, or use Windows authentication on a single development PC.");
        }

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(AdminConnectionString(request.Server, request.Database), sql => sql.CommandTimeout(120))
            .Options;
        await using var db = new AppDbContext(options);

        var created = !await DatabaseExistsAsync(request.Server, request.Database, cancellationToken);
        if (created)
        {
            // Created explicitly so the collation (ERD §1) never depends on the server default.
            progress?.Report("creating-database");
            await CreateDatabaseAsync(request.Server, request.Database, cancellationToken);
        }

        var pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
        progress?.Report("migrating");
        logger.LogInformation("Provisioning {Database} on {Server}: new={Created}, pending migrations={Pending}", request.Database, request.Server, created, pending);
        await db.Database.MigrateAsync(cancellationToken);

        progress?.Report("configuring-database");
        await EnsureReadCommittedSnapshotAsync(request.Server, request.Database, cancellationToken);

        progress?.Report("seeding");
        await ReferenceDataSeeder.SeedAsync(db, cancellationToken);
        progress?.Report("seeding-menu");
        var menuProducts = await MenuSeeder.SeedIfEmptyAsync(db, clock.UtcNow, cancellationToken);
        if (menuProducts > 0)
        {
            logger.LogInformation("Imported the initial menu: {Count} products", menuProducts);
        }


        progress?.Report("securing");
        await db.Database.ExecuteSqlRawAsync(DatabaseSecurityPolicy.BuildRoleScript(), cancellationToken);
        string? password = null;
        if (request.AppAuthMode == DatabaseAuthMode.SqlLogin)
        {
            password = request.ExistingAppPassword ?? GeneratePassword();
            await EnsureAppLoginAsync(request.Server, request.Database, password, cancellationToken);
        }

        var lastMigration = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).Last();
        var info = await db.SchemaInfo.FirstOrDefaultAsync(cancellationToken);
        if (info is null)
        {
            db.SchemaInfo.Add(new SchemaInfo(SchemaVersions.Current, SchemaVersions.MinAppVersion, lastMigration, clock.UtcNow));
        }
        else
        {
            info.Update(SchemaVersions.Current, SchemaVersions.MinAppVersion, lastMigration, clock.UtcNow);
        }

        await db.SaveChangesAsync(cancellationToken);
        progress?.Report("done");
        return new ProvisioningResult(created, pending, SchemaVersions.Current, request.AppAuthMode == DatabaseAuthMode.SqlLogin ? DatabaseSecurityPolicy.AppLogin : null, password, menuProducts);
    }

    /// <summary>Registers this PC as a workstation, or re-binds the existing row for the same machine name.</summary>
    public async Task<int> RegisterWorkstationAsync(
        string server,
        string database,
        string name,
        StationType stationType,
        string machineName,
        bool isPrimary,
        CancellationToken cancellationToken = default)
    {
        ValidateDatabaseName(database);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(AdminConnectionString(server, database)).Options;
        await using var db = new AppDbContext(options);
        var station = await db.Workstations.FirstOrDefaultAsync(w => w.MachineName == machineName, cancellationToken)
                      ?? await db.Workstations.FirstOrDefaultAsync(w => w.Name == name, cancellationToken);
        if (station is null)
        {
            station = new Workstation(name, stationType, machineName, isPrimary, clock.UtcNow);
            db.Workstations.Add(station);
        }
        else
        {
            station.Rebind(machineName, stationType);
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Workstation {Name} (#{Id}, {Type}) registered for {Machine}", name, station.Id, stationType, machineName);
        return station.Id;
    }

    internal static string GeneratePassword()
    {
        // Mixed classes guarantee SQL Server's CHECK_POLICY complexity; no quotes or brackets.
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        return "Fp9#" + RandomNumberGenerator.GetString(alphabet, 28);
    }

    private static async Task<bool> DatabaseExistsAsync(string server, string database, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(AdminConnectionString(server, "master"));
        await sql.OpenAsync(cancellationToken);
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = "SELECT DB_ID(@db)";
        cmd.Parameters.AddWithValue("@db", database);
        return await cmd.ExecuteScalarAsync(cancellationToken) is not DBNull and not null;
    }

    private static async Task CreateDatabaseAsync(string server, string database, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(AdminConnectionString(server, "master"));
        await sql.OpenAsync(cancellationToken);
        await using var cmd = sql.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE [{database}] COLLATE {AppDbContext.Collation}";
        cmd.CommandTimeout = 120;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task EnsureReadCommittedSnapshotAsync(string server, string database, CancellationToken cancellationToken)
    {
        await using var sql = new SqlConnection(AdminConnectionString(server, "master"));
        await sql.OpenAsync(cancellationToken);
        await using var check = sql.CreateCommand();
        check.CommandText = "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE name = @db";
        check.Parameters.AddWithValue("@db", database);
        if (await check.ExecuteScalarAsync(cancellationToken) is true)
        {
            return;
        }

        await using var alter = sql.CreateCommand();
        alter.CommandText = $"ALTER DATABASE [{database}] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE";
        alter.CommandTimeout = 60;
        await alter.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task EnsureAppLoginAsync(string server, string database, string password, CancellationToken cancellationToken)
    {
        await using (var master = new SqlConnection(AdminConnectionString(server, "master")))
        {
            await master.OpenAsync(cancellationToken);
            await using var cmd = master.CreateCommand();
            cmd.CommandText = """
                DECLARE @sql nvarchar(max);
                IF SUSER_ID(@login) IS NULL
                    SET @sql = N'CREATE LOGIN ' + QUOTENAME(@login) + N' WITH PASSWORD = ' + QUOTENAME(@pwd, '''')
                             + N', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF, DEFAULT_DATABASE = ' + QUOTENAME(@db);
                ELSE
                    SET @sql = N'ALTER LOGIN ' + QUOTENAME(@login) + N' WITH PASSWORD = ' + QUOTENAME(@pwd, '''')
                             + N', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF; ALTER LOGIN ' + QUOTENAME(@login) + N' ENABLE;';
                EXEC (@sql);
                """;
            cmd.Parameters.AddWithValue("@login", DatabaseSecurityPolicy.AppLogin);
            cmd.Parameters.AddWithValue("@pwd", password);
            cmd.Parameters.AddWithValue("@db", database);
            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var db = new SqlConnection(AdminConnectionString(server, database));
        await db.OpenAsync(cancellationToken);
        await using var user = db.CreateCommand();
        user.CommandText = $"""
            IF DATABASE_PRINCIPAL_ID(N'{DatabaseSecurityPolicy.AppLogin}') IS NULL
                CREATE USER [{DatabaseSecurityPolicy.AppLogin}] FOR LOGIN [{DatabaseSecurityPolicy.AppLogin}];
            ALTER ROLE [{DatabaseSecurityPolicy.AppRole}] ADD MEMBER [{DatabaseSecurityPolicy.AppLogin}];
            """;
        await user.ExecuteNonQueryAsync(cancellationToken);
    }

    [GeneratedRegex("^[A-Za-z0-9_]{1,100}$", RegexOptions.CultureInvariant)]
    private static partial Regex DatabaseNamePattern();
}
