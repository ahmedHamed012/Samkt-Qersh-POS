using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Configuration;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Settings;

public sealed record RestaurantProfile(string NameAr, string Tagline, string Address, string Phone1, string Phone2, string ReceiptFooter);

public sealed record SecuritySettings(int MaxFailedLogins, int LockoutMinutes, int IdleLockMinutes);

public sealed class SettingsService(
    IAuthorizationService authorization,
    ISettingsRepository repository,
    ISettingsReader reader,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    ICurrentUser currentUser)
{
    public async Task<RestaurantProfile> GetRestaurantProfileAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Settings.View);
        return new RestaurantProfile(
            await reader.GetAsync(SettingKeys.Restaurant.NameAr, cancellationToken),
            await reader.GetAsync(SettingKeys.Restaurant.Tagline, cancellationToken),
            await reader.GetAsync(SettingKeys.Restaurant.Address, cancellationToken),
            await reader.GetAsync(SettingKeys.Restaurant.Phone1, cancellationToken),
            await reader.GetAsync(SettingKeys.Restaurant.Phone2, cancellationToken),
            await reader.GetAsync(SettingKeys.Restaurant.ReceiptFooter, cancellationToken));
    }

    public async Task<Result> UpdateRestaurantProfileAsync(RestaurantProfile profile, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Settings.Manage);
        return await SaveAsync(
            [
                Change(SettingKeys.Restaurant.NameAr, profile.NameAr.Trim()),
                Change(SettingKeys.Restaurant.Tagline, profile.Tagline.Trim()),
                Change(SettingKeys.Restaurant.Address, profile.Address.Trim()),
                Change(SettingKeys.Restaurant.Phone1, profile.Phone1.Trim()),
                Change(SettingKeys.Restaurant.Phone2, profile.Phone2.Trim()),
                Change(SettingKeys.Restaurant.ReceiptFooter, profile.ReceiptFooter.Trim()),
            ],
            cancellationToken);
    }

    public async Task<SecuritySettings> GetSecuritySettingsAsync(CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Settings.View);
        return new SecuritySettings(
            await reader.GetAsync(SettingKeys.Security.MaxFailedLogins, cancellationToken),
            await reader.GetAsync(SettingKeys.Security.LockoutMinutes, cancellationToken),
            await reader.GetAsync(SettingKeys.Security.IdleLockMinutes, cancellationToken));
    }

    public async Task<Result> UpdateSecuritySettingsAsync(SecuritySettings settings, CancellationToken cancellationToken = default)
    {
        authorization.Demand(Permissions.Settings.Manage);
        return await SaveAsync(
            [
                Change(SettingKeys.Security.MaxFailedLogins, settings.MaxFailedLogins),
                Change(SettingKeys.Security.LockoutMinutes, settings.LockoutMinutes),
                Change(SettingKeys.Security.IdleLockMinutes, settings.IdleLockMinutes),
            ],
            cancellationToken);
    }

    private static (SettingDefinition Definition, string Text, bool Valid) Change<T>(SettingDefinition<T> definition, T value) =>
        (definition, definition.Format(value), definition.IsValidValue(value));

    private async Task<Result> SaveAsync(IReadOnlyList<(SettingDefinition Definition, string Text, bool Valid)> changes, CancellationToken cancellationToken)
    {
        var invalid = changes.FirstOrDefault(c => !c.Valid);
        if (invalid.Definition is not null)
        {
            return DomainErrors.Settings.Validation.With("key", invalid.Definition.Key);
        }

        var now = clock.UtcNow;
        foreach (var (definition, text, _) in changes)
        {
            var row = await repository.GetAsync(definition.Key, cancellationToken);
            var oldText = row?.Value ?? definition.DefaultText;
            if (row is not null && row.Value == text)
            {
                continue;
            }

            if (row is null)
            {
                if (text == definition.DefaultText)
                {
                    continue;
                }

                repository.Add(new ApplicationSetting(definition.Key, text, definition.ValueType, now, currentUser.UserId));
            }
            else
            {
                row.Change(text, now, currentUser.UserId);
            }

            audit.Record(AuditActions.SettingChanged, nameof(ApplicationSetting), definition.Key, new { Value = oldText }, new { Value = text });
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return DomainErrors.Settings.ConcurrencyConflict;
        }

        return Result.Success();
    }
}
