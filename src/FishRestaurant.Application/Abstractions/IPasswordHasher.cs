namespace FishRestaurant.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    PasswordCheck Verify(string hash, string password);
}

public enum PasswordCheck
{
    Failed,
    Success,

    /// <summary>Correct, but the stored hash uses older parameters and should be replaced.</summary>
    SuccessRehashNeeded,
}
