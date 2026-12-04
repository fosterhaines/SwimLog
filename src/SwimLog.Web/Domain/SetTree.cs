namespace SwimLog.Web.Domain;

/// <summary>Walks a section's set tree, where a group repeats everything inside it.</summary>
public static class SetTree
{
    /// <summary>
    /// Every swim in the tree, in order, with how many times it is swum in total:
    /// its own repeat count multiplied by the rounds of every group around it.
    /// </summary>
    public static IEnumerable<(SwimItem Swim, int Reps)> Swims(IEnumerable<SetItem> items, int multiplier = 1)
    {
        foreach (var item in items)
        {
            switch (item)
            {
                case SwimItem swim:
                    yield return (swim, multiplier * swim.Repeat);
                    break;

                case GroupItem group:
                    foreach (var inner in Swims(group.Children, multiplier * group.Repeat))
                        yield return inner;
                    break;
            }
        }
    }
}
