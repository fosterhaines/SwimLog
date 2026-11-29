using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Clone;
using SwimLog.Web.Features.Workouts.Delete;
using SwimLog.Web.Features.Workouts.Edit;
using SwimLog.Web.Features.Workouts.Log;

namespace SwimLog.Tests.Features;

[Collection(SqlServerCollection.Name)]
public class EditCloneDeleteTests(SqlServerFixture fixture)
{
    private async Task<Workout> SaveSampleAsync()
    {
        var workout = SampleWorkouts.Full();
        workout.Duration = TimeSpan.FromMinutes(70);
        workout.Notes = "Felt good";
        await using var db = fixture.CreateContext();
        Assert.True((await LogWorkout.Handle(db, workout)).Succeeded);
        return workout;
    }

    // ---------- edit ----------

    [Fact]
    public async Task Edit_saves_changes_recomputes_total_and_keeps_created_time()
    {
        var original = await SaveSampleAsync();

        Workout loaded;
        await using (var db = fixture.CreateContext())
            loaded = (await EditWorkout.LoadAsync(db, original.Id))!;

        var created = loaded.CreatedUtc;
        loaded.Title = "Renamed";
        var group = (GroupItem)loaded.Sections.Single(s => s.Type == SectionType.MainSet).Items[0];
        group.Repeat = 4;   // 2,700 -> 3,600

        await using (var db = fixture.CreateContext())
            Assert.Equal(EditWorkout.Status.Saved, (await EditWorkout.Handle(db, loaded)).Status);

        await using (var db = fixture.CreateContext())
        {
            var saved = await db.Workouts.AsNoTracking().SingleAsync(w => w.Id == original.Id);
            Assert.Equal("Renamed", saved.Title);
            Assert.Equal(400 + 1000 + 3600, saved.TotalDistance);
            Assert.Equal(created, saved.CreatedUtc);
            Assert.True(saved.UpdatedUtc >= created);
        }
    }

    [Fact]
    public async Task Edit_rejects_invalid_changes_and_leaves_the_row_alone()
    {
        var original = await SaveSampleAsync();

        Workout loaded;
        await using (var db = fixture.CreateContext())
            loaded = (await EditWorkout.LoadAsync(db, original.Id))!;
        loaded.Sections.RemoveAll(s => s.Type == SectionType.MainSet);

        await using (var db = fixture.CreateContext())
        {
            var result = await EditWorkout.Handle(db, loaded);
            Assert.Equal(EditWorkout.Status.Invalid, result.Status);
            Assert.NotEmpty(result.Errors);
        }

        await using (var db = fixture.CreateContext())
        {
            var saved = await db.Workouts.AsNoTracking().SingleAsync(w => w.Id == original.Id);
            Assert.Contains(saved.Sections, s => s.Type == SectionType.MainSet);
        }
    }

    [Fact]
    public async Task Edit_of_a_deleted_workout_reports_not_found()
    {
        var original = await SaveSampleAsync();

        Workout loaded;
        await using (var db = fixture.CreateContext())
            loaded = (await EditWorkout.LoadAsync(db, original.Id))!;

        await using (var db = fixture.CreateContext())
            await DeleteWorkout.Handle(db, original.Id);

        await using (var db = fixture.CreateContext())
            Assert.Equal(EditWorkout.Status.NotFound, (await EditWorkout.Handle(db, loaded)).Status);
    }

    // ---------- clone ----------

    [Fact]
    public async Task Clone_copies_sets_but_not_how_it_went()
    {
        var source = await SaveSampleAsync();
        var today = new DateOnly(2026, 12, 1);

        CloneWorkout.Draft draft;
        await using (var db = fixture.CreateContext())
            draft = (await CloneWorkout.Handle(db, source.Id, today))!;

        var copy = draft.Workout;
        Assert.NotEqual(source.Id, copy.Id);
        Assert.Equal(today, copy.Date);
        Assert.Equal(source.Course, copy.Course);
        Assert.Equal(source.Title, copy.Title);
        Assert.Null(copy.Duration);
        Assert.Null(copy.Rpe);
        Assert.Null(copy.Notes);
        Assert.Equal(source.CalculateTotalDistance(), copy.CalculateTotalDistance());
        Assert.Equal(source.Id, draft.Source.Id);
    }

    [Fact]
    public async Task Clone_is_a_deep_copy()
    {
        var source = await SaveSampleAsync();

        CloneWorkout.Draft draft;
        await using (var db = fixture.CreateContext())
            draft = (await CloneWorkout.Handle(db, source.Id, new DateOnly(2026, 12, 1)))!;

        draft.Workout.Sections.Single(s => s.Type == SectionType.PreSet).Items[0].Repeat = 99;

        Assert.Equal(10, draft.Source.Sections.Single(s => s.Type == SectionType.PreSet).Items[0].Repeat);
    }

    [Fact]
    public async Task Cloned_draft_saves_as_a_new_workout()
    {
        var source = await SaveSampleAsync();

        await using var db = fixture.CreateContext();
        var draft = (await CloneWorkout.Handle(db, source.Id, new DateOnly(2026, 12, 1)))!;
        var result = await LogWorkout.Handle(db, draft.Workout);

        Assert.True(result.Succeeded);
        Assert.Equal(2, await db.Workouts.CountAsync(w => w.Id == source.Id || w.Id == result.Id));
    }

    [Fact]
    public async Task Clone_of_unknown_workout_is_null()
    {
        await using var db = fixture.CreateContext();
        Assert.Null(await CloneWorkout.Handle(db, Guid.NewGuid(), new DateOnly(2026, 12, 1)));
    }

    // ---------- delete ----------

    [Fact]
    public async Task Delete_removes_the_workout()
    {
        var workout = await SaveSampleAsync();

        await using var db = fixture.CreateContext();
        Assert.True(await DeleteWorkout.Handle(db, workout.Id));
        Assert.False(await db.Workouts.AnyAsync(w => w.Id == workout.Id));
    }

    [Fact]
    public async Task Delete_of_unknown_workout_returns_false()
    {
        await using var db = fixture.CreateContext();
        Assert.False(await DeleteWorkout.Handle(db, Guid.NewGuid()));
    }
}
