using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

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

    /// <summary>All parts are optional and combine with AND.</summary>
    /// <param name="Text">Words that must all appear in the title, location, notes or sets (see <see cref="WorkoutSearchText"/>).</param>
    public sealed record Filter(string? Text = null, DateOnly? From = null, DateOnly? To = null, PoolCourse? Course = null, int? MinDistance = null)
    {
        public bool IsEmpty => WorkoutSearchText.Terms(Text).Count == 0
            && From is null && To is null && Course is null && MinDistance is null;
    }

    /// <param name="MatchCount">How many workouts match in total; only counted when a filter is applied.</param>
    public sealed record Page(IReadOnlyList<Row> Rows, bool HasMore, int? MatchCount = null);

    public static async Task<Page> Handle(AppDbContext db, int skip, int take, Filter? filter = null, CancellationToken ct = default)
    {
        filter ??= new Filter();
        var query = Apply(db.Workouts.AsNoTracking(), filter);

        // Fetch one extra row to know whether there's another page.
        var workouts = await query
            .OrderByDescending(w => w.Date).ThenByDescending(w => w.CreatedUtc)
            .Skip(skip).Take(take + 1)
            .ToListAsync(ct);

        var rows = workouts.Take(take).Select(w => new Row(
            w.Id, w.Date, w.Title, w.Course, w.TotalDistance, w.Duration, w.Rpe,
            SetNotation.Inline(w.Sections.FirstOrDefault(s => s.Type == SectionType.MainSet)?.Items ?? [])))
            .ToList();

        int? count = filter.IsEmpty ? null
            : skip == 0 && workouts.Count <= take ? workouts.Count   // first page holds everything: no need to ask
            : await query.CountAsync(ct);

        return new Page(rows, workouts.Count > take, count);
    }

    private static IQueryable<Workout> Apply(IQueryable<Workout> query, Filter filter)
    {
        // SearchText uses the database's case-insensitive collation.
        foreach (var term in WorkoutSearchText.Terms(filter.Text))
            query = query.Where(w => w.SearchText.Contains(term));
        if (filter.From is { } from) query = query.Where(w => w.Date >= from);
        if (filter.To is { } to) query = query.Where(w => w.Date <= to);
        if (filter.Course is { } course) query = query.Where(w => w.Course == course);
        if (filter.MinDistance is { } min) query = query.Where(w => w.TotalDistance >= min);
        return query;
    }
}
