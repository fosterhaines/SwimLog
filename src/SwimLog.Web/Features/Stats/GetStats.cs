using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Stats;

public static class GetStats
{
    public enum Period { Weeks12, Months6, Months12, YearToDate, AllTime }
    public enum Grouping { Week, Month, Year }
    public enum DistanceUnit { Yards, Meters }

    /// <param name="Unit">Display unit; null picks whichever unit most of the distance was swum in.</param>
    public sealed record Query(Period Period, DistanceUnit? Unit, DateOnly Today);

    public sealed record Bucket(DateOnly Start, DateOnly End, int Distance, int Workouts);

    public sealed record Share<TKey>(TKey Key, int Distance);

    public sealed record Result(
        Period Period,
        Grouping Grouping,
        DistanceUnit Unit,
        bool MixedUnits,
        DateOnly From,
        DateOnly To,
        int TotalDistance,
        int Workouts,
        TimeSpan TimeInWater,
        int WorkoutsWithTime,
        double? AverageRpe,
        IReadOnlyList<Bucket> Buckets,
        IReadOnlyList<Share<Effort?>> ByEffort,
        IReadOnlyList<Share<Activity>> ByActivity,
        IReadOnlyList<Share<Stroke>> ByStroke);

    public const double MetersPerYard = 0.9144;

    public static async Task<Result> Handle(AppDbContext db, Query query, CancellationToken ct = default)
    {
        var workouts = db.Workouts.AsNoTracking().Where(w => w.Date <= query.Today);
        if (query.Period != Period.AllTime)
        {
            var from = RangeStart(query.Period, query.Today, earliest: null);
            workouts = workouts.Where(w => w.Date >= from);
        }

        // Single user: a few hundred rows a year at most, so aggregate in memory with the domain math.
        return Compute(await workouts.ToListAsync(ct), query);
    }

    /// <summary>Pure aggregation, separated from loading so it can be unit tested.</summary>
    public static Result Compute(IReadOnlyCollection<Workout> all, Query query)
    {
        var earliest = all.Count > 0 ? all.Min(w => w.Date) : (DateOnly?)null;
        var grouping = GroupingFor(query.Period, query.Today, earliest);
        var from = BucketStart(RangeStart(query.Period, query.Today, earliest), grouping);
        var workouts = all.Where(w => w.Date >= from && w.Date <= query.Today).ToList();

        var yardsSwum = workouts.Where(w => w.Course == PoolCourse.SCY).Sum(w => w.TotalDistance);
        var metersSwum = workouts.Where(w => w.Course != PoolCourse.SCY).Sum(w => w.TotalDistance);
        var unit = query.Unit ?? (metersSwum > yardsSwum ? DistanceUnit.Meters : DistanceUnit.Yards);

        var buckets = new List<Bucket>();
        for (var start = from; start <= query.Today; start = Next(start, grouping))
        {
            var end = Next(start, grouping).AddDays(-1);
            var inBucket = workouts.Where(w => w.Date >= start && w.Date <= end).ToList();
            buckets.Add(new Bucket(start, end, Round(inBucket.Sum(w => w.TotalDistance * Factor(w.Course, unit))), inBucket.Count));
        }

        var parts = workouts
            .SelectMany(w => DistanceBreakdown.Parts(w).Select(p => (Part: p, Factor: Factor(w.Course, unit))))
            .ToList();

        var byEffort = parts
            .GroupBy(x => x.Part.Effort)
            .Select(g => new Share<Effort?>(g.Key, Round(g.Sum(x => x.Part.Distance * x.Factor))))
            .Where(s => s.Distance > 0)
            .OrderBy(s => s.Key is null ? int.MaxValue : (int)s.Key)   // easy → sprint, "not set" last
            .ToList();

        var withTime = workouts.Where(w => w.Duration is not null).ToList();
        var rpes = workouts.Where(w => w.Rpe is not null).Select(w => (double)w.Rpe!.Value).ToList();

        return new Result(
            query.Period,
            grouping,
            unit,
            MixedUnits: yardsSwum > 0 && metersSwum > 0,
            from,
            query.Today,
            TotalDistance: buckets.Sum(b => b.Distance),   // sum of what the chart shows, so they always agree
            Workouts: workouts.Count,
            TimeInWater: TimeSpan.FromTicks(withTime.Sum(w => w.Duration!.Value.Ticks)),
            WorkoutsWithTime: withTime.Count,
            AverageRpe: rpes.Count > 0 ? rpes.Average() : null,
            buckets,
            byEffort,
            Ranked(parts, x => x.Part.Activity),
            Ranked(parts, x => x.Part.Stroke));
    }

    private static List<Share<TKey>> Ranked<TKey>(List<(DistancePart Part, double Factor)> parts, Func<(DistancePart Part, double Factor), TKey> key) =>
        parts.GroupBy(key)
            .Select(g => new Share<TKey>(g.Key, Round(g.Sum(x => x.Part.Distance * x.Factor))))
            .Where(s => s.Distance > 0)
            .OrderByDescending(s => s.Distance)
            .ToList();

    public static double Factor(PoolCourse course, DistanceUnit unit) => (course == PoolCourse.SCY, unit) switch
    {
        (true, DistanceUnit.Meters) => MetersPerYard,
        (false, DistanceUnit.Yards) => 1 / MetersPerYard,
        _ => 1,
    };

    private static DateOnly RangeStart(Period period, DateOnly today, DateOnly? earliest) => period switch
    {
        Period.Weeks12 => StartOfWeek(today).AddDays(-7 * 11),
        Period.Months6 => StartOfMonth(today).AddMonths(-5),
        Period.Months12 => StartOfMonth(today).AddMonths(-11),
        Period.YearToDate => new DateOnly(today.Year, 1, 1),
        _ => earliest ?? today,
    };

    private static Grouping GroupingFor(Period period, DateOnly today, DateOnly? earliest)
    {
        if (period == Period.Weeks12) return Grouping.Week;
        if (period != Period.AllTime || earliest is not { } first) return Grouping.Month;
        var months = (today.Year - first.Year) * 12 + today.Month - first.Month + 1;
        return months <= 24 ? Grouping.Month : Grouping.Year;
    }

    private static DateOnly BucketStart(DateOnly date, Grouping grouping) => grouping switch
    {
        Grouping.Week => StartOfWeek(date),
        Grouping.Month => StartOfMonth(date),
        _ => new DateOnly(date.Year, 1, 1),
    };

    private static DateOnly Next(DateOnly start, Grouping grouping) => grouping switch
    {
        Grouping.Week => start.AddDays(7),
        Grouping.Month => start.AddMonths(1),
        _ => start.AddYears(1),
    };

    /// <summary>Weeks start on Monday.</summary>
    private static DateOnly StartOfWeek(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    private static int Round(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
