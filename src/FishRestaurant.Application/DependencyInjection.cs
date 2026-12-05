using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Catalog;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Platform;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Settings;
using FishRestaurant.Application.Stations;
using FishRestaurant.Application.Time;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Application services are scoped: hosts create one DI scope per use-case call (one DbContext, one correlation id).
    /// Session/station state and authorization are process-wide singletons.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddSingleton<SessionState>();
        services.AddSingleton<ICurrentUser>(sp => sp.GetRequiredService<SessionState>());
        services.AddSingleton<ICurrentStation>(sp => sp.GetRequiredService<SessionState>());
        services.AddSingleton<IAuthorizationService, AuthorizationService>();

        services.AddScoped<IOperationContext, OperationContext>();
        services.AddScoped<IAuditTrail, AuditTrail>();
        services.AddScoped<ISettingsReader, SettingsReader>();
        services.AddScoped<IBusinessCalendar, BusinessCalendar>();

        services.AddScoped<AuthenticationService>();
        services.AddScoped<ManagerOverrideService>();
        services.AddScoped<UserAdministrationService>();
        services.AddScoped<RoleAdministrationService>();
        services.AddScoped<BootstrapService>();
        services.AddScoped<SettingsService>();
        services.AddScoped<StationStartupService>();
        services.AddScoped<PlatformStatusService>();
        services.AddScoped<CatalogAdministrationService>();
        services.AddScoped<DailyPriceService>();
        services.AddScoped<MenuOptionsService>();
        services.AddScoped<MenuQueryService>();

        services.AddSingleton<IValidator<SaveCategoryCommand>, SaveCategoryValidator>();
        services.AddSingleton<IValidator<SaveProductCommand>, SaveProductValidator>();
        services.AddSingleton<IValidator<SaveOptionGroupCommand>, SaveOptionGroupValidator>();
        services.AddSingleton<IValidator<SavePreparationMethodCommand>, SavePreparationMethodValidator>();

        services.AddSingleton<IValidator<CreateUserCommand>, CreateUserValidator>();
        services.AddSingleton<IValidator<UpdateUserCommand>, UpdateUserValidator>();
        services.AddSingleton<IValidator<CreateFirstManagerCommand>, CreateFirstManagerValidator>();
        return services;
    }
}
