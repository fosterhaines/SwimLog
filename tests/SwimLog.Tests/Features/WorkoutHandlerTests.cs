using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.List;
using SwimLog.Web.Features.Workouts.Log;
using SwimLog.Web.Features.Workouts.View;

namespace SwimLog.Tests.Features;

[Collection(SqlServerCollection.Name)]
public class WorkoutHandlerTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Log_saves_a_valid_workout_and_view_reads_it_back()
    {
        var workout = SampleWorkouts.Full();
        workout.Title = "  Broken 300s  ";
        workout.Notes = "   ";

        LogWorkout.Result result;
        await using (var db = fixture.CreateContext())
            result = await LogWorkout.Handle(db, workout);

        Assert.True(result.Succeeded);
        await using (var db = fixture.CreateContext())
        {
            var saved = await ViewWorkout.Handle(db, result.Id!.Value);
            Assert.NotNull(saved);
            Assert.Equal("Broken 300s", saved.Title);   // trimmed
            Assert.Null(saved.Notes);                    // blank → null
            Assert.Equal(4100, saved.TotalDistance);
        }
    }

    [Fact]
    public async Task Log_rejects_an_invalid_workout_without_saving()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 1, 1), PoolCourse.SCM);   // no sets in either section

        await using var db = fixture.CreateContext();
        var result = await LogWorkout.Handle(db, workout);

        Assert.False(result.Succeeded);
        Assert.Contains("Pre-set: add at least one set.", result.Errors);
        Assert.Contains("Main set: add at least one set.", result.Errors);
        Assert.False(await db.Workouts.AnyAsync(w => w.Id == workout.Id));
    }

    [Fact]
    public async Task View_returns_null_for_unknown_id()
    {
        await using var db = fixture.CreateContext();
        Assert.Null(await ViewWorkout.Handle(db, Guid.NewGuid()));
    }

    [Fact]
    public async Task List_is_newest_first_and_pages()
    {
        await using (var db = fixture.CreateContext())
        {
            await db.Workouts.ExecuteDeleteAsync();
            foreach (var day in new[] { 3, 1, 2 })
            {
                var w = SampleWorkouts.Full();
                w.Date = new DateOnly(2026, 11, day);
                await LogWorkout.Handle(db, w);
            }
        }

        await using (var db = fixture.CreateContext())
        {
            var first = await ListWorkouts.Handle(db, skip: 0, take: 2);
            Assert.Equal([3, 2], first.Rows.Select(r => r.Date.Day));
            Assert.True(first.HasMore);
            Assert.Equal("3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest", first.Rows[0].MainSet);

            var second = await ListWorkouts.Handle(db, skip: 2, take: 2);
            Assert.Equal([1], second.Rows.Select(r => r.Date.Day));
            Assert.False(second.HasMore);
        }
    }

    [Fact]
    public async Task New_draft_reuses_the_last_pool_course()
    {
        await using var db = fixture.CreateContext();
        var lcm = SampleWorkouts.Full();
        lcm.Course = PoolCourse.LCM;
        lcm.Date = new DateOnly(2099, 1, 1);
        await LogWorkout.Handle(db, lcm);

        var draft = await LogWorkout.NewDraftAsync(db, new DateOnly(2099, 1, 2));

        Assert.Equal(PoolCourse.LCM, draft.Course);
        Assert.Equal([SectionType.PreSet, SectionType.MainSet], draft.Sections.Select(s => s.Type));
    }
}
