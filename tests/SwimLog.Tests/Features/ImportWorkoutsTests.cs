using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Export;
using SwimLog.Web.Features.Import;
using SwimLog.Web.Features.Workouts.Shared;
using static SwimLog.Web.Features.Import.ImportWorkouts;

namespace SwimLog.Tests.Features;

public class ImportTextTests
{
    private const string TwoWorkouts = """
        # Transcribed from the weekday spreadsheet

        === 2026-09-16 · SCY · Challenge 50s ===
        > challenge was :50
        Warm-up
        3x{3x50 kick build; 150 build}

        Main set
        2x{50 @:50; 2x50 @:55; 3x50 @1:00; 4x50 @1:05; 5x50 @1:10}

        === 2026-08-14 · LCM ===
        Main set
        25 fast; 50 recovery
        """;

    [Fact]
    public void Text_blocks_become_workouts_with_date_course_title_and_notes()
    {
        var preview = ParseText(TwoWorkouts);

        Assert.Null(preview.FileProblem);
        Assert.Equal(2, preview.NewCount);

        var first = preview.Items[0].Workout!;
        Assert.Equal(new DateOnly(2026, 9, 16), first.Date);
        Assert.Equal(PoolCourse.SCY, first.Course);
        Assert.Equal("Challenge 50s", first.Title);
        Assert.Equal("challenge was :50", first.Notes);
        Assert.Equal(2400, first.CalculateTotalDistance());
        Assert.Equal(3, preview.Items[0].Line);

        var second = preview.Items[1].Workout!;
        Assert.Equal(PoolCourse.LCM, second.Course);
        Assert.Null(second.Title);
        Assert.Equal([Effort.Race, Effort.Easy], second.Sections[0].Items.Cast<SwimItem>().Select(s => s.Effort));   // "fast", "recovery"
    }

    [Fact]
    public void Problems_point_at_the_line_in_the_file()
    {
        var preview = ParseText("""
            === 2026-13-01 ===
            Main set
            10x100

            === 2026-08-21 ===
            Main set
            10x100 @@

            === 2026-08-22 ===
            Warm-up
            400 easy
            """);

        Assert.Equal(0, preview.NewCount);
        Assert.Contains("Line 1:", preview.Items[0].Problems.Single());
        Assert.StartsWith("Line 7:", preview.Items[1].Problems.First());
        Assert.Contains("exactly one main set", preview.Items[2].Problems.Single());
        Assert.All(preview.Items, i => Assert.Equal(Status.Invalid, i.Status));
    }

    [Theory]
    [InlineData("Main set\n10x100", "No workouts found")]
    [InlineData("hello\n=== 2026-08-21 ===\nMain set\n100", "Line 1: text before")]
    public void Files_that_are_not_workouts_say_why(string content, string expected) =>
        Assert.StartsWith(expected, ParseText(content).FileProblem);

    [Fact]
    public void Json_from_a_newer_version_is_refused()
    {
        var json = ExportWorkouts.Serialize(new ExportWorkouts.Envelope(DateTime.UtcNow, Workout.CurrentSchemaVersion + 1, []));
        Assert.Contains("newer SwimLog", ParseJson(json).FileProblem);
        Assert.Contains("isn't a SwimLog export", ParseJson("{ not json").FileProblem);
        Assert.Contains("no \"workouts\" list", ParseJson("""{ "exportedUtc": "2026-11-28T00:00:00Z" }""").FileProblem);
    }
}

[Collection(SqlServerCollection.Name)]
public class ImportWorkoutsTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private readonly string _source = "ImportA_" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _target = "ImportB_" + Guid.NewGuid().ToString("N")[..8];

    public async Task InitializeAsync()
    {
        foreach (var name in new[] { _source, _target })
        {
            await using var db = fixture.CreateContext(name);
            await db.Database.MigrateAsync();
        }
    }

    public async Task DisposeAsync()
    {
        foreach (var name in new[] { _source, _target })
        {
            await using var db = fixture.CreateContext(name);
            await db.Database.EnsureDeletedAsync();
        }
    }

    private const string Text = """
        === 2026-08-21 ===
        Main set
        5x{100 fast; 100 recovery}

        === 2026-08-21 ===
        Main set
        5x{100 fast; 100 recovery}

        === 2026-08-24 ===
        Main set
        3x300
        """;

    [Fact]
    public async Task Text_import_saves_new_workouts_once()
    {
        await using (var db = fixture.CreateContext(_target))
        {
            var preview = await PrepareAsync(db, Text);
            Assert.Equal([Status.New, Status.AlreadyHere, Status.New], preview.Items.Select(i => i.Status));   // repeat inside the file
            Assert.Equal(2, await SaveAsync(db, preview));
        }

        await using (var db = fixture.CreateContext(_target))
        {
            Assert.Equal(2, await db.Workouts.CountAsync());
            Assert.Equal(1000, (await db.Workouts.SingleAsync(w => w.Date == new DateOnly(2026, 8, 21))).TotalDistance);

            var again = await PrepareAsync(db, Text);
            Assert.Equal(0, again.NewCount);
            Assert.Equal(0, await SaveAsync(db, again));
        }
    }

    [Fact]
    public async Task An_export_imports_into_another_database_with_the_same_ids()
    {
        var workout = SampleWorkouts.Full();
        string json;
        await using (var db = fixture.CreateContext(_source))
        {
            db.Workouts.Add(workout);
            await db.SaveChangesAsync();
            json = ExportWorkouts.Serialize(await ExportWorkouts.Handle(db, DateTime.UtcNow));
        }

        await using (var db = fixture.CreateContext(_target))
        {
            var preview = await PrepareAsync(db, json);
            Assert.Equal(1, await SaveAsync(db, preview));
        }

        await using (var db = fixture.CreateContext(_target))
        {
            var copy = await db.Workouts.SingleAsync();
            Assert.Equal(workout.Id, copy.Id);
            Assert.Equal(4100, copy.TotalDistance);
            Assert.Equal(WorkoutJson.Serialize(workout.Sections), WorkoutJson.Serialize(copy.Sections));
            Assert.Equal(Status.AlreadyHere, (await PrepareAsync(db, json)).Items.Single().Status);
        }
    }

    [Fact]
    public async Task Startup_refuses_rows_from_a_newer_schema()
    {
        await using var db = fixture.CreateContext(_target);
        await WorkoutSchema.EnsureReadableAsync(db);   // empty is fine

        db.Workouts.Add(SampleWorkouts.Full());
        await db.SaveChangesAsync();
        await WorkoutSchema.EnsureReadableAsync(db);   // current is fine

        await db.Workouts.ExecuteUpdateAsync(s => s.SetProperty(w => w.SchemaVersion, Workout.CurrentSchemaVersion + 1));
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => WorkoutSchema.EnsureReadableAsync(db));
        Assert.Contains("newer version", ex.Message);
    }
}
