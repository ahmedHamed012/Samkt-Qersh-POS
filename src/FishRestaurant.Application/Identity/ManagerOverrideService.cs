using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Settings;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Shared.Results;

namespace FishRestaurant.Application.Identity;

/// <summary>
/// FR-IAM-05: a manager approves a cashier's action on the spot with their password or override PIN.
/// The returned approver id is recorded by the calling use case (e.g. <c>AuthorizedByUserId</c>).
/// </summary>
public sealed class ManagerOverrideService(
    IAuthorizationService authorization,
    IUserRepository users,
    IPasswordHasher hasher,
    ISettingsReader settings,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock)
{
    public async Task<Result<OverrideApproval>> VerifyAsync(
        string approverUsername,
        string passwordOrPin,
        string requiredPermission,
        CancellationToken cancellationToken = default)
    {
        authorization.DemandAuthenticated();
        var now = clock.UtcNow;
        var approver = await users.GetByUsernameAsync(User.NormalizeUsername(approverUsername ?? string.Empty), cancellationToken);
        if (approver is null || !approver.IsActive)
        {
            audit.Record(AuditActions.OverrideDenied, nameof(User), approver?.Id, newValues: new { Username = approverUsername, requiredPermission, Reason = "UnknownOrInactive" });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return DomainErrors.Identity.InvalidCredentials;
        }

        if (approver.IsLockedOut(now))
        {
            return DomainErrors.Identity.LockedOut.With("until", approver.LockoutEndUtc);
        }

        var ok = Matches(approver.PasswordHash, passwordOrPin)
                 || (approver.OverridePinHash is { } pinHash && Matches(pinHash, passwordOrPin));
        if (!ok)
        {
            var policy = new LockoutPolicy(
                await settings.GetAsync(SettingKeys.Security.MaxFailedLogins, cancellationToken),
                TimeSpan.FromMinutes(await settings.GetAsync(SettingKeys.Security.LockoutMinutes, cancellationToken)));
            approver.RegisterFailedLogin(now, policy);
            audit.Record(AuditActions.OverrideDenied, nameof(User), approver.Id, newValues: new { requiredPermission, Reason = "WrongSecret" });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return DomainErrors.Identity.InvalidCredentials;
        }

        var granted = await users.GetPermissionCodesAsync(approver.Id, cancellationToken);
        if (!granted.Contains(Permissions.Manager.Override) || !granted.Contains(requiredPermission))
        {
            audit.Record(AuditActions.OverrideDenied, nameof(User), approver.Id, newValues: new { requiredPermission, Reason = "NotPermitted" });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return DomainErrors.Identity.OverrideNotPermitted;
        }

        audit.Record(AuditActions.OverrideGranted, nameof(User), approver.Id, newValues: new { requiredPermission }, authorizedByUserId: approver.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new OverrideApproval(approver.Id, approver.DisplayName);
    }

    private bool Matches(string hash, string? secret)
    {
        if (string.IsNullOrEmpty(secret))
        {
            return false;
        }

        try
        {
            return hasher.Verify(hash, secret) != PasswordCheck.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
