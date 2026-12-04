using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class SetNotationTests
{
    [Fact]
    public void Ten_by_hundred() =>
        Assert.Equal("10x100 strong @1:30", SetNotation.Describe(SampleWorkouts.TenByHundred()));

    [Fact]
    public void Broken_three_hundreds_in_rounds() =>
        Assert.Equal(
            "3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest",
            SetNotation.Inline(SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds()));

    [Fact]
    public void Non_default_fields_are_included()
    {
        var swim = new SwimItem
        {
            Repeat = 4, Distance = 50, Activity = Activity.Kick, Stroke = Stroke.Fly,
            Pattern = EffortPattern.Descend, Equipment = Equipment.Fins | Equipment.Snorkel,
            RestAfter = TimeSpan.FromSeconds(15),
        };
        Assert.Equal("4x50 kick fly descend w/ fins, snorkel :15 rest", SetNotation.Describe(swim));
    }

    [Fact]
    public void Single_rep_and_im_formatting() =>
        Assert.Equal("200 IM easy", SetNotation.Describe(new SwimItem { Distance = 200, Stroke = Stroke.IM, Effort = Effort.Easy }));

    [Fact]
    public void Group_header() =>
        Assert.Equal("3 rounds · 1:00 rest", SetNotation.DescribeGroup(SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds()));
}
