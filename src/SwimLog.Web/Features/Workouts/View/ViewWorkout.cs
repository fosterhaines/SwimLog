using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.View;

public static class ViewWorkout
{
    public static Task<Workout?> Handle(AppDbContext db, Guid id, CancellationToken ct = default) =>
        db.Workouts.AsNoTracking().SingleOrDefaultAsync(w => w.Id == id, ct);
}
