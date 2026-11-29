namespace SwimLog.Web.Domain;

/// <summary>
/// A reusable set of sections to start a workout from. Not a swim: it has no date, pool or
/// results, and never shows up in the workout list or stats.
/// </summary>
public sealed class WorkoutTemplate
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";

    /// <summary>Copied into the workout's notes when you start from it, e.g. "as many rounds as possible".</summary>
    public string? Notes { get; set; }

    public List<WorkoutSection> Sections { get; set; } = [];

    // Maintained by AppDbContext on save.
    public DateTime CreatedUtc { get; internal set; }
    public DateTime UpdatedUtc { get; internal set; }

    public int CalculateTotalDistance() => Sections.Sum(s => s.TotalDistance);

    /// <summary>The same rules as a workout's sections (a main set, at most one pre-set, valid sets).</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name)) errors.Add("Give the template a name.");
        errors.AddRange(WorkoutRules.Validate(new Workout { Sections = Sections }));
        return errors;
    }
}
