using System.Globalization;

namespace SwimLog.Web.Features.Backup;

/// <summary>
/// Naming, scheduling and retention rules for backup files. Pure apart from <see cref="List"/>.
/// Files are named SwimLog_yyyyMMdd_HHmmss.bak (local time), the same as backup.sh writes,
/// so manual and automatic backups share one schedule and one retention policy.
/// </summary>
public static class BackupFiles
{
    public sealed record BackupFile(string Name, DateTime Taken);

    private const string Prefix = "SwimLog_";
    private const string Extension = ".bak";
    private const string StampFormat = "yyyyMMdd_HHmmss";

    /// <summary>Written next to a backup once SQL Server has checked it can be restored (RESTORE VERIFYONLY).</summary>
    public static string MarkerName(string backupName) => backupName + ".verified";

    public static bool IsVerified(string directory, BackupFile file) =>
        File.Exists(Path.Combine(directory, MarkerName(file.Name)));

    public static string FileName(DateTime taken) =>
        Prefix + taken.ToString(StampFormat, CultureInfo.InvariantCulture) + Extension;

    /// <summary>Parses a backup file name; null for anything that isn't one.</summary>
    public static BackupFile? Parse(string name)
    {
        if (!name.StartsWith(Prefix, StringComparison.Ordinal) || !name.EndsWith(Extension, StringComparison.Ordinal))
            return null;

        var stamp = name[Prefix.Length..^Extension.Length];
        return DateTime.TryParseExact(stamp, StampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var taken)
            ? new BackupFile(name, taken)
            : null;
    }

    /// <summary>Backups in <paramref name="directory"/>, newest first.</summary>
    public static IReadOnlyList<BackupFile> List(string directory) =>
        System.IO.Directory.EnumerateFiles(directory, Prefix + "*" + Extension)
            .Select(path => Parse(Path.GetFileName(path)))
            .OfType<BackupFile>()
            .OrderByDescending(f => f.Taken)
            .ToList();

    public static DateTime NextDue(BackupFile? newest, TimeSpan interval, DateTime now) =>
        newest is null ? now : newest.Taken + interval;

    public static bool IsDue(BackupFile? newest, TimeSpan interval, DateTime now) =>
        NextDue(newest, interval, now) <= now;

    /// <summary>Everything except the <paramref name="keep"/> newest.</summary>
    public static IEnumerable<BackupFile> ToDelete(IEnumerable<BackupFile> files, int keep) =>
        files.OrderByDescending(f => f.Taken).Skip(Math.Max(keep, 1));
}
