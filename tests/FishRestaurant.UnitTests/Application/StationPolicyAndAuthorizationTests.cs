using FishRestaurant.Application.Security;
using FishRestaurant.Domain.Stations;
using Microsoft.Extensions.Logging.Abstractions;

namespace FishRestaurant.UnitTests.Application;

public sealed class StationPolicyAndAuthorizationTests
{
    [Theory]
    [InlineData(StationType.Floor1RawTakeaway, StationCapability.RawFishSales, true)]
    [InlineData(StationType.Floor1RawTakeaway, StationCapability.TakeawaySales, true)]
    [InlineData(StationType.Floor1RawTakeaway, StationCapability.DeliverySales, true)]
    [InlineData(StationType.Floor1RawTakeaway, StationCapability.DineInSales, false)]
    [InlineData(StationType.Floor2Indoor, StationCapability.DineInSales, true)]
    [InlineData(StationType.Floor2Indoor, StationCapability.RawFishSales, false)]
    [InlineData(StationType.Floor2Indoor, StationCapability.TakeawaySales, false)]
    [InlineData(StationType.Floor2Indoor, StationCapability.DeliverySales, false)]
    public void Floors_are_separate(StationType station, StationCapability capability, bool allowed) =>
        StationPolicy.Allows(station, capability).ShouldBe(allowed);

    [Fact]
    public void Floor2_station_refuses_floor1_use_cases()
    {
        var (state, authorization) = Create();
        state.SetStation(new StationIdentity(2, "Floor 2", StationType.Floor2Indoor, false));
        Should.Throw<AuthorizationException>(() => authorization.DemandCapability(StationCapability.RawFishSales));
        Should.NotThrow(() => authorization.DemandCapability(StationCapability.DineInSales));
    }

    [Fact]
    public void Unknown_station_refuses_every_capability()
    {
        var (_, authorization) = Create();
        Should.Throw<AuthorizationException>(() => authorization.DemandCapability(StationCapability.DineInSales));
    }

    [Fact]
    public void Demand_requires_login_and_the_permission()
    {
        var (state, authorization) = Create();
        Should.Throw<AuthorizationException>(() => authorization.Demand(Permissions.Users.Manage));

        state.SignIn(new UserIdentity(1, "c", "Cashier", 1, new HashSet<string> { Permissions.Pos.Floor1Sell }, false));
        Should.Throw<AuthorizationException>(() => authorization.Demand(Permissions.Users.Manage))
            .Permission.ShouldBe(Permissions.Users.Manage);
        Should.NotThrow(() => authorization.Demand(Permissions.Pos.Floor1Sell));

        state.SignOut();
        authorization.Has(Permissions.Pos.Floor1Sell).ShouldBeFalse();
    }

    [Fact]
    public void Permission_catalog_is_unique_and_described_in_arabic()
    {
        Permissions.All.Select(p => p.Code).ShouldBeUnique();
        Permissions.All.ShouldAllBe(p => p.DescriptionAr != p.Code);
        SystemRoles.All.SelectMany(r => r.DefaultPermissions).ShouldAllBe(c => Permissions.All.Any(p => p.Code == c));
    }

    private static (SessionState State, IAuthorizationService Authorization) Create()
    {
        var state = new SessionState();
        return (state, new AuthorizationService(state, state, NullLogger<AuthorizationService>.Instance));
    }
}
