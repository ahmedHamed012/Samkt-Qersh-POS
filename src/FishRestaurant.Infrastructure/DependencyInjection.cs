using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Infrastructure.Persistence;
using FishRestaurant.Infrastructure.Persistence.Repositories;
using FishRestaurant.Infrastructure.Provisioning;
using FishRestaurant.Infrastructure.Security;
using FishRestaurant.Infrastructure.Stations;
using FishRestaurant.Infrastructure.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<ConnectionStringProvider>();
        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseSqlServer(
                sp.GetRequiredService<ConnectionStringProvider>().ConnectionString,
                sql => sql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(2), errorNumbersToAdd: null)));

        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IPasswordHasher, PasswordHasher>();
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<ISecretProtector, DpapiSecretProtector>();
        }

        services.AddSingleton<IStationConfigStore>(_ => new StationConfigStore());
        services.AddSingleton<DatabaseHealthProbe>();

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IPermissionRepository, PermissionRepository>();
        services.AddScoped<IUserSessionRepository, UserSessionRepository>();
        services.AddScoped<IWorkstationRepository, WorkstationRepository>();
        services.AddScoped<ISettingsRepository, SettingsRepository>();
        services.AddScoped<IAuditStore, AuditStore>();
        services.AddScoped<ISchemaInfoReader, SchemaInfoReader>();
        services.AddScoped<ICatalogRepository, CatalogRepository>();
        services.AddScoped<IBinaryAssetRepository, BinaryAssetRepository>();
        return services;
    }
}
