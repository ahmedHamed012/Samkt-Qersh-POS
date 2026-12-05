using FishRestaurant.Application;
using FishRestaurant.Infrastructure;
using FishRestaurant.Infrastructure.Logging;
using FishRestaurant.StationAgent;
using Serilog;

// Station Agent (ADR-004). Phase 1 ships only the host skeleton; the print worker, heartbeat and
// scheduled backups arrive in Phase 4 (R-2). Runs as a Windows service in production, as a console in dev.
Log.Logger = SerilogSetup.CreateLogger("agent");
try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Services.AddWindowsService(options => options.ServiceName = "FishRestaurant.StationAgent");
    builder.Logging.ClearProviders();
    builder.Services.AddSerilog();
    builder.Services.AddApplication();
    builder.Services.AddInfrastructure();
    builder.Services.AddHostedService<AgentWorker>();
    await builder.Build().RunAsync();
}
catch (Exception ex) when (ex is not OperationCanceledException)
{
    Log.Fatal(ex, "Station Agent terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
