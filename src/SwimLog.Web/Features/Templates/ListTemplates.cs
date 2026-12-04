using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Templates;

public static class ListTemplates
{
    /// <param name="Distance">Total distance in whatever pool it's swum in; templates have no unit of their own.</param>
    public sealed record Row(Guid Id, string Name, int Distance, string MainSet, string? Notes);

    public static async Task<IReadOnlyList<Row>> Handle(AppDbContext db, CancellationToken ct = default)
    {
        var templates = await db.Templates.AsNoTracking().OrderBy(t => t.Name).ToListAsync(ct);
        return templates.Select(t => new Row(
                t.Id, t.Name, t.CalculateTotalDistance(),
                SetNotation.Inline(t.Sections.FirstOrDefault(s => s.Type == SectionType.MainSet)?.Items ?? []),
                t.Notes))
            .ToList();
    }
}
