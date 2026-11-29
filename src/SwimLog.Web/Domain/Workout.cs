using System.Text.Json.Serialization;

namespace SwimLog.Web.Domain;

public sealed class Workout
{
    /// <summary>Version of the JSON shape stored in <see cref="Sections"/>.</summary>
    public const int CurrentSchemaVersion = 1;

    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateOnly Date { get; set; }
    public PoolCourse Course { get; set; }
    public string? Title { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }

    /// <summary>Total time in the water.</summary>
    public TimeSpan? Duration { get; set; }

    /// <summary>Rate of perceived exertion, 1–10.</summary>
    public byte? Rpe { get; set; }

    public List<WorkoutSection> Sections { get; set; } = [];

    // Maintained by AppDbContext on save; persisted for list/stats queries.
    public int TotalDistance { get; internal set; }
    public int SchemaVersion { get; internal set; } = CurrentSchemaVersion;
    public DateTime CreatedUtc { get; internal set; }
    public DateTime UpdatedUtc { get; internal set; }

    /// <summary>Text the workout list searches; see Features/Workouts/Shared/WorkoutSearchText.</summary>
    [JsonIgnore]
    public string SearchText { get; internal set; } = "";

    public int CalculateTotalDistance() => Sections.Sum(s => s.TotalDistance);

    /// <summary>A new workout with a warm-up and the required main set; an unused warm-up is dropped on save.</summary>
    public static Workout CreateNew(DateOnly date, PoolCourse course) => new()
    {
        Date = date,
        Course = course,
        Sections =
        [
            new WorkoutSection { Type = SectionType.WarmUp },
            new WorkoutSection { Type = SectionType.MainSet },
        ],
    };
}
