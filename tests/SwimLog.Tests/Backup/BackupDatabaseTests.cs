using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Backup;
using SwimLog.Web.Features.Export;

namespace SwimLog.Tests.Backup;

[Collection(SqlServerCollection.Name)]
public class BackupDatabaseTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Backup_restores_with_the_same_workouts()
    {
        var workout = SampleWorkouts.Full();
        await using (var db = fixture.CreateContext("BackupSource"))
        {
            await db.Database.MigrateAsync();
            db.Workouts.Add(workout);
            await db.SaveChangesAsync();
        }

        var localDir = Directory.CreateTempSubdirectory().FullName;   // the container's files aren't visible here; nothing to prune
        var options = new BackupOptions { Directory = localDir, ServerDirectory = "/var/opt/mssql/data" };
        string name;
        await using (var db = fixture.CreateContext("BackupSource"))
        {
            name = await BackupDatabase.Handle(db, options, new DateTime(2026, 11, 28, 9, 30, 0));
        }
        Assert.Equal("SwimLog_20261128_093000.bak", name);
        Assert.True(File.Exists(Path.Combine(localDir, "SwimLog_20261128_093000.bak.verified")));   // passed RESTORE VERIFYONLY

        await using (var master = fixture.CreateContext("master"))
        {
            var disk = $"/var/opt/mssql/data/{name}";
            await master.Database.ExecuteSqlAsync($"""
                RESTORE DATABASE BackupRestored FROM DISK = {disk} WITH REPLACE, CHECKSUM,
                    MOVE 'BackupSource' TO '/var/opt/mssql/data/BackupRestored.mdf',
                    MOVE 'BackupSource_log' TO '/var/opt/mssql/data/BackupRestored_log.ldf'
                """);
        }

        await using (var restored = fixture.CreateContext("BackupRestored"))
        {
            var loaded = await restored.Workouts.SingleAsync();
            Assert.Equal(workout.Id, loaded.Id);
            Assert.Equal(4100, loaded.TotalDistance);
            Assert.Equal(WorkoutJson.Serialize(workout.Sections), WorkoutJson.Serialize(loaded.Sections));
        }

        Directory.Delete(localDir, recursive: true);
    }

    [Fact]
    public async Task A_missing_or_damaged_backup_fails_verification_and_gets_no_marker()
    {
        var localDir = Directory.CreateTempSubdirectory().FullName;
        var options = new BackupOptions { Directory = localDir, ServerDirectory = "/var/opt/mssql/data" };
        try
        {
            await using var db = fixture.CreateContext();
            Assert.False(await BackupDatabase.VerifyAsync(db, options, "SwimLog_20990101_000000.bak"));

            // Not a backup at all: one of the database's own data files.
            Assert.False(await BackupDatabase.VerifyAsync(db, options, "master.mdf"));
            Assert.Empty(Directory.EnumerateFiles(localDir));
        }
        finally
        {
            Directory.Delete(localDir, recursive: true);
        }
    }

    [Fact]
    public async Task Export_contains_every_workout_with_its_full_set_tree()
    {
        var first = SampleWorkouts.Full();
        var second = SampleWorkouts.Full();
        second.Date = first.Date.AddDays(1);
        await using (var db = fixture.CreateContext("ExportSource"))
        {
            await db.Database.MigrateAsync();
            db.Workouts.AddRange(second, first);
            await db.SaveChangesAsync();
        }

        await using var read = fixture.CreateContext("ExportSource");
        var envelope = await ExportWorkouts.Handle(read, new DateTime(2026, 11, 28, 16, 0, 0, DateTimeKind.Utc));
        var json = JsonDocument.Parse(ExportWorkouts.Serialize(envelope)).RootElement;

        Assert.Equal(Workout.CurrentSchemaVersion, json.GetProperty("schemaVersion").GetInt32());
        var workouts = json.GetProperty("workouts").EnumerateArray().ToList();
        Assert.Equal([first.Id, second.Id], workouts.Select(w => w.GetProperty("id").GetGuid()));   // oldest first
        Assert.Equal(4100, workouts[0].GetProperty("totalDistance").GetInt32());

        // The sections in the export read back with the same deserializer the database uses.
        var sections = WorkoutJson.Deserialize(workouts[0].GetProperty("sections").GetRawText());
        Assert.Equal(WorkoutJson.Serialize(first.Sections), WorkoutJson.Serialize(sections));
    }
}
