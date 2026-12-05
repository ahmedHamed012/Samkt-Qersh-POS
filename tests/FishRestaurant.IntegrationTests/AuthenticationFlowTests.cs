using FishRestaurant.Application.Identity;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Settings;
using FishRestaurant.Application.Stations;
using FishRestaurant.Domain.Common;
using Microsoft.Extensions.DependencyInjection;

namespace FishRestaurant.IntegrationTests;

/// <summary>Phase 1 acceptance through the real application services and SQL Server.</summary>
[Collection(DatabaseCollection.Name)]
public sealed class AuthenticationFlowTests(DatabaseFixture db) : IAsyncLifetime
{
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        _services = db.CreateServices();
        await RunAsync<StationStartupService, object>(async s => (await s.IdentifyAsync(db.Floor1WorkstationId, "TEST-PC1", "0.1.0")).Value);
    }

    [Fact]
    public async Task First_manager_cannot_be_created_twice()
    {
        var second = await RunAsync<BootstrapService, FishRestaurant.Shared.Results.Result<int>>(s =>
            s.CreateFirstManagerAsync(new CreateFirstManagerCommand("intruder", "Intruder", "Intruder#1")));
        second.Error.ShouldBe(DomainErrors.Identity.UsersAlreadyExist);
    }

    [Fact]
    public async Task Manager_logs_in_creates_a_cashier_and_the_cashier_is_locked_out_after_repeated_failures()
    {
        await LoginAsync(DatabaseFixture.OwnerUsername, DatabaseFixture.OwnerPassword);
        var roles = await RunAsync<UserAdministrationService, IReadOnlyList<RoleSummary>>(s => s.ListRolesAsync());
        var cashierRole = roles.Single(r => r.Code == SystemRoles.Cashier);
        var username = "cashier" + Guid.NewGuid().ToString("N")[..6];
        var created = await RunAsync<UserAdministrationService, FishRestaurant.Shared.Results.Result<int>>(s =>
            s.CreateUserAsync(new CreateUserCommand(username, "كاشير الدور الأول", "Cash#123", [cashierRole.Id], MustChangePassword: false)));
        created.IsSuccess.ShouldBeTrue(created.IsFailure ? created.Error.ToString() : null);
        await LogoutAsync();

        var maxAttempts = SettingKeys.Security.MaxFailedLogins.Default;
        for (var i = 1; i < maxAttempts; i++)
        {
            (await TryLoginAsync(username, "wrong")).Error.ShouldBe(DomainErrors.Identity.InvalidCredentials);
        }

        (await TryLoginAsync(username, "wrong")).Error.Code.ShouldBe(DomainErrors.Identity.LockedOut.Code);
        (await TryLoginAsync(username, "Cash#123")).Error.Code.ShouldBe(DomainErrors.Identity.LockedOut.Code, "correct password is refused while locked out");

        var audited = await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action = 'Login.LockedOut' AND UserId = {created.Value}");
        audited.ShouldBe(1);
    }

    [Fact]
    public async Task Cashier_calling_a_manager_service_directly_is_rejected()
    {
        await LoginAsync(DatabaseFixture.OwnerUsername, DatabaseFixture.OwnerPassword);
        var roles = await RunAsync<UserAdministrationService, IReadOnlyList<RoleSummary>>(s => s.ListRolesAsync());
        var username = "cashier" + Guid.NewGuid().ToString("N")[..6];
        await RunAsync<UserAdministrationService, FishRestaurant.Shared.Results.Result<int>>(s =>
            s.CreateUserAsync(new CreateUserCommand(username, "كاشير", "Cash#123", [roles.Single(r => r.Code == SystemRoles.Cashier).Id], false)));
        await LogoutAsync();

        await LoginAsync(username, "Cash#123");
        await Should.ThrowAsync<AuthorizationException>(() => RunAsync<UserAdministrationService, IReadOnlyList<UserSummary>>(s => s.ListUsersAsync()));
        await Should.ThrowAsync<AuthorizationException>(() => RunAsync<SettingsService, FishRestaurant.Shared.Results.Result>(s =>
            s.UpdateRestaurantProfileAsync(new RestaurantProfile("x", "", "", "", "", ""))));
        await LogoutAsync();
    }

    [Fact]
    public async Task Login_records_a_session_and_logout_closes_only_that_session()
    {
        await LoginAsync(DatabaseFixture.OwnerUsername, DatabaseFixture.OwnerPassword);
        var sessionId = _services.GetRequiredService<SessionState>().User!.SessionId;
        (await db.ScalarAsync($"SELECT COUNT(*) FROM dbo.UserSessions WHERE Id = {sessionId} AND LogoutUtc IS NULL")).ShouldBe(1);
        await LogoutAsync();
        (await db.ScalarAsync($"SELECT EndReason FROM dbo.UserSessions WHERE Id = {sessionId}")).ShouldBe((byte)1);
    }

    [Fact]
    public async Task Settings_changes_are_saved_and_audited()
    {
        await LoginAsync(DatabaseFixture.OwnerUsername, DatabaseFixture.OwnerPassword);
        var profile = await RunAsync<SettingsService, RestaurantProfile>(s => s.GetRestaurantProfileAsync());
        var address = "143 شارع الأربعين " + Guid.NewGuid().ToString("N")[..4];
        var result = await RunAsync<SettingsService, FishRestaurant.Shared.Results.Result>(s => s.UpdateRestaurantProfileAsync(profile with { Address = address }));
        result.IsSuccess.ShouldBeTrue();
        (await RunAsync<SettingsService, RestaurantProfile>(s => s.GetRestaurantProfileAsync())).Address.ShouldBe(address);
        (await db.ScalarAsync("SELECT COUNT(*) FROM dbo.AuditLogs WHERE Action = 'Setting.Changed' AND EntityId = 'Restaurant.Address'")).ShouldNotBe(0);
        await LogoutAsync();
    }

    private async Task LoginAsync(string username, string password)
    {
        var result = await TryLoginAsync(username, password);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : null);
    }

    private Task<FishRestaurant.Shared.Results.Result<UserIdentity>> TryLoginAsync(string username, string password) =>
        RunAsync<AuthenticationService, FishRestaurant.Shared.Results.Result<UserIdentity>>(s => s.LoginAsync(username, password));

    private async Task LogoutAsync()
    {
        if (_services.GetRequiredService<SessionState>().User is not null)
        {
            await RunAsync<AuthenticationService, object?>(async s =>
            {
                await s.LogoutAsync();
                return null;
            });
        }
    }

    private async Task<TResult> RunAsync<TService, TResult>(Func<TService, Task<TResult>> action)
        where TService : notnull
    {
        await using var scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    public async ValueTask DisposeAsync()
    {
        await LogoutAsync();
        await _services.DisposeAsync();
    }
}
