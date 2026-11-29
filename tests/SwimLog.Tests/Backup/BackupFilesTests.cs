using SwimLog.Web.Features.Backup;
using static SwimLog.Web.Features.Backup.BackupFiles;

namespace SwimLog.Tests.Backup;

public class BackupFilesTests
{
    private static readonly TimeSpan ThreeWeeks = TimeSpan.FromDays(21);

    [Fact]
    public void File_name_round_trips_and_matches_backup_sh()
    {
        var taken = new DateTime(2026, 11, 27, 17, 36, 29);

        Assert.Equal("SwimLog_20261127_173629.bak", FileName(taken));
        Assert.Equal(new BackupFile("SwimLog_20261127_173629.bak", taken), Parse(FileName(taken)));
    }

    [Theory]
    [InlineData(".gitkeep")]
    [InlineData("SwimLog_20261127_173629.bak.tmp")]
    [InlineData("SwimLog_2026-11-27.bak")]
    [InlineData("Other_20261127_173629.bak")]
    [InlineData("SwimLog_20261399_999999.bak")]
    public void Other_files_are_not_backups(string name) => Assert.Null(Parse(name));

    [Fact]
    public void List_returns_only_backups_newest_first()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            foreach (var name in new[] { "SwimLog_20261001_120000.bak", "SwimLog_20261127_173629.bak", ".gitkeep", "notes.txt" })
                File.WriteAllText(Path.Combine(dir, name), "");

            Assert.Equal(
                ["SwimLog_20261127_173629.bak", "SwimLog_20261001_120000.bak"],
                List(dir).Select(f => f.Name));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Verified_backups_have_a_marker_beside_them()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var file = new BackupFile("SwimLog_20261127_173629.bak", new DateTime(2026, 11, 27));
            File.WriteAllText(Path.Combine(dir, file.Name), "");
            Assert.False(IsVerified(dir, file));

            File.WriteAllText(Path.Combine(dir, MarkerName(file.Name)), "verified");
            Assert.True(IsVerified(dir, file));
            Assert.Equal([file.Name], List(dir).Select(f => f.Name));   // the marker isn't mistaken for a backup
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Due_immediately_when_there_is_no_backup()
    {
        var now = new DateTime(2026, 11, 28, 9, 0, 0);
        Assert.True(IsDue(null, ThreeWeeks, now));
    }

    [Fact]
    public void Due_once_the_newest_backup_is_three_weeks_old()
    {
        var newest = new BackupFile("x", new DateTime(2026, 11, 1, 9, 0, 0));

        Assert.False(IsDue(newest, ThreeWeeks, new DateTime(2026, 11, 22, 8, 59, 59)));
        Assert.True(IsDue(newest, ThreeWeeks, new DateTime(2026, 11, 22, 9, 0, 0)));
        Assert.Equal(new DateTime(2026, 11, 22, 9, 0, 0), NextDue(newest, ThreeWeeks, DateTime.MinValue));
    }

    [Fact]
    public void Retention_keeps_the_three_newest()
    {
        var files = Enumerable.Range(1, 5)
            .Select(day => new BackupFile($"d{day}", new DateTime(2026, 11, day)))
            .Reverse();   // order on input doesn't matter

        Assert.Equal(["d2", "d1"], ToDelete(files, keep: 3).Select(f => f.Name));
    }

    [Fact]
    public void Retention_never_deletes_the_only_backup()
    {
        var files = new[] { new BackupFile("only", new DateTime(2026, 11, 1)) };
        Assert.Empty(ToDelete(files, keep: 0));
    }
}
