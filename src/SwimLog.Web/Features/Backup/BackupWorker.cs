using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Backup;

/// <summary>
/// Checks once a day whether the newest backup is older than <see cref="BackupOptions.IntervalDays"/>
/// and takes one if so. Checking the file age (rather than a fixed date) means a backup missed
/// while the Mac was off simply happens on the next check.
/// </summary>
public sealed class BackupWorker(
    IDbContextFactory<AppDbContext> dbFactory,
    IOptions<BackupOptions> options,
    ILogger<BackupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        if (!Directory.Exists(o.Directory))
        {
            logger.LogWarning("Backup folder {Directory} not found; automatic backups are off.", o.Directory);
            return;
        }

        try
        {
            await Task.Delay(StartupDelay, stoppingToken);
            using var timer = new PeriodicTimer(CheckEvery);
            do
            {
                await RunIfDueAsync(o, stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private async Task RunIfDueAsync(BackupOptions o, CancellationToken ct)
    {
        try
        {
            var newest = BackupFiles.List(o.Directory).FirstOrDefault();
            if (!BackupFiles.IsDue(newest, TimeSpan.FromDays(o.IntervalDays), DateTime.Now))
                return;

            await using var db = await dbFactory.CreateDbContextAsync(ct);
            var name = await BackupDatabase.Handle(db, o, DateTime.Now, ct);
            logger.LogInformation("Backup written to {Name}.", name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Try again at the next daily check rather than taking the app down.
            logger.LogError(ex, "Automatic backup failed.");
        }
    }
}
