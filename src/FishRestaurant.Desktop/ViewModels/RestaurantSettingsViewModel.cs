using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Settings;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public sealed partial class RestaurantSettingsViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;

    public RestaurantSettingsViewModel(IUseCaseRunner runner, IAuthorizationService authorization, ILogger<RestaurantSettingsViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        CanEdit = authorization.Has(Permissions.Settings.Manage);
        _ = LoadAsync();
    }

    public bool CanEdit { get; }

    public bool IsReadOnly => !CanEdit;

    [ObservableProperty]
    public partial string NameAr { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Tagline { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Address { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Phone1 { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Phone2 { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceiptFooter { get; set; } = string.Empty;

    [ObservableProperty]
    public partial int MaxFailedLogins { get; set; }

    [ObservableProperty]
    public partial int LockoutMinutes { get; set; }

    [ObservableProperty]
    public partial int IdleLockMinutes { get; set; }

    [RelayCommand]
    private Task LoadAsync() => ExecuteAsync(async () =>
    {
        var profile = await _runner.RunAsync<SettingsService, RestaurantProfile>((s, ct) => s.GetRestaurantProfileAsync(ct));
        var security = await _runner.RunAsync<SettingsService, SecuritySettings>((s, ct) => s.GetSecuritySettingsAsync(ct));
        (NameAr, Tagline, Address, Phone1, Phone2, ReceiptFooter) = (profile.NameAr, profile.Tagline, profile.Address, profile.Phone1, profile.Phone2, profile.ReceiptFooter);
        (MaxFailedLogins, LockoutMinutes, IdleLockMinutes) = (security.MaxFailedLogins, security.LockoutMinutes, security.IdleLockMinutes);
    });

    [RelayCommand]
    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        var profile = await _runner.RunAsync<SettingsService, Result>((s, ct) =>
            s.UpdateRestaurantProfileAsync(new RestaurantProfile(NameAr, Tagline, Address, Phone1, Phone2, ReceiptFooter), ct));
        if (ShowIfFailed(profile))
        {
            return;
        }

        var security = await _runner.RunAsync<SettingsService, Result>((s, ct) =>
            s.UpdateSecuritySettingsAsync(new SecuritySettings(MaxFailedLogins, LockoutMinutes, IdleLockMinutes), ct));
        if (ShowIfFailed(security))
        {
            return;
        }

        InfoMessage = Strings.Common_Saved;
    });
}
