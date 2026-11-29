using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Backup;

public static class BackupDatabase
{
    /// <summary>
    /// Writes a full backup through SQL Server (so the file lands in the server's backup folder), checks
    /// that it can be restored, then deletes all but the newest <see cref="BackupOptions.Keep"/> from this
    /// app's view of that folder. A backup that fails the check is removed and nothing else is deleted.
    /// </summary>
    /// <returns>The new backup's file name.</returns>
    public static async Task<string> Handle(AppDbContext db, BackupOptions options, DateTime now, CancellationToken ct = default)
    {
        var name = BackupFiles.FileName(now);
        var database = db.Database.GetDbConnection().Database;
        var serverPath = ServerPath(options, name);

        // BACKUP accepts variables for the database and path, so both go in as parameters.
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        await db.Database.ExecuteSqlAsync(
            $"BACKUP DATABASE {database} TO DISK = {serverPath} WITH INIT, COMPRESSION, CHECKSUM",
            ct);

        if (!await VerifyAsync(db, options, name, ct))
        {
            TryDelete(Path.Combine(options.Directory, name));
            throw new InvalidOperationException($"Backup {name} was written but failed RESTORE VERIFYONLY; it was removed.");
        }

        if (Directory.Exists(options.Directory))
        {
            foreach (var old in BackupFiles.ToDelete(BackupFiles.List(options.Directory), options.Keep))
            {
                TryDelete(Path.Combine(options.Directory, old.Name));
                TryDelete(Path.Combine(options.Directory, BackupFiles.MarkerName(old.Name)));
            }
        }

        return name;
    }

    /// <summary>
    /// Asks SQL Server whether the backup file is complete and readable (checksums included) without
    /// restoring it, and records a pass as a marker file. False when the check fails.
    /// </summary>
    public static async Task<bool> VerifyAsync(AppDbContext db, BackupOptions options, string name, CancellationToken ct = default)
    {
        var serverPath = ServerPath(options, name);
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        try
        {
            await db.Database.ExecuteSqlAsync($"RESTORE VERIFYONLY FROM DISK = {serverPath} WITH CHECKSUM", ct);
        }
        catch (Microsoft.Data.SqlClient.SqlException)
        {
            return false;
        }

        if (Directory.Exists(options.Directory))
            await File.WriteAllTextAsync(Path.Combine(options.Directory, BackupFiles.MarkerName(name)), $"verified {DateTime.Now:O}\n", ct);
        return true;
    }

    private static string ServerPath(BackupOptions options, string name) => $"{options.ServerDirectory.TrimEnd('/')}/{name}";

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
