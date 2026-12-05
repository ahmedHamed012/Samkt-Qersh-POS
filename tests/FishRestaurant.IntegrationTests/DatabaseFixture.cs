using FishRestaurant.Application;
using FishRestaurant.Application.Identity;
using FishRestaurant.Domain.Stations;
using FishRestaurant.Infrastructure;
using FishRestaurant.Infrastructure.Provisioning;
using FishRestaurant.Infrastructure.Stations;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace FishRestaurant.IntegrationTests;

/// <summary>
/// Provisions a throw-away database through the real Setup code path. Server: <c>FISHPOS_TEST_SQL_SERVER</c>
/// (default LocalDB). Uses Windows authentication because LocalDB has no SQL logins.
/// </summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public string Server { get; } = Environment.GetEnvironmentVariable("FISHPOS_TEST_SQL_SERVER") ?? @"(localdb)\MSSQLLocalDB";

    public string Database { get; } = "FishPosTest_" + Guid.NewGuid().ToString("N")[..10];

    public ProvisioningResult Provisioning { get; private set; } = null!;

    public int Floor1WorkstationId { get; private set; }

    public int Floor2WorkstationId { get; private set; }

    public string AdminConnectionString => DatabaseProvisioner.AdminConnectionString(Server, Database);

    public DatabaseProvisioner Provisioner { get; } = new(new TestClock(), NullLogger<DatabaseProvisioner>.Instance);

    public async ValueTask InitializeAsync()
    {
        Provisioning = await Provisioner.ProvisionAsync(new ProvisioningRequest(Server, Database, DatabaseAuthMode.Windows));
        Floor1WorkstationId = await Provisioner.RegisterWorkstationAsync(Server, Database, "الدور الأول", StationType.Floor1RawTakeaway, "TEST-PC1", isPrimary: true);
        Floor2WorkstationId = await Provisioner.RegisterWorkstationAsync(Server, Database, "الدور الثاني", StationType.Floor2Indoor, "TEST-PC2", isPrimary: false);

        // First-run bootstrap, exactly as Setup does it.
        await using var services = CreateServices();
        await using var scope = services.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<BootstrapService>()
            .CreateFirstManagerAsync(new CreateFirstManagerCommand(OwnerUsername, "صاحب المطعم", OwnerPassword));
        if (created.IsFailure)
        {
            throw new InvalidOperationException("Bootstrap failed: " + created.Error);
        }
    }

    public const string OwnerUsername = "owner";

    public const string OwnerPassword = "Owner#2026";

    /// <summary>A DI container wired like the desktop app, pointing at the test database.</summary>
    public ServiceProvider CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication();
        services.AddInfrastructure();
        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        provider.GetRequiredService<ConnectionStringProvider>().Set(AdminConnectionString);
        return provider;
    }

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new SqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        return await cmd.ExecuteScalarAsync();
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(AdminConnectionString);
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        SqlConnection.ClearAllPools();
        await using var connection = new SqlConnection(DatabaseProvisioner.AdminConnectionString(Server, "master"));
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = $"IF DB_ID(N'{Database}') IS NOT NULL BEGIN ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{Database}]; END";
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
    public const string Name = "database";
}

internal sealed class TestClock : FishRestaurant.Application.Abstractions.IClock
{
    public DateTime UtcNow { get; set; } = DateTime.UtcNow;
}
