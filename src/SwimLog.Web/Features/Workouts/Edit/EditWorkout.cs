using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;

namespace SwimLog.Web.Features.Workouts.Edit;

public static class EditWorkout
{
    public enum Status { Saved, Invalid, NotFound }

    public sealed record Result(Status Status, IReadOnlyList<string> Errors);

    /// <summary>The workout to edit, detached: the form changes it freely until Save.</summary>
    public static Task<Workout?> LoadAsync(AppDbContext db, Guid id, CancellationToken ct = default) =>
        db.Workouts.AsNoTracking().SingleOrDefaultAsync(w => w.Id == id, ct);

    public static async Task<Result> Handle(AppDbContext db, Workout workout, CancellationToken ct = default)
    {
        WorkoutCleanup.Normalize(workout);

        var errors = WorkoutRules.Validate(workout);
        if (errors.Count > 0)
            return new Result(Status.Invalid, errors);

        db.Workouts.Update(workout);
        db.Entry(workout).Property(w => w.CreatedUtc).IsModified = false;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Zero rows updated: it was deleted while the form was open.
            return new Result(Status.NotFound, []);
        }

        return new Result(Status.Saved, []);
    }
}
