using FishRestaurant.Domain.Stations;

namespace FishRestaurant.Application.Security;

/// <summary>The logged-in user of this process (one user per desktop process).</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    int UserId { get; }

    string Username { get; }

    string DisplayName { get; }

    long SessionId { get; }

    IReadOnlySet<string> Permissions { get; }

    bool MustChangePassword { get; }
}

/// <summary>The workstation this process runs on, from <c>station.json</c> + the <c>Workstations</c> row.</summary>
public interface ICurrentStation
{
    bool IsKnown { get; }

    int WorkstationId { get; }

    string Name { get; }

    StationType StationType { get; }

    bool IsPrimary { get; }
}

public sealed record UserIdentity(
    int UserId,
    string Username,
    string DisplayName,
    long SessionId,
    IReadOnlySet<string> Permissions,
    bool MustChangePassword);

public sealed record StationIdentity(int WorkstationId, string Name, StationType StationType, bool IsPrimary);

/// <summary>Mutable process-wide holder behind <see cref="ICurrentUser"/> and <see cref="ICurrentStation"/>.</summary>
public sealed class SessionState : ICurrentUser, ICurrentStation
{
    private readonly Lock _gate = new();
    private UserIdentity? _user;
    private StationIdentity? _station;

    public event EventHandler? Changed;

    public UserIdentity? User
    {
        get
        {
            lock (_gate)
            {
                return _user;
            }
        }
    }

    public StationIdentity? Station
    {
        get
        {
            lock (_gate)
            {
                return _station;
            }
        }
    }

    bool ICurrentUser.IsAuthenticated => User is not null;

    int ICurrentUser.UserId => User?.UserId ?? throw NotAuthenticated();

    string ICurrentUser.Username => User?.Username ?? throw NotAuthenticated();

    string ICurrentUser.DisplayName => User?.DisplayName ?? throw NotAuthenticated();

    long ICurrentUser.SessionId => User?.SessionId ?? throw NotAuthenticated();

    IReadOnlySet<string> ICurrentUser.Permissions => User?.Permissions ?? new HashSet<string>();

    bool ICurrentUser.MustChangePassword => User?.MustChangePassword ?? false;

    bool ICurrentStation.IsKnown => Station is not null;

    int ICurrentStation.WorkstationId => Station?.WorkstationId ?? throw StationUnknown();

    string ICurrentStation.Name => Station?.Name ?? throw StationUnknown();

    StationType ICurrentStation.StationType => Station?.StationType ?? throw StationUnknown();

    bool ICurrentStation.IsPrimary => Station?.IsPrimary ?? false;

    public void SignIn(UserIdentity user)
    {
        lock (_gate)
        {
            _user = user;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SignOut()
    {
        lock (_gate)
        {
            _user = null;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetStation(StationIdentity station)
    {
        lock (_gate)
        {
            _station = station;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static AuthorizationException NotAuthenticated() => new("No user is logged in.");

    private static InvalidOperationException StationUnknown() => new("The workstation has not been identified yet.");
}
