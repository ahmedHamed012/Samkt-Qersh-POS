using System.Text.Json;
using System.Text.Json.Serialization;
using FishRestaurant.Application.Abstractions;
using FishRestaurant.Shared;
using Microsoft.Data.SqlClient;

namespace FishRestaurant.Infrastructure.Stations;

public enum DatabaseAuthMode
{
    /// <summary>Production: the least-privilege <c>fishpos_app</c> SQL login, password protected with DPAPI.</summary>
    SqlLogin,

    /// <summary>Development / single-PC only: the Windows account of the running user.</summary>
    Windows,
}

/// <summary>
/// Contents of <c>%ProgramData%\FishRestaurant\station.json</c>. Written by Setup; read by Desktop and the Agent.
/// Contains no plain-text secret.
/// </summary>
public sealed record StationConfig
{
    public int WorkstationId { get; init; }

    public required string Server { get; init; }

    public required string Database { get; init; }

    [JsonConverter(typeof(JsonStringEnumConverter<DatabaseAuthMode>))]
    public DatabaseAuthMode AuthMode { get; init; }

    public string? SqlUser { get; init; }

    /// <summary>DPAPI-protected password (base64). Null for <see cref="DatabaseAuthMode.Windows"/>.</summary>
    public string? ProtectedSqlPassword { get; init; }
}

public interface IStationConfigStore
{
    string FilePath { get; }

    StationConfig? Load();

    void Save(StationConfig config);
}

internal sealed class StationConfigStore(string? filePath = null) : IStationConfigStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string FilePath { get; } = filePath ?? AppPaths.StationConfigFile;

    public StationConfig? Load()
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        using var stream = File.OpenRead(FilePath);
        return JsonSerializer.Deserialize<StationConfig>(stream, Json);
    }

    public void Save(StationConfig config)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(config, Json));
        File.Move(temp, FilePath, overwrite: true);
    }
}

public static class ConnectionStrings
{
    /// <summary>Builds the runtime connection string. TLS on, self-signed certificate accepted (ADR-005).</summary>
    public static string Build(StationConfig config, ISecretProtector protector, string applicationName)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = config.Server,
            InitialCatalog = config.Database,
            Encrypt = SqlConnectionEncryptOption.Mandatory,
            TrustServerCertificate = true,
            ApplicationName = applicationName,
            ConnectTimeout = 5,
            MultipleActiveResultSets = false,
        };

        if (config.AuthMode == DatabaseAuthMode.Windows)
        {
            builder.IntegratedSecurity = true;
        }
        else
        {
            builder.UserID = config.SqlUser ?? throw new InvalidOperationException("station.json has no SQL user.");
            builder.Password = protector.Unprotect(config.ProtectedSqlPassword ?? throw new InvalidOperationException("station.json has no SQL password."));
        }

        return builder.ConnectionString;
    }
}

/// <summary>Holds the connection string for this process; set once at startup from <c>station.json</c>.</summary>
public sealed class ConnectionStringProvider
{
    private string? _connectionString;

    public bool IsConfigured => _connectionString is not null;

    public string ConnectionString => _connectionString ?? throw new InvalidOperationException("The database connection has not been configured.");

    public void Set(string connectionString) => _connectionString = connectionString;
}
