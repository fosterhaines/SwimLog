namespace SwimLog.Web.Features.Backup;

/// <summary>Bound from the "Backup" configuration section.</summary>
public sealed class BackupOptions
{
    /// <summary>
    /// The backup folder as this app sees it. Must be the same host folder that SQL Server
    /// writes to (see <see cref="ServerDirectory"/>). Automatic backups are off when it doesn't exist.
    /// </summary>
    public string Directory { get; set; } = "/backups";

    /// <summary>The same folder as the SQL Server container sees it.</summary>
    public string ServerDirectory { get; set; } = "/var/opt/mssql/backup";

    /// <summary>Take a new backup when the newest one is at least this old.</summary>
    public int IntervalDays { get; set; } = 21;

    public TimeSpan Interval => TimeSpan.FromDays(IntervalDays);

    /// <summary>How many backups to keep; older ones are deleted after a successful backup.</summary>
    public int Keep { get; set; } = 3;
}
