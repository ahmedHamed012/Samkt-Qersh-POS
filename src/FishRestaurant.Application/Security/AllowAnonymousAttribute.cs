namespace FishRestaurant.Application.Security;

/// <summary>
/// Marks an application-service method that legitimately runs without a logged-in user
/// (login, startup checks, first-run bootstrap). Every other public method of a <c>*Service</c>
/// class must call <see cref="IAuthorizationService.Demand(string)"/> first (ADR-008, enforced by tests).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowAnonymousAttribute(string justification) : Attribute
{
    public string Justification { get; } = justification;
}
