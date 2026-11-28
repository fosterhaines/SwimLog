using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.Clone;

/// <summary>
/// "Log again": an unsaved copy of a past workout's sets, dated today. How it went
/// (time, RPE, notes) is cleared because that belongs to the new swim.
/// </summary>
public static class CloneWorkout
{
    public sealed record Draft(Workout Workout, Workout Source);

    public static async Task<Draft?> Handle(AppDbContext db, Guid sourceId, DateOnly today, CancellationToken ct = default)
    {
        var source = await db.Workouts.AsNoTracking().SingleOrDefaultAsync(w => w.Id == sourceId, ct);
        if (source is null) return null;

        var copy = new Workout
        {
            Date = today,
            Course = source.Course,
            Title = source.Title,
            Location = source.Location,
            // Round-trip through JSON for a deep copy, so editing the copy can't touch the source.
            Sections = WorkoutJson.Deserialize(WorkoutJson.Serialize(source.Sections)),
        };
        return new Draft(copy, source);
    }
}
