using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;

namespace SwimLog.Web.Features.Workouts.List;

public static class ListWorkouts
{
    public sealed record Row(
        Guid Id,
        DateOnly Date,
        string? Title,
        PoolCourse Course,
        int TotalDistance,
        TimeSpan? Duration,
        byte? Rpe,
        string MainSet);

    public sealed record Page(IReadOnlyList<Row> Rows, bool HasMore);

    public static async Task<Page> Handle(AppDbContext db, int skip, int take, CancellationToken ct = default)
    {
        // Fetch one extra row to know whether there's another page.
        var workouts = await db.Workouts.AsNoTracking()
            .OrderByDescending(w => w.Date).ThenByDescending(w => w.CreatedUtc)
            .Skip(skip).Take(take + 1)
            .ToListAsync(ct);

        var rows = workouts.Take(take).Select(w => new Row(
            w.Id, w.Date, w.Title, w.Course, w.TotalDistance, w.Duration, w.Rpe,
            SetNotation.Inline(w.Sections.FirstOrDefault(s => s.Type == SectionType.MainSet)?.Items ?? [])))
            .ToList();

        return new Page(rows, workouts.Count > take);
    }
}
