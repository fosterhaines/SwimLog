using SwimLog.Web.Domain;

namespace SwimLog.Tests;

/// <summary>The two example main sets from the planning discussion.</summary>
public static class SampleWorkouts
{
    // 10 x 100 @ 1:30 strong
    public static SwimItem TenByHundred() => new()
    {
        Repeat = 10, Distance = 100, SendOff = TimeSpan.FromSeconds(90), Effort = Effort.Strong,
    };

    // 3 rounds of 3 x 300, each 300 broken 150 easy / 100 strong / 50 race
    public static GroupItem ThreeRoundsOfBrokenThreeHundreds() => new()
    {
        Repeat = 3,
        RestAfter = TimeSpan.FromSeconds(60),
        Children =
        [
            new SwimItem
            {
                Repeat = 3, Distance = 300, SendOff = TimeSpan.FromMinutes(4.5),
                Segments =
                [
                    new Segment { Distance = 150, Effort = Effort.Easy },
                    new Segment { Distance = 100, Effort = Effort.Strong },
                    new Segment { Distance = 50, Effort = Effort.Race },
                ],
            },
        ],
    };

    public static Workout Full()
    {
        var w = Workout.CreateNew(new DateOnly(2026, 11, 27), PoolCourse.SCY);
        w.Title = "Broken 300s";
        w.Rpe = 7;
        w.Sections.Insert(0, new WorkoutSection
        {
            Type = SectionType.WarmUp,
            Items = [new SwimItem { Distance = 400, Effort = Effort.Easy }],
        });
        w.Sections.Single(s => s.Type == SectionType.PreSet).Items.Add(TenByHundred());
        w.Sections.Single(s => s.Type == SectionType.MainSet).Items.Add(ThreeRoundsOfBrokenThreeHundreds());
        return w;
    }
}
