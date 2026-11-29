using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Stats;
using static SwimLog.Web.Features.Stats.GetStats;
using Goal = SwimLog.Web.Features.Stats.WeeklyGoal;

namespace SwimLog.Tests.Stats;

public class ConsistencyTests
{
    // Wednesday; its week started Monday Nov 30.
    private static readonly DateOnly Today = new(2026, 12, 2);

    private static Workout Swim(int year, int month, int day, int distance, PoolCourse course = PoolCourse.SCY) =>
        new()
        {
            Id = Guid.NewGuid(),
            Date = new DateOnly(year, month, day),
            Course = course,
            TotalDistance = distance,
            Sections = [new WorkoutSection { Type = SectionType.MainSet, Items = [new SwimItem { Distance = distance }] }],
        };

    [Fact]
    public void Calendar_covers_53_weeks_from_a_monday_through_today_with_levels()
    {
        var result = GetConsistency.Compute([Swim(2026, 12, 1, 3200), Swim(2026, 12, 1, 400), Swim(2026, 11, 20, 900)], Today, DistanceUnit.Yards, null);

        Assert.Equal(DayOfWeek.Monday, result.Days[0].Date.DayOfWeek);
        Assert.Equal(new DateOnly(2025, 12, 1), result.Days[0].Date);
        Assert.Equal(Today, result.Days[^1].Date);
        Assert.Equal(52 * 7 + 3, result.Days.Count);

        var dec1 = result.Days.Single(d => d.Date == new DateOnly(2026, 12, 1));
        Assert.Equal((3600, 2, 4), (dec1.Distance, dec1.Workouts, dec1.Level));   // two swims that day add up
        Assert.Equal(1, result.Days.Single(d => d.Date == new DateOnly(2026, 11, 20)).Level);
        Assert.Equal(0, result.Days.Single(d => d.Date == new DateOnly(2026, 11, 21)).Level);
    }

    [Theory]
    [InlineData(1, 1)] [InlineData(999, 1)] [InlineData(1000, 2)] [InlineData(2999, 3)] [InlineData(3000, 4)]
    public void Levels_follow_the_legend(int distance, int level) =>
        Assert.Equal(level, new GetConsistency.Day(Today, distance, 1).Level);

    [Fact]
    public void Streak_counts_back_from_last_week_and_this_week_only_adds_once_met()
    {
        var goal = new Goal(Goal.GoalKind.Distance, 5000);
        List<Workout> history =
        [
            Swim(2026, 11, 2, 5000),                        // week of Nov 2: met, but…
            Swim(2026, 11, 9, 1000),                        // week of Nov 9: missed, so the streak starts after it
            Swim(2026, 11, 16, 3000), Swim(2026, 11, 18, 2000),
            Swim(2026, 11, 23, 6000),
            Swim(2026, 11, 30, 2000),                       // this week so far: not met yet
        ];

        var p = GetConsistency.Compute(history, Today, DistanceUnit.Yards, goal).Goal!;
        Assert.Equal(2, p.Streak);                          // Nov 16 and Nov 23; an unfinished week doesn't break it
        Assert.Equal((2000, 1, false), (p.ThisWeek.Distance, p.ThisWeek.Swims, p.ThisWeek.Met));
        Assert.Equal(12, p.Recent.Count);
        Assert.Equal(new DateOnly(2026, 11, 30), p.Recent[^1].Start);
        Assert.Equal(3, p.MetCount);

        history.Add(Swim(2026, 12, 2, 3000));               // now this week is met too
        Assert.Equal(3, GetConsistency.Compute(history, Today, DistanceUnit.Yards, goal).Goal!.Streak);
    }

    [Fact]
    public void Swims_goals_count_workouts_and_meter_goals_convert_yards()
    {
        List<Workout> week = [Swim(2026, 11, 30, 2000), Swim(2026, 12, 1, 2000, PoolCourse.LCM)];

        var swims = GetConsistency.Compute(week, Today, DistanceUnit.Yards, new Goal(Goal.GoalKind.Swims, 2)).Goal!;
        Assert.True(swims.ThisWeek.Met);
        Assert.Equal(2, swims.Progress);

        var meters = GetConsistency.Compute(week, Today, DistanceUnit.Yards, new Goal(Goal.GoalKind.Distance, 4000, DistanceUnit.Meters)).Goal!;
        Assert.Equal(3829, meters.Progress);                // 2,000 yd = 1,829 m, plus 2,000 m
        Assert.False(meters.ThisWeek.Met);
    }

    [Fact]
    public void Records_find_the_longest_workout_week_and_month()
    {
        var longest = Swim(2026, 8, 24, 3400);
        var result = GetConsistency.Compute(
            [Swim(2026, 8, 12, 2700), Swim(2026, 8, 13, 1700), longest, Swim(2026, 9, 15, 3200), Swim(2026, 9, 16, 2400), Swim(2026, 9, 1, 2300)],
            Today, DistanceUnit.Yards, null);

        Assert.Equal((3400, longest.Id), (result.LongestWorkout!.Distance, result.LongestWorkout.WorkoutId));
        Assert.Equal((5600, new DateOnly(2026, 9, 14), new DateOnly(2026, 9, 20)), (result.BiggestWeek!.Distance, result.BiggestWeek.From, result.BiggestWeek.To));
        Assert.Equal((7900, new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 30)), (result.BiggestMonth!.Distance, result.BiggestMonth.From, result.BiggestMonth.To));
    }

    [Fact]
    public void No_workouts_means_no_records_and_an_empty_calendar()
    {
        var result = GetConsistency.Compute([], Today, DistanceUnit.Yards, new Goal(Goal.GoalKind.Swims, 3));
        Assert.Null(result.LongestWorkout);
        Assert.Null(result.BiggestWeek);
        Assert.All(result.Days, d => Assert.Equal(0, d.Level));
        Assert.Equal(0, result.Goal!.Streak);
    }
}

[Collection(SqlServerCollection.Name)]
public class WeeklyGoalTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private readonly string _database = "Goal_" + Guid.NewGuid().ToString("N")[..8];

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

    [Fact]
    public async Task Goal_is_saved_changed_and_removed()
    {
        await using var db = fixture.CreateContext(_database);
        Assert.Null(await Goal.LoadAsync(db));

        await Goal.SaveAsync(db, new Goal(Goal.GoalKind.Distance, 6000, DistanceUnit.Meters));
        Assert.Equal(new Goal(Goal.GoalKind.Distance, 6000, DistanceUnit.Meters), await Goal.LoadAsync(db));
        Assert.Equal("6,000 m a week", (await Goal.LoadAsync(db))!.Describe());

        await Goal.SaveAsync(db, new Goal(Goal.GoalKind.Swims, 3));
        Assert.Equal("3 swims a week", (await Goal.LoadAsync(db))!.Describe());
        Assert.Equal(1, await db.Settings.CountAsync());

        await Goal.SaveAsync(db, null);
        Assert.Null(await Goal.LoadAsync(db));
        await Assert.ThrowsAsync<ArgumentException>(() => Goal.SaveAsync(db, new Goal(Goal.GoalKind.Swims, 0)));
    }

    [Fact]
    public async Task An_unreadable_goal_counts_as_none()
    {
        await using var db = fixture.CreateContext(_database);
        db.Settings.Add(new AppSetting { Key = "WeeklyGoal", Value = "not json" });
        await db.SaveChangesAsync();

        Assert.Null(await Goal.LoadAsync(db));
    }
}

public class CalendarLabelTests
{
    [Fact]
    public void Month_labels_skip_a_cramped_first_month()
    {
        // Starts Mon Nov 24, 2025: only one week of November shows, so it gets no label and December does.
        var labels = CalendarHeatmap.MonthLabels(new DateOnly(2025, 11, 24), 53).ToList();
        Assert.Equal((1, new DateOnly(2025, 12, 1)), labels[0]);
        Assert.Equal(12, labels.Count);
        Assert.All(labels.Zip(labels.Skip(1)), p => Assert.True(p.Second.Col - p.First.Col >= 4));

        // Starts Mon Dec 1, 2025: December begins in the first column and is labelled there.
        Assert.Equal((0, new DateOnly(2025, 12, 1)), CalendarHeatmap.MonthLabels(new DateOnly(2025, 12, 1), 53).First());
    }
}
