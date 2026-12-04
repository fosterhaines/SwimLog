using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Web.Features.Templates;

public static class SaveTemplate
{
    public enum Status { Saved, Invalid, NotFound }

    public sealed record Result(Status Status, Guid? Id, IReadOnlyList<string> Errors)
    {
        public bool Succeeded => Status == Status.Saved;
    }

    /// <summary>Creates (no <paramref name="id"/>) or updates a template from its name, notes and sets in the typed text format.</summary>
    public static async Task<Result> Handle(AppDbContext db, Guid? id, string? name, string? notes, string? text, CancellationToken ct = default)
    {
        var template = id is { } existingId
            ? await db.Templates.SingleOrDefaultAsync(t => t.Id == existingId, ct)
            : new WorkoutTemplate();
        if (template is null) return new Result(Status.NotFound, null, []);

        var parsed = SetShorthand.Parse(text);
        if (!parsed.Succeeded)
            return new Result(Status.Invalid, null, parsed.Errors.Select(e => e.ToString()).ToList());

        template.Name = name?.Trim() ?? "";
        template.Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        template.Sections = parsed.Sections;
        return await SaveAsync(db, template, isNew: id is null, ct);
    }

    private static async Task<Result> SaveAsync(AppDbContext db, WorkoutTemplate template, bool isNew, CancellationToken ct)
    {
        var errors = template.Validate();
        if (errors.Count > 0) return new Result(Status.Invalid, null, errors);

        if (isNew) db.Templates.Add(template);
        await db.SaveChangesAsync(ct);
        return new Result(Status.Saved, template.Id, []);
    }
}
