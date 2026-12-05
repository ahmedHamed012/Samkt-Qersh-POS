using FishRestaurant.Application.Abstractions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FishRestaurant.Infrastructure.Security;

/// <summary>
/// PBKDF2 via ASP.NET Core Identity's V3 format (HMAC-SHA512, 100,000 iterations, random salt).
/// Older formats verify as <see cref="PasswordCheck.SuccessRehashNeeded"/> and are upgraded on login.
/// </summary>
internal sealed class PasswordHasher : IPasswordHasher
{
    private static readonly object Subject = new();
    private readonly PasswordHasher<object> _inner = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = 100_000,
    }));

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return _inner.HashPassword(Subject, password);
    }

    public PasswordCheck Verify(string hash, string password) =>
        _inner.VerifyHashedPassword(Subject, hash, password) switch
        {
            PasswordVerificationResult.Success => PasswordCheck.Success,
            PasswordVerificationResult.SuccessRehashNeeded => PasswordCheck.SuccessRehashNeeded,
            _ => PasswordCheck.Failed,
        };
}
