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

    /// <summary>Warm-up 400, pre-set 10x100, main set 3 rounds of broken 300s: 4,100 yd.</summary>
    public static Workout Full() => new()
    {
        Date = new DateOnly(2026, 11, 27),
        Course = PoolCourse.SCY,
        Title = "Broken 300s",
        Rpe = 7,
        Sections =
        [
            new WorkoutSection { Type = SectionType.WarmUp, Items = [new SwimItem { Distance = 400, Effort = Effort.Easy }] },
            new WorkoutSection { Type = SectionType.PreSet, Items = [TenByHundred()] },
            new WorkoutSection { Type = SectionType.MainSet, Items = [ThreeRoundsOfBrokenThreeHundreds()] },
        ],
    };
}
