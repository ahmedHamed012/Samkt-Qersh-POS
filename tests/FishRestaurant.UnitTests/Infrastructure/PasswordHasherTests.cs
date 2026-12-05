using FishRestaurant.Application.Abstractions;
using FishRestaurant.Infrastructure.Security;

namespace FishRestaurant.UnitTests.Infrastructure;

public sealed class PasswordHasherTests
{
    private readonly PasswordHasher _hasher = new();

    [Fact]
    public void Round_trips_and_salts()
    {
        var first = _hasher.Hash("سمكة#2026");
        var second = _hasher.Hash("سمكة#2026");
        first.ShouldNotBe(second);
        first.ShouldNotContain("سمكة");
        _hasher.Verify(first, "سمكة#2026").ShouldBe(PasswordCheck.Success);
        _hasher.Verify(first, "سمكة#2027").ShouldBe(PasswordCheck.Failed);
    }

    [Fact]
    public void Rejects_empty_passwords() => Should.Throw<ArgumentException>(() => _hasher.Hash(string.Empty));

    [Fact]
    public void Dpapi_round_trips_on_this_machine()
    {
        var protector = new DpapiSecretProtector();
        var secret = protector.Protect("Fp9#secret");
        secret.ShouldNotContain("secret");
        protector.Unprotect(secret).ShouldBe("Fp9#secret");
    }
}
