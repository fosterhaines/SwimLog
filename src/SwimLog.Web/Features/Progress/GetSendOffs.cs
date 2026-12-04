using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Progress;

/// <summary>
/// How your send-offs change over time for reps you repeat. Only reps of the same kind are compared:
/// same distance, activity, stroke, gear and pool length (a 50 with fins or in a 50 m pool is a different series).
/// </summary>
public static class GetSendOffs
{
    public sealed record SeriesKey(PoolCourse Course, int Distance, Activity Activity, Stroke Stroke, Equipment Equipment)
    {
        public string Id => $"{Course}-{Distance}-{Activity}-{Stroke}-{(int)Equipment}".ToLowerInvariant();

        public string Label
        {
            get
            {
                var swim = new SwimItem { Distance = Distance, Activity = Activity, Stroke = Stroke, Equipment = Equipment };
                return $"{SetNotation.Describe(swim)} · {Course}";
            }
        }
    }

    /// <summary>One day's reps of a series: the fastest send-off and every one used (ladders use several).</summary>
    public sealed record Point(DateOnly Date, Guid WorkoutId, TimeSpan Fastest, TimeSpan Slowest, IReadOnlyList<TimeSpan> SendOffs, int Reps);

    public sealed record Series(SeriesKey Key, IReadOnlyList<Point> Points)
    {
        public Point Best => Points.MinBy(p => p.Fastest)!;
        public Point First => Points[0];
        public Point Latest => Points[^1];
    }

    /// <summary>Series swum on at least two days, the most-swum first.</summary>
    public static async Task<IReadOnlyList<Series>> Handle(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var workouts = await db.Workouts.AsNoTracking().Where(w => w.Date <= today).ToListAsync(ct);
        return Compute(workouts);
    }

    public static IReadOnlyList<Series> Compute(IEnumerable<Workout> workouts)
    {
        var reps = workouts.SelectMany(w => w.Sections.SelectMany(s => Reps(s.Items, 1))
            .Select(r => (Workout: w, r.Swim, r.Count)));

        return reps
            .GroupBy(r => new SeriesKey(r.Workout.Course, r.Swim.Distance, r.Swim.Activity, r.Swim.Stroke, r.Swim.Equipment))
            .Select(series => new Series(series.Key, series
                .GroupBy(r => (r.Workout.Date, r.Workout.Id))
                .Select(day =>
                {
                    var sendOffs = day.Select(r => r.Swim.SendOff!.Value).Distinct().Order().ToList();
                    return new Point(day.Key.Date, day.Key.Id, sendOffs[0], sendOffs[^1], sendOffs, day.Sum(r => r.Count));
                })
                .OrderBy(p => p.Date)
                .ToList()))
            .Where(s => s.Points.Select(p => p.Date).Distinct().Count() >= 2)
            .OrderByDescending(s => s.Points.Count).ThenBy(s => s.Key.Distance)
            .ToList();
    }

    /// <summary>Every swim with a send-off, with how many reps it adds up to once group rounds are multiplied in.</summary>
    private static IEnumerable<(SwimItem Swim, int Count)> Reps(IEnumerable<SetItem> items, int multiplier)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case SwimItem { SendOff: { } sendOff } swim when sendOff > TimeSpan.Zero && swim.Distance > 0:
                    yield return (swim, multiplier * swim.Repeat);
                    break;
                case GroupItem group:
                    foreach (var rep in Reps(group.Children, multiplier * group.Repeat))
                        yield return rep;
                    break;
            }
        }
    }
}
