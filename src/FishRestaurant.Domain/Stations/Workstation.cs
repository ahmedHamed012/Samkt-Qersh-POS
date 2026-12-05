using FishRestaurant.Domain.Common;

namespace FishRestaurant.Domain.Stations;

public sealed class Workstation : Entity<int>, IHasRowVersion
{
    private Workstation()
    {
        Name = string.Empty;
        MachineName = string.Empty;
        RowVersion = [];
    }

    public Workstation(string name, StationType stationType, string machineName, bool isPrimary, DateTime createdAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(machineName);
        if (!Enum.IsDefined(stationType))
        {
            throw new ArgumentOutOfRangeException(nameof(stationType));
        }

        Name = name.Trim();
        StationType = stationType;
        MachineName = machineName.Trim();
        IsPrimary = isPrimary;
        IsActive = true;
        CreatedAtUtc = createdAtUtc;
        RowVersion = [];
    }

    public string Name { get; private set; }

    public StationType StationType { get; private set; }

    public string MachineName { get; private set; }

    /// <summary>True for the PC that hosts SQL Server (PC1). At most one (filtered unique index).</summary>
    public bool IsPrimary { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime? AgentHeartbeatUtc { get; private set; }

    public string? AgentVersion { get; private set; }

    public string? AppVersion { get; private set; }

    public DateTime? AppLastSeenUtc { get; private set; }

    public byte[] RowVersion { get; private set; }

    public void ReportApp(string appVersion, DateTime nowUtc)
    {
        AppVersion = appVersion;
        AppLastSeenUtc = nowUtc;
    }

    public void ReportAgentHeartbeat(string agentVersion, DateTime nowUtc)
    {
        AgentVersion = agentVersion;
        AgentHeartbeatUtc = nowUtc;
    }

    public void Rebind(string machineName, StationType stationType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineName);
        MachineName = machineName.Trim();
        StationType = stationType;
        IsActive = true;
    }

    public void Deactivate() => IsActive = false;
}
