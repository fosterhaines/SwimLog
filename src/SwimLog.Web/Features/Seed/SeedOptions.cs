namespace SwimLog.Web.Features.Seed;

/// <summary>Bound from the "Seed" configuration section.</summary>
public sealed class SeedOptions
{
    /// <summary>
    /// A snapshot written by <c>./seed.sh</c> (or downloaded from <c>/export/snapshot</c>). At startup it is
    /// loaded into the database only when the database is completely empty; nothing happens when it doesn't exist.
    /// </summary>
    public string File { get; set; } = "/seed/swimlog-seed.json";
}
