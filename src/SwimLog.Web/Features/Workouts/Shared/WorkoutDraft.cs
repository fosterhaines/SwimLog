using System.Text.Json;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>
/// An unsaved workout kept in the browser's localStorage, so a dropped connection or a closed tab
/// at the pool doesn't lose it. <see cref="Text"/> holds Text-mode input, which may not parse yet.
/// </summary>
public sealed record WorkoutDraft(DateTime SavedAt, Workout Workout, string? Text)
{
    /// <summary>localStorage key for the Log workout page's draft.</summary>
    public const string NewWorkoutKey = "swimlog:draft:new";

    public string Serialize() => JsonSerializer.Serialize(this, WorkoutJson.Options);

    /// <summary>The stored draft, or null when there is none or it no longer reads (e.g. an old shape).</summary>
    public static WorkoutDraft? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<WorkoutDraft>(json, WorkoutJson.Options) is { Workout: not null } draft
                ? draft
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
