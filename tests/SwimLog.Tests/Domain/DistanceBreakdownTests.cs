using SwimLog.Web.Domain;

namespace SwimLog.Tests.Domain;

public class DistanceBreakdownTests
{
    [Fact]
    public void Parts_sum_to_the_workout_total()
    {
        var workout = SampleWorkouts.Full();
        Assert.Equal(workout.CalculateTotalDistance(), DistanceBreakdown.Parts(workout).Sum(p => p.Distance));
    }

    [Fact]
    public void Segments_are_multiplied_by_every_repeat_above_them()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 11, 1), PoolCourse.SCY);
        workout.Sections[1].Items.Add(SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds());

        var byEffort = DistanceBreakdown.Parts(workout)
            .GroupBy(p => p.Effort).ToDictionary(g => g.Key!.Value, g => g.Sum(p => p.Distance));

        // 3 rounds × 3 reps = 9 broken 300s
        Assert.Equal(9 * 150, byEffort[Effort.Easy]);
        Assert.Equal(9 * 100, byEffort[Effort.Strong]);
        Assert.Equal(9 * 50, byEffort[Effort.Race]);
    }

    [Fact]
    public void Segment_overrides_stroke_and_activity_otherwise_inherits()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 11, 1), PoolCourse.SCY);
        workout.Sections[1].Items.Add(new SwimItem
        {
            Repeat = 2, Distance = 100, Stroke = Stroke.Back, Activity = Activity.Swim,
            Segments =
            [
                new Segment { Distance = 50, Effort = Effort.Easy, Activity = Activity.Kick },
                new Segment { Distance = 50, Effort = Effort.Strong, Stroke = Stroke.Free },
            ],
        });

        var parts = DistanceBreakdown.Parts(workout).ToList();

        Assert.Equal(new DistancePart(100, Effort.Easy, Activity.Kick, Stroke.Back), parts[0]);
        Assert.Equal(new DistancePart(100, Effort.Strong, Activity.Swim, Stroke.Free), parts[1]);
    }

    [Fact]
    public void Swim_without_effort_is_reported_as_not_set()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 11, 1), PoolCourse.SCY);
        workout.Sections[0].Items.Add(new SwimItem { Distance = 400 });
        Assert.Null(DistanceBreakdown.Parts(workout).Single().Effort);
    }
}
