using SwimLog.Web.Domain;
using SwimLog.Web.Features.Stats;
using static SwimLog.Web.Features.Stats.GetStats;

namespace SwimLog.Tests.Stats;

public class GetStatsTests
{
    // Friday, Nov 27 2026. Its week starts Monday Nov 23.
    private static readonly DateOnly Today = new(2026, 11, 27);

    private static Workout Swim(DateOnly date, int distance, PoolCourse course = PoolCourse.SCY,
        Effort? effort = Effort.Moderate, Activity activity = Activity.Swim, int? minutes = null, byte? rpe = null)
    {
        var w = Workout.CreateNew(date, course);
        w.Sections[1].Items.Add(new SwimItem { Distance = distance, Effort = effort, Activity = activity });
        w.TotalDistance = w.CalculateTotalDistance();   // normally stamped on save
        w.Duration = minutes is { } m ? TimeSpan.FromMinutes(m) : null;
        w.Rpe = rpe;
        return w;
    }

    [Fact]
    public void Twelve_weeks_gives_twelve_monday_buckets_including_empty_ones()
    {
        var result = Compute([Swim(Today, 3000), Swim(new DateOnly(2026, 9, 1), 2000)], new Query(Period.Weeks12, null, Today));

        Assert.Equal(Grouping.Week, result.Grouping);
        Assert.Equal(12, result.Buckets.Count);
        Assert.All(result.Buckets, b => Assert.Equal(DayOfWeek.Monday, b.Start.DayOfWeek));
        Assert.Equal(new DateOnly(2026, 9, 7), result.From);
        Assert.Equal(new DateOnly(2026, 11, 23), result.Buckets[^1].Start);
        Assert.Equal(3000, result.Buckets[^1].Distance);
        Assert.Equal(3000, result.TotalDistance);   // Sep 1 is before the window
        Assert.Equal(11, result.Buckets.Count(b => b.Distance == 0));
    }

    [Fact]
    public void Months_and_year_to_date_bucket_by_calendar_month()
    {
        var six = Compute([], new Query(Period.Months6, null, Today));
        Assert.Equal(Grouping.Month, six.Grouping);
        Assert.Equal(new DateOnly(2026, 6, 1), six.From);
        Assert.Equal(6, six.Buckets.Count);

        var ytd = Compute([], new Query(Period.YearToDate, null, Today));
        Assert.Equal(new DateOnly(2026, 1, 1), ytd.From);
        Assert.Equal(11, ytd.Buckets.Count);
    }

    [Fact]
    public void All_time_switches_to_years_past_24_months()
    {
        var shortHistory = Compute([Swim(new DateOnly(2025, 3, 10), 1000)], new Query(Period.AllTime, null, Today));
        Assert.Equal(Grouping.Month, shortHistory.Grouping);
        Assert.Equal(new DateOnly(2025, 3, 1), shortHistory.From);

        var longHistory = Compute([Swim(new DateOnly(2022, 5, 1), 1000), Swim(Today, 1000)], new Query(Period.AllTime, null, Today));
        Assert.Equal(Grouping.Year, longHistory.Grouping);
        Assert.Equal([2022, 2023, 2024, 2025, 2026], longHistory.Buckets.Select(b => b.Start.Year));
        Assert.Equal(2000, longHistory.TotalDistance);
    }

    [Fact]
    public void Default_unit_follows_where_most_distance_was_swum_and_converts_the_rest()
    {
        List<Workout> workouts = [Swim(Today, 1000, PoolCourse.LCM), Swim(Today, 914, PoolCourse.SCY)];

        var auto = Compute(workouts, new Query(Period.Weeks12, null, Today));
        Assert.Equal(DistanceUnit.Meters, auto.Unit);
        Assert.True(auto.MixedUnits);
        Assert.Equal(1000 + 836, auto.TotalDistance);   // 914 yd = 835.76 m

        var yards = Compute(workouts, new Query(Period.Weeks12, DistanceUnit.Yards, Today));
        Assert.Equal(1094 + 914, yards.TotalDistance);  // 1000 m = 1093.6 yd
    }

    [Fact]
    public void Breakdowns_order_effort_by_intensity_and_rank_the_others()
    {
        List<Workout> workouts =
        [
            Swim(Today, 500, effort: Effort.Race, activity: Activity.Kick),
            Swim(Today, 2000, effort: Effort.Easy),
            Swim(Today, 300, effort: null, activity: Activity.Pull),
        ];

        var result = Compute(workouts, new Query(Period.Weeks12, null, Today));

        Assert.Equal([Effort.Easy, Effort.Race, null], result.ByEffort.Select(s => s.Key));
        Assert.Equal([Activity.Swim, Activity.Kick, Activity.Pull], result.ByActivity.Select(s => s.Key));
        Assert.Equal(result.TotalDistance, result.ByEffort.Sum(s => s.Distance));
    }

    [Fact]
    public void Time_and_rpe_only_count_workouts_that_recorded_them()
    {
        List<Workout> workouts = [Swim(Today, 1000, minutes: 60, rpe: 6), Swim(Today, 1000, rpe: 8), Swim(Today, 1000)];

        var result = Compute(workouts, new Query(Period.Weeks12, null, Today));

        Assert.Equal(TimeSpan.FromHours(1), result.TimeInWater);
        Assert.Equal(1, result.WorkoutsWithTime);
        Assert.Equal(7.0, result.AverageRpe);
        Assert.Equal(3, result.Workouts);
    }

    [Fact]
    public void Future_dated_workouts_are_excluded() =>
        Assert.Equal(0, Compute([Swim(Today.AddDays(1), 1000)], new Query(Period.Weeks12, null, Today)).Workouts);

    [Fact]
    public void No_workouts_gives_an_empty_but_complete_result()
    {
        var result = Compute([], new Query(Period.AllTime, null, Today));
        Assert.Equal(0, result.TotalDistance);
        Assert.Equal(DistanceUnit.Yards, result.Unit);
        Assert.Single(result.Buckets);
        Assert.Null(result.AverageRpe);
    }
}
