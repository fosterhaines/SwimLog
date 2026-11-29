using SwimLog.Web.Domain;

namespace SwimLog.Web.Features.Workouts.Shared;

/// <summary>Display text for domain enums and distances.</summary>
public static class Labels
{
    public static string For<TEnum>(TEnum value) where TEnum : struct, Enum => value switch
    {
        SectionType s => Section(s),
        PoolCourse c => Course(c),
        EffortPattern p => Pattern(p),
        Equipment e => EquipmentName(e),
        _ => value.ToString(),
    };

    public static string Section(SectionType type) => type.DisplayName();

    public static string SectionName(WorkoutSection section) =>
        string.IsNullOrWhiteSpace(section.Name) ? Section(section.Type) : section.Name;

    public static string Course(PoolCourse course) => course switch
    {
        PoolCourse.SCY => "SCY · 25 yd",
        PoolCourse.SCM => "SCM · 25 m",
        PoolCourse.LCM => "LCM · 50 m",
        _ => course.ToString(),
    };

    public static string Unit(PoolCourse course) => course == PoolCourse.SCY ? "yd" : "m";

    public static string Distance(int distance, PoolCourse course) => $"{distance:N0} {Unit(course)}";

    public static string Pattern(EffortPattern pattern) => pattern switch
    {
        EffortPattern.NegativeSplit => "Negative split",
        EffortPattern.OddsEvens => "Odds/evens",
        _ => pattern.ToString(),
    };

    public static string EquipmentName(Equipment equipment) => equipment switch
    {
        Equipment.PullBuoy => "Pull buoy",
        _ => equipment.ToString(),
    };

    /// <summary>"today at 6:42 AM", "yesterday at …", or "Tue Nov 25 at …".</summary>
    public static string When(DateTime at, DateTime now)
    {
        var day = (now.Date - at.Date).Days switch
        {
            0 => "today",
            1 => "yesterday",
            _ => at.ToString(at.Year == now.Year ? "ddd MMM d" : "MMM d, yyyy"),
        };
        return $"{day} at {at:h:mm tt}";
    }

    public static IEnumerable<Equipment> EquipmentFlags { get; } =
        Enum.GetValues<Equipment>().Where(e => e != Equipment.None).ToArray();
}
