using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Domain.Common;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

/// <summary>FR-IAM-07: idle lock. Locking ends nothing; unlocking needs the same user's password.</summary>
public sealed partial class LockViewModel(IUseCaseRunner runner, IAppNavigator navigator, ICurrentUser user, ILogger<LockViewModel> logger)
    : ViewModelBase(logger)
{
    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    public string DisplayName => user.IsAuthenticated ? user.DisplayName : string.Empty;

    [RelayCommand]
    private Task UnlockAsync() => ExecuteAsync(async () =>
    {
        var result = await runner.RunAsync<AuthenticationService, Result>((s, ct) => s.UnlockAsync(Password, ct));
        Password = string.Empty;
        if (result.IsSuccess)
        {
            navigator.Unlock();
            return;
        }

        if (result.Error.Code is var code && (code == DomainErrors.Identity.LockedOut.Code || code == DomainErrors.Identity.UserInactive.Code))
        {
            navigator.ShowLogin(); // the service already logged the user out
            return;
        }

        ShowIfFailed(result);
    });

    [RelayCommand]
    private Task SwitchUserAsync() => ExecuteAsync(async () =>
    {
        await runner.RunAsync<AuthenticationService>((s, ct) => s.LogoutAsync(cancellationToken: ct));
        navigator.ShowLogin();
    });
}
