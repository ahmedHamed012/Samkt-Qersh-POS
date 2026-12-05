using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Hosting;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Desktop.ViewModels;

public sealed record UserRow(UserSummary User, string RolesText, string StatusText, string LastLoginText);

public sealed partial class RoleOption(RoleSummary role) : ObservableObject
{
    public RoleSummary Role { get; } = role;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed partial class UsersViewModel : ViewModelBase
{
    private readonly IUseCaseRunner _runner;
    private IReadOnlyList<RoleSummary> _roles = [];

    public UsersViewModel(IUseCaseRunner runner, IAuthorizationService authorization, ILogger<UsersViewModel> logger)
        : base(logger)
    {
        _runner = runner;
        CanManage = authorization.Has(Permissions.Users.Manage);
        CanResetPasswords = authorization.Has(Permissions.Users.ResetPassword);
        _ = LoadAsync();
    }

    public bool CanManage { get; }

    public bool CanResetPasswords { get; }

    public ObservableCollection<UserRow> Users { get; } = [];

    public ObservableCollection<RoleOption> RoleOptions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(IsExisting))]
    public partial UserRow? SelectedUser { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing), nameof(IsExisting))]
    public partial bool IsNew { get; set; }

    public bool IsEditing => IsNew || SelectedUser is not null;

    public bool IsExisting => !IsNew && SelectedUser is not null;

    [ObservableProperty]
    public partial string EditUsername { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditDisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditPassword { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditIsActive { get; set; } = true;

    [ObservableProperty]
    public partial bool EditMustChangePassword { get; set; } = true;

    [ObservableProperty]
    public partial string EditPin { get; set; } = string.Empty;

    partial void OnSelectedUserChanged(UserRow? value)
    {
        if (value is null)
        {
            return;
        }

        IsNew = false;
        EditUsername = value.User.Username;
        EditDisplayName = value.User.DisplayName;
        EditIsActive = value.User.IsActive;
        EditPassword = EditPin = string.Empty;
        SetRoleSelection(value.User.RoleIds);
    }

    [RelayCommand]
    private Task LoadAsync() => ExecuteAsync(async () =>
    {
        _roles = await _runner.RunAsync<UserAdministrationService, IReadOnlyList<RoleSummary>>((s, ct) => s.ListRolesAsync(ct));
        var users = await _runner.RunAsync<UserAdministrationService, IReadOnlyList<UserSummary>>((s, ct) => s.ListUsersAsync(ct));
        var roleNames = _roles.ToDictionary(r => r.Id, r => r.NameAr);
        var selectedId = SelectedUser?.User.Id;
        Users.Clear();
        foreach (var u in users)
        {
            var status = !u.IsActive ? Strings.Users_StatusInactive : u.IsLockedOut ? Strings.Users_StatusLocked : Strings.Users_StatusActive;
            var lastLogin = u.LastLoginUtc is { } at ? at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) : "—";
            Users.Add(new UserRow(u, string.Join("، ", u.RoleIds.Select(id => roleNames.GetValueOrDefault(id, "?"))), status, lastLogin));
        }

        RoleOptions.Clear();
        foreach (var role in _roles)
        {
            RoleOptions.Add(new RoleOption(role));
        }

        SelectedUser = Users.FirstOrDefault(u => u.User.Id == selectedId);
    });

    [RelayCommand]
    private void New()
    {
        SelectedUser = null;
        IsNew = true;
        EditUsername = EditDisplayName = EditPassword = EditPin = string.Empty;
        EditIsActive = true;
        EditMustChangePassword = true;
        SetRoleSelection(_roles.Where(r => r.Code == SystemRoles.Cashier).Select(r => r.Id));
    }

    [RelayCommand]
    private Task SaveAsync() => ExecuteAsync(async () =>
    {
        var roleIds = RoleOptions.Where(o => o.IsSelected).Select(o => o.Role.Id).ToList();
        Result result;
        if (IsNew)
        {
            var created = await _runner.RunAsync<UserAdministrationService, Result<int>>((s, ct) =>
                s.CreateUserAsync(new CreateUserCommand(EditUsername, EditDisplayName, EditPassword, roleIds, EditMustChangePassword), ct));
            result = created;
        }
        else if (SelectedUser is { } selected)
        {
            result = await _runner.RunAsync<UserAdministrationService, Result>((s, ct) =>
                s.UpdateUserAsync(new UpdateUserCommand(selected.User.Id, EditDisplayName, roleIds, EditIsActive), ct));
        }
        else
        {
            return;
        }

        if (ShowIfFailed(result))
        {
            return;
        }

        var username = EditUsername;
        IsNew = false;
        EditPassword = string.Empty;
        IsBusy = false;
        await LoadAsync();
        SelectedUser = Users.FirstOrDefault(u => string.Equals(u.User.Username, username.Trim(), StringComparison.OrdinalIgnoreCase));
        InfoMessage = Strings.Common_Saved;
    });

    [RelayCommand]
    private Task ResetPasswordAsync() => RunOnSelectedAsync(
        (s, id, ct) => s.ResetPasswordAsync(id, EditPassword, EditMustChangePassword, ct),
        Strings.Users_PasswordResetDone);

    [RelayCommand]
    private Task UnlockAsync() => RunOnSelectedAsync((s, id, ct) => s.UnlockUserAsync(id, ct), Strings.Users_UnlockDone);

    [RelayCommand]
    private Task SetPinAsync() => RunOnSelectedAsync((s, id, ct) => s.SetOverridePinAsync(id, EditPin, ct), Strings.Users_PinDone);

    [RelayCommand]
    private Task ClearPinAsync() => RunOnSelectedAsync((s, id, ct) => s.SetOverridePinAsync(id, null, ct), Strings.Users_PinDone);

    private Task RunOnSelectedAsync(Func<UserAdministrationService, int, CancellationToken, Task<Result>> action, string doneMessage) => ExecuteAsync(async () =>
    {
        if (SelectedUser is not { } selected)
        {
            return;
        }

        var result = await _runner.RunAsync<UserAdministrationService, Result>((s, ct) => action(s, selected.User.Id, ct));
        EditPassword = EditPin = string.Empty;
        if (ShowIfFailed(result))
        {
            return;
        }

        IsBusy = false;
        await LoadAsync();
        InfoMessage = doneMessage;
    });

    private void SetRoleSelection(IEnumerable<int> roleIds)
    {
        var selected = roleIds.ToHashSet();
        foreach (var option in RoleOptions)
        {
            option.IsSelected = selected.Contains(option.Role.Id);
        }
    }
}
