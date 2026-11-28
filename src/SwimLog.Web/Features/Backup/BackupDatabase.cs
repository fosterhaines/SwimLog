using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Backup;

public static class BackupDatabase
{
    /// <summary>
    /// Writes a full backup through SQL Server (so the file lands in the server's backup folder),
    /// then deletes all but the newest <see cref="BackupOptions.Keep"/> from this app's view of that folder.
    /// Nothing is deleted if the backup fails.
    /// </summary>
    /// <returns>The new backup's file name.</returns>
    public static async Task<string> Handle(AppDbContext db, BackupOptions options, DateTime now, CancellationToken ct = default)
    {
        var name = BackupFiles.FileName(now);
        var database = db.Database.GetDbConnection().Database;
        var serverPath = $"{options.ServerDirectory.TrimEnd('/')}/{name}";

        // BACKUP accepts variables for the database and path, so both go in as parameters.
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(5));
        await db.Database.ExecuteSqlAsync(
            $"BACKUP DATABASE {database} TO DISK = {serverPath} WITH INIT, COMPRESSION, CHECKSUM",
            ct);

        if (Directory.Exists(options.Directory))
        {
            foreach (var old in BackupFiles.ToDelete(BackupFiles.List(options.Directory), options.Keep))
                File.Delete(Path.Combine(options.Directory, old.Name));
        }

        return name;
    }
}
