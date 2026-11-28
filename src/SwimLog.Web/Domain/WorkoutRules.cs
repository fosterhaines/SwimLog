namespace SwimLog.Web.Domain;

/// <summary>Domain invariants for a workout. Pure and static: no DI needed.</summary>
public static class WorkoutRules
{
    public static IReadOnlyList<string> Validate(Workout workout)
    {
        var errors = new List<string>();

        if (workout.Rpe is < 1 or > 10)
            errors.Add("RPE must be between 1 and 10.");

        if (workout.Duration is { } d && d <= TimeSpan.Zero)
            errors.Add("Duration must be positive.");

        RequireExactlyOne(workout, SectionType.PreSet, "pre-set", errors);
        RequireExactlyOne(workout, SectionType.MainSet, "main set", errors);

        for (var s = 0; s < workout.Sections.Count; s++)
        {
            var section = workout.Sections[s];
            var label = string.IsNullOrWhiteSpace(section.Name) ? section.Type.DisplayName() : section.Name;

            if (section.Type == SectionType.Other && string.IsNullOrWhiteSpace(section.Name))
                errors.Add($"Section {s + 1}: an 'Other' section needs a name.");

            if (section.Items.Count == 0)
                errors.Add($"{label}: add at least one set.");

            foreach (var item in section.Items)
                ValidateItem(item, label, errors);
        }

        return errors;
    }

    private static void RequireExactlyOne(Workout w, SectionType type, string name, List<string> errors)
    {
        var count = w.Sections.Count(s => s.Type == type);
        if (count != 1)
            errors.Add($"A workout must have exactly one {name} (found {count}).");
    }

    private static void ValidateItem(SetItem item, string path, List<string> errors)
    {
        if (item.Repeat < 1)
            errors.Add($"{path}: repeat count must be at least 1.");

        switch (item)
        {
            case SwimItem swim:
                var swimPath = $"{path} > {swim.Repeat}x{swim.Distance}";
                if (swim.Distance <= 0)
                    errors.Add($"{swimPath}: distance must be positive.");
                if (swim.Segments.Count > 0)
                {
                    var sum = swim.Segments.Sum(x => x.Distance);
                    if (swim.Segments.Any(x => x.Distance <= 0))
                        errors.Add($"{swimPath}: every segment needs a positive distance.");
                    if (sum != swim.Distance)
                        errors.Add($"{swimPath}: segments add up to {sum}, not {swim.Distance}.");
                }
                break;

            case GroupItem group:
                var groupPath = $"{path} > {group.Repeat} rounds";
                if (group.Children.Count == 0)
                    errors.Add($"{groupPath}: a group needs at least one set inside it.");
                foreach (var child in group.Children)
                    ValidateItem(child, groupPath, errors);
                break;
        }
    }
}
