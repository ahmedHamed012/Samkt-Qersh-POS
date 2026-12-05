using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FishRestaurant.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef</c>. Connection: <c>FISHPOS_DESIGN_CONNECTION</c> or LocalDB.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("FISHPOS_DESIGN_CONNECTION")
                         ?? "Server=(localdb)\\MSSQLLocalDB;Database=FishRestaurant_Design;Integrated Security=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection).Options;
        return new AppDbContext(options);
    }
}
