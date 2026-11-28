using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Domain;

namespace SwimLog.Tests.Data;

[Collection(SqlServerCollection.Name)]
public class WorkoutPersistenceTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Workout_round_trips_through_json_column_and_stamps_totals()
    {
        var workout = SampleWorkouts.Full();
        workout.Duration = TimeSpan.FromMinutes(75);

        await using (var db = fixture.CreateContext())
        {
            db.Workouts.Add(workout);
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            var loaded = await db.Workouts.SingleAsync(w => w.Id == workout.Id);

            Assert.Equal(4100, loaded.TotalDistance);
            Assert.Equal(TimeSpan.FromMinutes(75), loaded.Duration);
            Assert.NotEqual(default, loaded.CreatedUtc);
            var group = Assert.IsType<GroupItem>(loaded.Sections.Single(s => s.Type == SectionType.MainSet).Items.Single());
            Assert.Equal(3, Assert.IsType<SwimItem>(group.Children.Single()).Segments.Count);
        }
    }

    [Fact]
    public async Task Editing_inside_the_tree_is_detected_and_saved()
    {
        var workout = SampleWorkouts.Full();
        await using (var db = fixture.CreateContext())
        {
            db.Workouts.Add(workout);
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            var loaded = await db.Workouts.SingleAsync(w => w.Id == workout.Id);
            // Mutate deep in the tree: 10x100 becomes 12x100.
            loaded.Sections.Single(s => s.Type == SectionType.PreSet).Items[0].Repeat = 12;
            await db.SaveChangesAsync();
        }

        await using (var db = fixture.CreateContext())
        {
            var reloaded = await db.Workouts.SingleAsync(w => w.Id == workout.Id);
            Assert.Equal(12, reloaded.Sections.Single(s => s.Type == SectionType.PreSet).Items[0].Repeat);
            Assert.Equal(4300, reloaded.TotalDistance);
        }
    }
}
