using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Log;

namespace SwimLog.Web.Features.Templates;

public static class UseTemplate
{
    public sealed record Draft(Workout Workout, WorkoutTemplate Template);

    /// <summary>
    /// An unsaved workout for today with the template's sets, named after it, in the pool you used last.
    /// Null if the template no longer exists.
    /// </summary>
    public static async Task<Draft?> Handle(AppDbContext db, Guid templateId, DateOnly today, CancellationToken ct = default)
    {
        var template = await db.Templates.AsNoTracking().SingleOrDefaultAsync(t => t.Id == templateId, ct);
        if (template is null) return null;

        var workout = await LogWorkout.NewDraftAsync(db, today, ct);
        workout.Title = template.Name;
        workout.Notes = template.Notes;
        workout.Sections = WorkoutJson.Deserialize(WorkoutJson.Serialize(template.Sections));   // deep copy
        return new Draft(workout, template);
    }
}
