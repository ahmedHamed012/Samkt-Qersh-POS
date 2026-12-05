using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Identity;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public sealed partial class ChangePasswordViewModel(IUseCaseRunner runner, IAppNavigator navigator, ILogger<ChangePasswordViewModel> logger)
    : ViewModelBase(logger)
{
    /// <summary>True right after login when the account must change its password before using the app.</summary>
    [ObservableProperty]
    public partial bool IsForced { get; set; }

    [ObservableProperty]
    public partial string CurrentPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ConfirmPassword { get; set; } = string.Empty;

    [RelayCommand]
    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        if (NewPassword != ConfirmPassword)
        {
            ErrorMessage = Strings.ChangePassword_Mismatch;
            return;
        }

        var result = await runner.RunAsync<AuthenticationService, Result>((s, ct) => s.ChangeOwnPasswordAsync(CurrentPassword, NewPassword, ct));
        CurrentPassword = NewPassword = ConfirmPassword = string.Empty;
        if (ShowIfFailed(result))
        {
            return;
        }

        InfoMessage = Strings.ChangePassword_Done;
        if (IsForced)
        {
            navigator.ShowShell();
        }
    });
}
