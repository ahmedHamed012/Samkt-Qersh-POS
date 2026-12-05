using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Domain.Stations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public sealed record NavItem(string Title, string Glyph, Func<object> CreatePage);

public sealed partial class ShellViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;
    private readonly IAppNavigator _navigator;

    public ShellViewModel(
        IServiceProvider services,
        IUseCaseRunner runner,
        IAppNavigator navigator,
        IAuthorizationService authorization,
        ICurrentUser user,
        ICurrentStation station,
        ILogger<ShellViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        _navigator = navigator;
        UserText = string.Format(Strings.Culture, Strings.Shell_User, user.DisplayName);
        StationText = station.Name;
        IsFloor1 = station.StationType == StationType.Floor1RawTakeaway;

        // Hiding entries is a convenience only; every use case re-checks its permission (FR-IAM-03).
        NavItems.Add(new NavItem(Strings.Nav_Home, "", () => services.GetRequiredService<HomeViewModel>()));
        if (authorization.Has(Permissions.Catalog.View))
        {
            NavItems.Add(new NavItem(Strings.Nav_DailyPrices, "", () => services.GetRequiredService<DailyPricesViewModel>()));
            NavItems.Add(new NavItem(Strings.Nav_Catalog, "", () => services.GetRequiredService<CatalogViewModel>()));
            NavItems.Add(new NavItem(Strings.Nav_MenuOptions, "", () => services.GetRequiredService<MenuOptionsViewModel>()));
        }

        if (authorization.Has(Permissions.Users.View))
        {
            NavItems.Add(new NavItem(Strings.Nav_Users, "", () => services.GetRequiredService<UsersViewModel>()));
        }

        if (authorization.Has(Permissions.Settings.View))
        {
            NavItems.Add(new NavItem(Strings.Nav_Settings, "", () => services.GetRequiredService<RestaurantSettingsViewModel>()));
        }

        NavItems.Add(new NavItem(Strings.Nav_ChangePassword, "", () => services.GetRequiredService<ChangePasswordViewModel>()));
        Navigate(NavItems[0]);
    }

    public ObservableCollection<NavItem> NavItems { get; } = [];

    public string UserText { get; }

    public string StationText { get; }

    public bool IsFloor1 { get; }

    [ObservableProperty]
    public partial object? CurrentPage { get; set; }

    [ObservableProperty]
    public partial NavItem? SelectedItem { get; set; }

    [RelayCommand]
    private void Navigate(NavItem item)
    {
        SelectedItem = item;
        CurrentPage = item.CreatePage();
    }

    [RelayCommand]
    private void Lock() => _navigator.Lock();

    [RelayCommand]
    private Task LogoutAsync() => ExecuteAsync(async () =>
    {
        await _runner.RunAsync<AuthenticationService>((s, ct) => s.LogoutAsync(cancellationToken: ct));
        _navigator.ShowLogin();
    });
}
