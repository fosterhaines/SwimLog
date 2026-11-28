using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;

namespace SwimLog.Web.Features.Workouts.Log;

public static class LogWorkout
{
    public sealed record Result(Guid? Id, IReadOnlyList<string> Errors)
    {
        public bool Succeeded => Id is not null;
    }

    /// <summary>A blank workout for today, in the pool course you used last.</summary>
    public static async Task<Workout> NewDraftAsync(AppDbContext db, DateOnly today, CancellationToken ct = default)
    {
        var lastCourse = await db.Workouts.AsNoTracking()
            .OrderByDescending(w => w.Date).ThenByDescending(w => w.CreatedUtc)
            .Select(w => (PoolCourse?)w.Course)
            .FirstOrDefaultAsync(ct);

        return Workout.CreateNew(today, lastCourse ?? PoolCourse.SCY);
    }

    public static async Task<Result> Handle(AppDbContext db, Workout workout, CancellationToken ct = default)
    {
        WorkoutCleanup.Normalize(workout);

        var errors = WorkoutRules.Validate(workout);
        if (errors.Count > 0)
            return new Result(null, errors);

        db.Workouts.Add(workout);
        await db.SaveChangesAsync(ct);
        return new Result(workout.Id, []);
    }
}
