using FishRestaurant.Shared;
using Serilog;
using Serilog.Events;

namespace FishRestaurant.Infrastructure.Logging;

/// <summary>Rolling file logs per process in <c>%ProgramData%\FishRestaurant\logs</c>, 30 days kept (NFR-OPS-01).</summary>
public static class SerilogSetup
{
    public static ILogger CreateLogger(string processName, string? logsDirectory = null)
    {
        var directory = logsDirectory ?? AppPaths.LogsDirectory;
        Directory.CreateDirectory(directory);
        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Process", processName)
            .Enrich.WithProperty("Machine", Environment.MachineName)
            .WriteTo.File(
                Path.Combine(directory, $"{processName}-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
            .CreateLogger();
    }
}
