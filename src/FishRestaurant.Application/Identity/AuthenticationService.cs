using FishRestaurant.Application.Abstractions;
using FishRestaurant.Application.Auditing;
using FishRestaurant.Application.Security;
using FishRestaurant.Application.Settings;
using FishRestaurant.Domain.Common;
using FishRestaurant.Domain.Identity;
using FishRestaurant.Shared.Results;
using Microsoft.Extensions.Logging;

namespace FishRestaurant.Application.Identity;

/// <summary>Login, logout, screen unlock and own-password change (FR-IAM-01, -06, -07).</summary>
public sealed class AuthenticationService(
    IAuthorizationService authorization,
    IUserRepository users,
    IUserSessionRepository sessions,
    IPasswordHasher hasher,
    ISettingsReader settings,
    IAuditTrail audit,
    IUnitOfWork unitOfWork,
    IClock clock,
    SessionState state,
    ILogger<AuthenticationService> logger)
{
    // Verified against when the username does not exist, so both paths cost about the same time.
    private static string? s_dummyHash;

    [AllowAnonymous("Login is how a user becomes authenticated.")]
    public async Task<Result<UserIdentity>> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        if (state.Station is not { } station)
        {
            return DomainErrors.Stations.NotRegistered;
        }

        var now = clock.UtcNow;
        var normalized = User.NormalizeUsername(username ?? string.Empty);
        var user = normalized.Length == 0 ? null : await users.GetByUsernameAsync(normalized, cancellationToken);
        if (user is null)
        {
            _ = SafeVerify(s_dummyHash ??= hasher.Hash(Guid.NewGuid().ToString()), password);
            audit.Record(AuditActions.LoginFailed, nameof(User), null, newValues: new { Username = normalized, Reason = "UnknownUser" });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Login failed for unknown username {Username}", normalized);
            return DomainErrors.Identity.InvalidCredentials;
        }

        if (user.IsLockedOut(now))
        {
            logger.LogInformation("Login refused for locked-out user {UserId}", user.Id);
            return DomainErrors.Identity.LockedOut.With("until", user.LockoutEndUtc);
        }

        var check = SafeVerify(user.PasswordHash, password);
        if (check == PasswordCheck.Failed)
        {
            var policy = await GetLockoutPolicyAsync(cancellationToken);
            var lockedNow = user.RegisterFailedLogin(now, policy);
            audit.Record(lockedNow ? AuditActions.LoginLockedOut : AuditActions.LoginFailed, nameof(User), user.Id, newValues: new { user.FailedLoginCount }, actingUserId: user.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return lockedNow
                ? DomainErrors.Identity.LockedOut.With("until", user.LockoutEndUtc)
                : DomainErrors.Identity.InvalidCredentials;
        }

        if (!user.IsActive)
        {
            audit.Record(AuditActions.LoginRejectedInactive, nameof(User), user.Id, actingUserId: user.Id);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return DomainErrors.Identity.UserInactive;
        }

        if (check == PasswordCheck.SuccessRehashNeeded)
        {
            user.UpgradePasswordHash(hasher.Hash(password));
        }

        user.RegisterSuccessfulLogin(now);

        // One open login per station: a previous session that was never closed means the app crashed or was killed.
        var stale = await sessions.GetOpenForWorkstationAsync(station.WorkstationId, cancellationToken);
        stale?.End(now, SessionEndReason.CrashInferred);

        var session = new UserSession(user.Id, station.WorkstationId, now);
        sessions.Add(session);
        audit.Record(AuditActions.LoginSucceeded, nameof(User), user.Id, actingUserId: user.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var permissions = await users.GetPermissionCodesAsync(user.Id, cancellationToken);
        var identity = new UserIdentity(user.Id, user.Username, user.DisplayName, session.Id, permissions, user.MustChangePassword);
        state.SignIn(identity);
        logger.LogInformation("User {UserId} logged in on station {Station}, session {SessionId}", user.Id, station.Name, session.Id);
        return identity;
    }

    /// <summary>Ends only the login session. Attendance and cash sessions are untouched (FR-IAM-06).</summary>
    public async Task LogoutAsync(SessionEndReason reason = SessionEndReason.Logout, CancellationToken cancellationToken = default)
    {
        authorization.DemandAuthenticated();
        var identity = state.User!;
        try
        {
            var session = await sessions.GetByIdAsync(identity.SessionId, cancellationToken);
            session?.End(clock.UtcNow, reason);
            audit.Record(AuditActions.Logout, nameof(User), identity.UserId, newValues: new { Reason = reason.ToString() });
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            // Even if the database is unreachable the user is signed out locally; the next login closes the session row.
            state.SignOut();
            logger.LogInformation("User {UserId} logged out ({Reason})", identity.UserId, reason);
        }
    }

    /// <summary>Unlocks the idle lock screen with the current user's password. Failures count towards lockout.</summary>
    public async Task<Result> UnlockAsync(string password, CancellationToken cancellationToken = default)
    {
        authorization.DemandAuthenticated();
        var identity = state.User!;
        var user = await users.GetByIdAsync(identity.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            await LogoutAsync(SessionEndReason.Logout, cancellationToken);
            return DomainErrors.Identity.UserInactive;
        }

        var now = clock.UtcNow;
        if (SafeVerify(user.PasswordHash, password) == PasswordCheck.Failed)
        {
            var lockedNow = user.RegisterFailedLogin(now, await GetLockoutPolicyAsync(cancellationToken));
            audit.Record(AuditActions.UnlockFailed, nameof(User), user.Id, newValues: new { user.FailedLoginCount });
            await unitOfWork.SaveChangesAsync(cancellationToken);
            if (lockedNow)
            {
                await LogoutAsync(SessionEndReason.Logout, cancellationToken);
                return DomainErrors.Identity.LockedOut.With("until", user.LockoutEndUtc);
            }

            return DomainErrors.Identity.InvalidCredentials;
        }

        user.RegisterSuccessfulLogin(now);
        audit.Record(AuditActions.UnlockSucceeded, nameof(User), user.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result> ChangeOwnPasswordAsync(string currentPassword, string newPassword, CancellationToken cancellationToken = default)
    {
        authorization.DemandAuthenticated();
        var identity = state.User!;
        if (newPassword is not { Length: >= IdentityRules.PasswordMinLength and <= IdentityRules.PasswordMaxLength } || string.IsNullOrWhiteSpace(newPassword))
        {
            return new Error("VAL-PASSWORD");
        }

        var user = await users.GetByIdAsync(identity.UserId, cancellationToken);
        if (user is null)
        {
            return DomainErrors.Identity.UserNotFound;
        }

        if (SafeVerify(user.PasswordHash, currentPassword) == PasswordCheck.Failed)
        {
            return DomainErrors.Identity.WrongCurrentPassword;
        }

        user.ChangePasswordHash(hasher.Hash(newPassword), mustChangeOnNextLogin: false, clock.UtcNow, user.Id);
        audit.Record(AuditActions.PasswordChanged, nameof(User), user.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        state.SignIn(identity with { MustChangePassword = false });
        return Result.Success();
    }

    private async Task<LockoutPolicy> GetLockoutPolicyAsync(CancellationToken cancellationToken) =>
        new(
            await settings.GetAsync(SettingKeys.Security.MaxFailedLogins, cancellationToken),
            TimeSpan.FromMinutes(await settings.GetAsync(SettingKeys.Security.LockoutMinutes, cancellationToken)));

    private PasswordCheck SafeVerify(string hash, string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return PasswordCheck.Failed;
        }

        try
        {
            return hasher.Verify(hash, password);
        }
        catch (FormatException)
        {
            return PasswordCheck.Failed;
        }
    }
}
