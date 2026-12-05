using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public sealed partial class LoginViewModel(IUseCaseRunner runner, IAppNavigator navigator, ICurrentStation station, ILogger<LoginViewModel> logger)
    : ViewModelBase(logger)
{
    [ObservableProperty]
    public partial string Username { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    public string StationText => string.Format(Strings.Culture, Strings.Login_Station, station.IsKnown ? station.Name : "—");

    [RelayCommand]
    private Task LoginAsync() => ExecuteAsync(async () =>
    {
        var result = await runner.RunAsync<AuthenticationService, Result<UserIdentity>>((s, ct) => s.LoginAsync(Username, Password, ct));
        Password = string.Empty;
        if (ShowIfFailed(result))
        {
            return;
        }

        navigator.OnLoggedIn(result.Value);
    });
}
