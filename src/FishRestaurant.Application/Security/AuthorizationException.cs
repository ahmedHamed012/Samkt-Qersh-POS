namespace FishRestaurant.Application.Security;

/// <summary>
/// Thrown when a use case is called without the required permission or from the wrong station.
/// The UI never offers such calls, so this is treated as a security violation, not a validation error.
/// </summary>
public sealed class AuthorizationException : Exception
{
    public AuthorizationException()
    {
    }

    public AuthorizationException(string message)
        : base(message)
    {
    }

    public AuthorizationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public string? Permission { get; init; }

    public const string ErrorCode = "SEC-001";
}
