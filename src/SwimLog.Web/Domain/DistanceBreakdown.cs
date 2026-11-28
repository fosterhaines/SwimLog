namespace SwimLog.Web.Domain;

/// <summary>One homogeneous slice of a workout's distance: same effort, activity and stroke.</summary>
public readonly record struct DistancePart(int Distance, Effort? Effort, Activity Activity, Stroke Stroke);

/// <summary>
/// Flattens a workout's set tree into the distance actually swum at each effort/activity/stroke.
/// Repeats multiply down the tree; segments split a rep and override the swim's fields where set.
/// The parts always sum to <see cref="Workout.CalculateTotalDistance"/> for a valid workout.
/// </summary>
public static class DistanceBreakdown
{
    public static IEnumerable<DistancePart> Parts(Workout workout) =>
        workout.Sections.SelectMany(s => Parts(s.Items, multiplier: 1));

    private static IEnumerable<DistancePart> Parts(IEnumerable<SetItem> items, int multiplier)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case SwimItem swim:
                    var reps = multiplier * swim.Repeat;
                    if (swim.Segments.Count == 0)
                    {
                        yield return new DistancePart(reps * swim.Distance, swim.Effort, swim.Activity, swim.Stroke);
                    }
                    else
                    {
                        foreach (var segment in swim.Segments)
                            yield return new DistancePart(
                                reps * segment.Distance,
                                segment.Effort,
                                segment.Activity ?? swim.Activity,
                                segment.Stroke ?? swim.Stroke);
                    }
                    break;

                case GroupItem group:
                    foreach (var part in Parts(group.Children, multiplier * group.Repeat))
                        yield return part;
                    break;
            }
        }
    }
}
