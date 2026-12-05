using System.Diagnostics;
using FishRestaurant.Infrastructure.Stations;
using Microsoft.Data.SqlClient;

namespace FishRestaurant.Infrastructure.Persistence;

/// <summary>Cheap connectivity check used by the connection monitor (NFR-REL-01 banner) and diagnostics.</summary>
public sealed class DatabaseHealthProbe(ConnectionStringProvider connection)
{
    public async Task<ProbeResult> ProbeAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (!connection.IsConfigured)
        {
            return new ProbeResult(false, null, "not configured");
        }

        var builder = new SqlConnectionStringBuilder(connection.ConnectionString)
        {
            ConnectTimeout = Math.Max(1, (int)timeout.TotalSeconds),
            Pooling = true,
        };
        var watch = Stopwatch.StartNew();
        try
        {
            await using var sql = new SqlConnection(builder.ConnectionString);
            await sql.OpenAsync(cancellationToken);
            await using var command = sql.CreateCommand();
            command.CommandText = "SELECT 1";
            command.CommandTimeout = Math.Max(1, (int)timeout.TotalSeconds);
            await command.ExecuteScalarAsync(cancellationToken);
            return new ProbeResult(true, watch.Elapsed, null);
        }
        catch (SqlException ex)
        {
            // A dead pooled connection would otherwise keep failing after the server comes back.
            SqlConnection.ClearAllPools();
            return new ProbeResult(false, null, $"{ex.Number}: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            return new ProbeResult(false, null, ex.Message);
        }
    }
}

public sealed record ProbeResult(bool IsHealthy, TimeSpan? Latency, string? Failure);
