using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Workouts.Delete;

public static class DeleteWorkout
{
    /// <returns>False if there was nothing to delete.</returns>
    public static async Task<bool> Handle(AppDbContext db, Guid id, CancellationToken ct = default) =>
        await db.Workouts.Where(w => w.Id == id).ExecuteDeleteAsync(ct) > 0;
}
