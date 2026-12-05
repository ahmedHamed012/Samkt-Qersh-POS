using FishRestaurant.Application.Security;
using FishRestaurant.Desktop.Resources;
using FishRestaurant.Domain.Stations;

namespace FishRestaurant.Desktop.ViewModels;

/// <summary>Phase 1 placeholder home per station type; the POS screens replace it in Phase 3.</summary>
public sealed class HomeViewModel(ICurrentUser user, ICurrentStation station, IAuthorizationService authorization)
{
    public string Welcome => string.Format(Strings.Culture, Strings.Home_Welcome, user.DisplayName);

    public string Title => authorization.Has(Permissions.Manager.Dashboard) && !authorization.Has(Permissions.Pos.Floor1Sell) && !authorization.Has(Permissions.Pos.Floor2Sell)
        ? Strings.Home_Manager_Title
        : station.StationType == StationType.Floor1RawTakeaway ? Strings.Home_Floor1_Title : Strings.Home_Floor2_Title;

    public string Note => Strings.Home_ComingSoon;
}
