using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>Tidies form input before validation: trims text and turns blanks into nulls.</summary>
public static class WorkoutCleanup
{
    public static void Normalize(Workout workout)
    {
        workout.Title = Clean(workout.Title);
        workout.Location = Clean(workout.Location);
        workout.Notes = Clean(workout.Notes);

        foreach (var section in workout.Sections)
        {
            section.Name = Clean(section.Name);
            foreach (var item in section.Items)
                Normalize(item);
        }
    }

    private static void Normalize(SetItem item)
    {
        item.Notes = Clean(item.Notes);
        switch (item)
        {
            case SwimItem swim:
                foreach (var segment in swim.Segments)
                    segment.Notes = Clean(segment.Notes);
                break;
            case GroupItem group:
                foreach (var child in group.Children)
                    Normalize(child);
                break;
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
