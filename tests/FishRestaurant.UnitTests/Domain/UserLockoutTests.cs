using FishRestaurant.Domain.Identity;

namespace FishRestaurant.UnitTests.Domain;

public sealed class UserLockoutTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc);
    private static readonly LockoutPolicy Policy = new(3, TimeSpan.FromMinutes(15));

    private static User NewUser() => new("Ahmed ", "أحمد", "hash", Now, null);

    [Fact]
    public void Username_is_normalised() => NewUser().Username.ShouldBe("ahmed");

    [Fact]
    public void Locks_out_on_the_configured_attempt()
    {
        var user = NewUser();
        user.RegisterFailedLogin(Now, Policy).ShouldBeFalse();
        user.RegisterFailedLogin(Now, Policy).ShouldBeFalse();
        user.RegisterFailedLogin(Now, Policy).ShouldBeTrue();
        user.IsLockedOut(Now.AddMinutes(14)).ShouldBeTrue();
        user.IsLockedOut(Now.AddMinutes(15)).ShouldBeFalse();
    }

    [Fact]
    public void Counter_restarts_after_an_expired_lockout()
    {
        var user = NewUser();
        for (var i = 0; i < 3; i++)
        {
            user.RegisterFailedLogin(Now, Policy);
        }

        var later = Now.AddHours(1);
        user.RegisterFailedLogin(later, Policy).ShouldBeFalse();
        user.FailedLoginCount.ShouldBe(1);
        user.IsLockedOut(later).ShouldBeFalse();
    }

    [Fact]
    public void Successful_login_resets_the_counter()
    {
        var user = NewUser();
        user.RegisterFailedLogin(Now, Policy);
        user.RegisterSuccessfulLogin(Now);
        user.FailedLoginCount.ShouldBe(0);
        user.LastLoginUtc.ShouldBe(Now);
    }

    [Fact]
    public void Roles_are_replaced_not_appended()
    {
        var user = NewUser();
        user.SetRoles([1, 2], Now, null);
        user.SetRoles([2, 3], Now, null);
        user.Roles.Select(r => r.RoleId).Order().ShouldBe([2, 3]);
    }

    [Fact]
    public void Ending_a_session_twice_keeps_the_first_end()
    {
        var session = new UserSession(1, 1, Now);
        session.End(Now.AddHours(1), SessionEndReason.Logout);
        session.End(Now.AddHours(2), SessionEndReason.CrashInferred);
        session.LogoutUtc.ShouldBe(Now.AddHours(1));
        session.EndReason.ShouldBe(SessionEndReason.Logout);
    }
}
