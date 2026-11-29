using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using static SwimLog.Web.Features.Stats.GetStats;

namespace SwimLog.Web.Features.Stats;

/// <summary>How regularly you swim: a year of days, progress against a weekly goal, and records.</summary>
public static class GetConsistency
{
    /// <summary>Weeks shown in the calendar (53 covers a full year whatever weekday today is).</summary>
    public const int CalendarWeeks = 53;

    /// <summary>Distance levels for the calendar, in the display unit: under 1,000 / 1,000+ / 2,000+ / 3,000+.</summary>
    public static readonly int[] LevelFloors = [1, 1000, 2000, 3000];

    public sealed record Day(DateOnly Date, int Distance, int Workouts)
    {
        /// <summary>0 = no swim, 1-4 = <see cref="LevelFloors"/>.</summary>
        public int Level => Distance <= 0 && Workouts == 0 ? 0 : Math.Max(1, LevelFloors.Count(f => Distance >= f));
    }

    public sealed record Week(DateOnly Start, int Distance, int Swims, bool Met);

    public sealed record GoalProgress(WeeklyGoal Goal, Week ThisWeek, int Streak, IReadOnlyList<Week> Recent)
    {
        public int Progress => Goal.Kind == WeeklyGoal.GoalKind.Swims ? ThisWeek.Swims : ThisWeek.Distance;
        public int MetCount => Recent.Count(w => w.Met);
    }

    public sealed record Record(string Label, int Distance, DateOnly From, DateOnly To, Guid? WorkoutId = null);

    public sealed record Result(
        DistanceUnit Unit,
        IReadOnlyList<Day> Days,
        GoalProgress? Goal,
        Record? LongestWorkout,
        Record? BiggestWeek,
        Record? BiggestMonth);

    public static async Task<Result> Handle(AppDbContext db, DateOnly today, DistanceUnit unit, CancellationToken ct = default)
    {
        // Single user: a few hundred rows a year, so aggregate in memory (records need all of them anyway).
        var workouts = await db.Workouts.AsNoTracking().Where(w => w.Date <= today).ToListAsync(ct);
        return Compute(workouts, today, unit, await WeeklyGoal.LoadAsync(db, ct));
    }

    public static Result Compute(IReadOnlyCollection<Workout> workouts, DateOnly today, DistanceUnit unit, WeeklyGoal? goal)
    {
        var past = workouts.Where(w => w.Date <= today).ToList();
        int Converted(IEnumerable<Workout> ws, DistanceUnit u) =>
            (int)Math.Round(ws.Sum(w => w.TotalDistance * Factor(w.Course, u)), MidpointRounding.AwayFromZero);

        // Calendar: Monday of the week 52 weeks back, through today.
        var start = StartOfWeek(today).AddDays(-7 * (CalendarWeeks - 1));
        var byDate = past.GroupBy(w => w.Date).ToDictionary(g => g.Key, g => g.ToList());
        var days = new List<Day>();
        for (var d = start; d <= today; d = d.AddDays(1))
            days.Add(byDate.TryGetValue(d, out var ws) ? new Day(d, Converted(ws, unit), ws.Count) : new Day(d, 0, 0));

        // Records, in the display unit.
        var longest = past.Select(w => (w, Distance: Converted([w], unit)))
            .OrderByDescending(x => x.Distance).ThenByDescending(x => x.w.Date).FirstOrDefault();
        var biggestWeek = past.GroupBy(w => StartOfWeek(w.Date))
            .Select(g => (Start: g.Key, Distance: Converted(g, unit)))
            .OrderByDescending(x => x.Distance).ThenByDescending(x => x.Start).FirstOrDefault();
        var biggestMonth = past.GroupBy(w => new DateOnly(w.Date.Year, w.Date.Month, 1))
            .Select(g => (Start: g.Key, Distance: Converted(g, unit)))
            .OrderByDescending(x => x.Distance).ThenByDescending(x => x.Start).FirstOrDefault();

        return new Result(
            unit,
            days,
            goal is { IsValid: true } ? Progress(past, today, goal, Converted) : null,
            longest.w is null ? null : new Record("Longest workout", longest.Distance, longest.w.Date, longest.w.Date, longest.w.Id),
            biggestWeek.Distance <= 0 ? null : new Record("Biggest week", biggestWeek.Distance, biggestWeek.Start, biggestWeek.Start.AddDays(6)),
            biggestMonth.Distance <= 0 ? null : new Record("Biggest month", biggestMonth.Distance, biggestMonth.Start, biggestMonth.Start.AddMonths(1).AddDays(-1)));
    }

    /// <summary>
    /// This week so far, the last 12 weeks (this one included), and the streak: weeks in a row that met
    /// the goal, counting back from last week, plus this week once it's met (an unfinished week doesn't break it).
    /// </summary>
    private static GoalProgress Progress(List<Workout> past, DateOnly today, WeeklyGoal goal, Func<IEnumerable<Workout>, DistanceUnit, int> converted)
    {
        var thisMonday = StartOfWeek(today);
        Week WeekOf(DateOnly monday)
        {
            var ws = past.Where(w => w.Date >= monday && w.Date <= monday.AddDays(6)).ToList();
            var distance = converted(ws, goal.Unit);
            var met = goal.Kind == WeeklyGoal.GoalKind.Swims ? ws.Count >= goal.Target : distance >= goal.Target;
            return new Week(monday, distance, ws.Count, met);
        }

        var thisWeek = WeekOf(thisMonday);
        var recent = Enumerable.Range(0, 12).Select(i => WeekOf(thisMonday.AddDays(-7 * (11 - i)))).ToList();

        var earliest = past.Count > 0 ? StartOfWeek(past.Min(w => w.Date)) : thisMonday;
        var streak = thisWeek.Met ? 1 : 0;
        for (var monday = thisMonday.AddDays(-7); monday >= earliest && WeekOf(monday).Met; monday = monday.AddDays(-7))
            streak++;

        return new GoalProgress(goal, thisWeek, streak, recent);
    }
}
