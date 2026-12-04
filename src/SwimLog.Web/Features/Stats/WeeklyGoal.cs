using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SwimLog.Web.Data;

namespace SwimLog.Web.Features.Stats;

/// <summary>A target per week (Monday to Sunday): a distance, or a number of swims.</summary>
public sealed record WeeklyGoal(WeeklyGoal.GoalKind Kind, int Target, GetStats.DistanceUnit Unit = GetStats.DistanceUnit.Yards)
{
    public enum GoalKind { Distance, Swims }

    private const string Key = "WeeklyGoal";
    private const int MaxTarget = 1_000_000;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValid => Target is > 0 and <= MaxTarget;

    public string Describe() => Kind == GoalKind.Swims
        ? (Target == 1 ? "1 swim a week" : $"{Target} swims a week")
        : $"{Target:N0} {UnitText(Unit)} a week";

    public static string UnitText(GetStats.DistanceUnit unit) => unit == GetStats.DistanceUnit.Yards ? "yd" : "m";

    public static async Task<WeeklyGoal?> LoadAsync(AppDbContext db, CancellationToken ct = default)
    {
        var row = await db.Settings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == Key, ct);
        if (row is null) return null;
        try
        {
            return JsonSerializer.Deserialize<WeeklyGoal>(row.Value, WorkoutJson.Options) is { IsValid: true } goal ? goal : null;
        }
        catch (JsonException)
        {
            return null;   // unreadable: behave as if no goal is set
        }
    }

    /// <summary>Saves the goal, or removes it when <paramref name="goal"/> is null.</summary>
    public static async Task SaveAsync(AppDbContext db, WeeklyGoal? goal, CancellationToken ct = default)
    {
        if (goal is { IsValid: false }) throw new ArgumentException("A goal needs a target above zero.", nameof(goal));

        var row = await db.Settings.SingleOrDefaultAsync(s => s.Key == Key, ct);
        if (goal is null)
        {
            if (row is not null) db.Settings.Remove(row);
        }
        else
        {
            var json = JsonSerializer.Serialize(goal, WorkoutJson.Options);
            if (row is null) db.Settings.Add(new AppSetting { Key = Key, Value = json });
            else row.Value = json;
        }
        await db.SaveChangesAsync(ct);
    }
}
