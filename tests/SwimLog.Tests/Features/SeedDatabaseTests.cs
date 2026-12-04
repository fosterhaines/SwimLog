using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Seed;
using SwimLog.Web.Features.Stats;
using SwimLog.Web.Features.Templates;

namespace SwimLog.Tests.Features;

[Collection(SqlServerCollection.Name)]
public class SeedDatabaseTests(SqlServerFixture fixture)
{
    private async Task<AppDbContext> FreshDatabase()
    {
        var db = fixture.CreateContext("Seed_" + Guid.NewGuid().ToString("N")[..8]);
        await db.Database.MigrateAsync();
        return db;
    }

    [Fact]
    public async Task A_snapshot_fills_an_empty_database_with_the_same_data_and_history()
    {
        await using var source = await FreshDatabase();
        var workout = SampleWorkouts.Full();
        source.Workouts.Add(workout);
        await source.SaveChangesAsync();
        await SaveTemplate.Handle(source, null, "Tuesday", "4 rounds", "Main set\n8x100 @1:30");
        await WeeklyGoal.SaveAsync(source, new WeeklyGoal(WeeklyGoal.GoalKind.Swims, 4));
        var original = await source.Workouts.AsNoTracking().SingleAsync();
        var originalTemplate = await source.Templates.AsNoTracking().SingleAsync();

        // Through the file format, as seed.sh and startup use it.
        var json = SeedDatabase.Serialize(await SeedDatabase.CaptureAsync(source, DateTime.UtcNow));
        await Task.Delay(20);   // so "now" on the target would differ from the original times

        await using var target = await FreshDatabase();
        Assert.Equal(SeedDatabase.Outcome.Seeded, await SeedDatabase.ApplyAsync(target, SeedDatabase.Deserialize(json)));

        target.ChangeTracker.Clear();
        var loaded = await target.Workouts.SingleAsync();
        Assert.Equal(original.Id, loaded.Id);
        Assert.Equal(original.Date, loaded.Date);
        Assert.Equal("Broken 300s", loaded.Title);
        Assert.Equal(4100, loaded.TotalDistance);
        Assert.Equal(original.CreatedUtc, loaded.CreatedUtc);
        Assert.Equal(original.UpdatedUtc, loaded.UpdatedUtc);
        Assert.Equal(WorkoutJson.Serialize(original.Sections), WorkoutJson.Serialize(loaded.Sections));
        Assert.Contains("Broken 300s", loaded.SearchText);

        var template = await target.Templates.SingleAsync();
        Assert.Equal(originalTemplate.Id, template.Id);
        Assert.Equal("Tuesday", template.Name);
        Assert.Equal(originalTemplate.CreatedUtc, template.CreatedUtc);

        Assert.Equal(new WeeklyGoal(WeeklyGoal.GoalKind.Swims, 4), await WeeklyGoal.LoadAsync(target));

        // Ordinary saves stamp times again afterwards.
        loaded.Title = "Edited";
        await target.SaveChangesAsync();
        Assert.True(loaded.UpdatedUtc > original.UpdatedUtc);
    }

    [Fact]
    public async Task A_database_with_any_data_is_left_alone()
    {
        var snapshot = new SeedDatabase.Snapshot(DateTime.UtcNow, Workout.CurrentSchemaVersion, [SampleWorkouts.Full()], [], []);

        await using var db = await FreshDatabase();
        await WeeklyGoal.SaveAsync(db, new WeeklyGoal(WeeklyGoal.GoalKind.Swims, 3));   // only a setting

        Assert.Equal(SeedDatabase.Outcome.NotEmpty, await SeedDatabase.ApplyAsync(db, snapshot));
        Assert.False(await db.Workouts.AnyAsync());
    }

    [Fact]
    public async Task Startup_seeds_from_the_file_once_and_does_nothing_without_one()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, "swimlog-seed.json");
        var options = Options.Create(new SeedOptions { File = path });
        await using var db = await FreshDatabase();

        await SeedDatabase.RunAtStartupAsync(db, options, NullLogger.Instance);   // no file yet
        Assert.False(await db.Workouts.AnyAsync());

        var snapshot = new SeedDatabase.Snapshot(DateTime.UtcNow, Workout.CurrentSchemaVersion, [SampleWorkouts.Full()], [], []);
        await File.WriteAllTextAsync(path, SeedDatabase.Serialize(snapshot));
        await SeedDatabase.RunAtStartupAsync(db, options, NullLogger.Instance);
        await SeedDatabase.RunAtStartupAsync(db, options, NullLogger.Instance);   // second start: already has data
        Assert.Equal(1, await db.Workouts.CountAsync());

        Directory.Delete(dir, recursive: true);
    }

    [Theory]
    [InlineData("not json", "isn't a SwimLog snapshot")]
    [InlineData("""{"schemaVersion": 1, "workouts": []}""", "needs \"workouts\", \"templates\" and \"settings\"")]
    [InlineData("""{"schemaVersion": 99, "workouts": [], "templates": [], "settings": []}""", "newer SwimLog")]
    public void Unreadable_snapshots_say_why(string json, string expected) =>
        Assert.Contains(expected, Assert.Throws<InvalidDataException>(() => SeedDatabase.Deserialize(json)).Message);

    [Fact]
    public async Task A_bad_seed_file_stops_startup_instead_of_starting_empty()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "swimlog-seed.json");
        await File.WriteAllTextAsync(path, "{ broken");
        await using var db = await FreshDatabase();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            SeedDatabase.RunAtStartupAsync(db, Options.Create(new SeedOptions { File = path }), NullLogger.Instance));
        Assert.Contains("Fix or remove the file", ex.Message);
    }
}
