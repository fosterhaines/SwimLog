using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Templates;

public static class DeleteTemplate
{
    /// <summary>Deletes the template; workouts started from it are unaffected. False if it was already gone.</summary>
    public static async Task<bool> Handle(AppDbContext db, Guid id, CancellationToken ct = default) =>
        await db.Templates.Where(t => t.Id == id).ExecuteDeleteAsync(ct) > 0;
}
