namespace FishRestaurant.Domain.Identity;

/// <summary>Failed-login lockout rule (FR-IAM-01). Values come from settings (<c>Security.*</c>).</summary>
public sealed record LockoutPolicy(int MaxFailedAttempts, TimeSpan LockoutDuration)
{
    public static readonly LockoutPolicy Default = new(5, TimeSpan.FromMinutes(15));
}
