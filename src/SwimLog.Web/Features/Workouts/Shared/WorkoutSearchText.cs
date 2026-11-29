using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// What a workout is searched by: title, location, notes and the workout in the same text
/// format you type (<see cref="SetShorthand.Format"/>), so a search for "10x100 @1:30"
/// matches the way the set is written. Stored on each row and kept current by AppDbContext.
/// </summary>
public static partial class WorkoutSearchText
{
    public static string For(Workout workout) =>
        string.Join("\n", new[] { workout.Title, workout.Location, workout.Notes, SetShorthand.Format(workout.Sections) }
            .Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>
    /// Splits a query into terms that must all appear (in any order). "10 x 100" and "10×100"
    /// are read as "10x100"; quotes keep a phrase together.
    /// </summary>
    public static IReadOnlyList<string> Terms(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var normalized = Reps().Replace(query.Replace('×', 'x'), "$1x$2");
        return Term().Matches(normalized)
            .Select(m => m.Groups["phrase"].Success ? m.Groups["phrase"].Value : m.Value)
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>Fills in search text for rows saved before it existed. Leaves UpdatedUtc alone.</summary>
    public static async Task<int> BackfillAsync(AppDbContext db, CancellationToken ct = default)
    {
        var missing = await db.Workouts.Where(w => w.SearchText == "").ToListAsync(ct);
        foreach (var workout in missing)
            workout.SearchText = For(workout);
        return await db.SaveChangesAsync(ct);
    }

    [GeneratedRegex(@"(\d+)\s*[xX]\s*(\d+)")]
    private static partial Regex Reps();

    [GeneratedRegex("\"(?<phrase>[^\"]*)\"|[^\\s\"]+")]
    private static partial Regex Term();
}
