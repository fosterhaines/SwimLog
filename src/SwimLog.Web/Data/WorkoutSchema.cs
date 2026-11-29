using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Data;

/// <summary>
/// Guards the shape of the Sections json against version mix-ups.
/// When that shape changes: bump <see cref="Workout.CurrentSchemaVersion"/>, add a step here that
/// rewrites rows below it at startup, and have ImportWorkouts.ParseJson upgrade older exports the same way.
/// </summary>
public static class WorkoutSchema
{
    /// <summary>Stops startup if rows were written by a newer SwimLog, rather than misreading them.</summary>
    public static async Task EnsureReadableAsync(AppDbContext db, CancellationToken ct = default)
    {
        var newest = await db.Workouts.MaxAsync(w => (int?)w.SchemaVersion, ct);
        if (newest > Workout.CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"The database has workouts in format version {newest}, but this build of SwimLog reads up to " +
                $"{Workout.CurrentSchemaVersion}. Run the newer version, or restore a backup taken before it.");
    }
}
