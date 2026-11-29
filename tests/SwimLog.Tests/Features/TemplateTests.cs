using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Templates;
using SwimLog.Web.Features.Workouts.Log;

namespace SwimLog.Tests.Features;

[Collection(SqlServerCollection.Name)]
public class TemplateTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private readonly string _database = "Templates_" + Guid.NewGuid().ToString("N")[..8];

    private const string Tuesday = """
        Warm-up
        8x{50 kick build; 50 choice}

        Main set
        4x{100 choice strong; 25 choice recovery :20 rest; 75 choice strong; 50 choice recovery :20 rest}
        """;

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext(_database);
        await db.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext(_database);
        await db.Database.EnsureDeletedAsync();
    }

    private AppDbContext Db() => fixture.CreateContext(_database);

    [Fact]
    public async Task Creates_lists_updates_and_deletes_a_template()
    {
        Guid id;
        await using (var db = Db())
        {
            var created = await SaveTemplate.Handle(db, null, "  Tuesday  ", "4 rounds", Tuesday);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors));
            id = created.Id!.Value;
        }

        await using (var db = Db())
        {
            var row = Assert.Single(await ListTemplates.Handle(db));
            Assert.Equal(("Tuesday", 1800, "4 rounds"), (row.Name, row.Distance, row.Notes));
            Assert.StartsWith("4x{100 choice strong", row.MainSet);

            var updated = await SaveTemplate.Handle(db, id, "Tuesday ladder", null, "Main set\n10x100");
            Assert.True(updated.Succeeded);
        }

        await using (var db = Db())
        {
            var template = await db.Templates.SingleAsync();
            Assert.Equal(("Tuesday ladder", (string?)null, 1000), (template.Name, template.Notes, template.CalculateTotalDistance()));
            Assert.True(template.UpdatedUtc >= template.CreatedUtc);

            Assert.True(await DeleteTemplate.Handle(db, id));
            Assert.False(await DeleteTemplate.Handle(db, id));
            Assert.Empty(await ListTemplates.Handle(db));
        }
    }

    [Theory]
    [InlineData("", "Main set\n100", "Give the template a name.")]
    [InlineData("Kick day", "Warm-up\n400 kick", "exactly one main set")]
    [InlineData("Kick day", "Main set\n10x100 @@", "Line 2")]
    public async Task Invalid_templates_are_not_saved(string name, string text, string expected)
    {
        await using var db = Db();
        var result = await SaveTemplate.Handle(db, null, name, null, text);

        Assert.Equal(SaveTemplate.Status.Invalid, result.Status);
        Assert.Contains(result.Errors, e => e.Contains(expected));
        Assert.False(await db.Templates.AnyAsync());
    }

    [Fact]
    public async Task Editing_a_deleted_template_reports_not_found()
    {
        await using var db = Db();
        var result = await SaveTemplate.Handle(db, Guid.NewGuid(), "Gone", null, "Main set\n100");
        Assert.Equal(SaveTemplate.Status.NotFound, result.Status);
    }

    [Fact]
    public async Task Using_a_template_starts_an_unsaved_workout_for_today_in_the_last_pool()
    {
        Guid id;
        await using (var db = Db())
        {
            id = (await SaveTemplate.Handle(db, null, "Tuesday", "4 rounds", Tuesday)).Id!.Value;
            var lcm = SampleWorkouts.Full();
            lcm.Course = PoolCourse.LCM;
            await LogWorkout.Handle(db, lcm);
        }

        var today = new DateOnly(2026, 12, 1);
        await using (var db = Db())
        {
            var draft = await UseTemplate.Handle(db, id, today);

            Assert.NotNull(draft);
            var w = draft.Workout;
            Assert.Equal((today, PoolCourse.LCM, "Tuesday", "4 rounds"), (w.Date, w.Course, w.Title, w.Notes));
            Assert.Equal(1800, w.CalculateTotalDistance());

            // A deep copy: changing the new workout can't touch the template.
            w.Sections[0].Items[0].Repeat = 99;
            Assert.Equal(8, draft.Template.Sections[0].Items[0].Repeat);

            Assert.Equal(1, await db.Workouts.CountAsync());   // nothing saved yet
            Assert.Null(await UseTemplate.Handle(db, Guid.NewGuid(), today));
        }
    }
}
