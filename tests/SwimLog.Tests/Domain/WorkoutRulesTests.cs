using SwimLog.Web.Domain;

namespace SwimLog.Tests.Domain;

public class WorkoutRulesTests
{
    [Fact]
    public void Sample_workout_is_valid() =>
        Assert.Empty(WorkoutRules.Validate(SampleWorkouts.Full()));

    [Fact]
    public void Missing_main_set_is_rejected()
    {
        var w = SampleWorkouts.Full();
        w.Sections.RemoveAll(s => s.Type == SectionType.MainSet);
        Assert.Contains(WorkoutRules.Validate(w), e => e.Contains("exactly one main set"));
    }

    [Fact]
    public void Duplicate_pre_set_is_rejected()
    {
        var w = SampleWorkouts.Full();
        w.Sections.Add(new WorkoutSection { Type = SectionType.PreSet, Items = [SampleWorkouts.TenByHundred()] });
        Assert.Contains(WorkoutRules.Validate(w), e => e.Contains("only one pre-set"));
    }

    [Fact]
    public void Pre_set_is_optional()
    {
        var w = SampleWorkouts.Full();
        w.Sections.RemoveAll(s => s.Type == SectionType.PreSet);
        Assert.Empty(WorkoutRules.Validate(w));
    }

    [Fact]
    public void Segments_must_sum_to_swim_distance()
    {
        var w = SampleWorkouts.Full();
        var group = w.Sections.Single(s => s.Type == SectionType.MainSet).Items.OfType<GroupItem>().Single();
        var swim = (SwimItem)group.Children[0];
        swim.Segments[2] = swim.Segments[2] with { Distance = 25 };

        Assert.Contains(WorkoutRules.Validate(w), e => e.Contains("segments add up to 275, not 300"));
    }

    [Fact]
    public void Empty_group_is_rejected()
    {
        var w = SampleWorkouts.Full();
        w.Sections.Single(s => s.Type == SectionType.MainSet).Items.Add(new GroupItem { Repeat = 2 });
        Assert.Contains(WorkoutRules.Validate(w), e => e.Contains("needs at least one set inside"));
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)11)]
    public void Rpe_out_of_range_is_rejected(byte rpe)
    {
        var w = SampleWorkouts.Full();
        w.Rpe = rpe;
        Assert.Contains(WorkoutRules.Validate(w), e => e.Contains("RPE"));
    }
}
