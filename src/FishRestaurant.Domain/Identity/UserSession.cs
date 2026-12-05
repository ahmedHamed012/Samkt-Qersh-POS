using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Identity;

/// <summary>
/// A login session on one workstation. Ending it never ends attendance or a cash session (BR-SHIFT-01, FR-IAM-06).
/// At most one open session per workstation (filtered unique index).
/// </summary>
public sealed class UserSession : Entity<long>
{
    private UserSession()
    {
    }

    public UserSession(int userId, int workstationId, DateTime loginUtc)
    {
        UserId = userId;
        WorkstationId = workstationId;
        LoginUtc = loginUtc;
    }

    public int UserId { get; private set; }

    public int WorkstationId { get; private set; }

    public DateTime LoginUtc { get; private set; }

    public DateTime? LogoutUtc { get; private set; }

    public SessionEndReason? EndReason { get; private set; }

    public bool IsOpen => LogoutUtc is null;

    public void End(DateTime nowUtc, SessionEndReason reason)
    {
        if (!IsOpen)
        {
            return;
        }

        LogoutUtc = nowUtc;
        EndReason = reason;
    }
}

public enum SessionEndReason : byte
{
    Logout = 1,
    IdleTimeout = 2,

    /// <summary>The app exited without logging out; closed by the next login on the same station.</summary>
    CrashInferred = 3,
    AppExit = 4,
}
