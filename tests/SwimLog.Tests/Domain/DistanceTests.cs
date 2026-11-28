using SwimLog.Web.Domain;

namespace SwimLog.Tests.Domain;

public class DistanceTests
{
    [Fact]
    public void Ten_by_hundred_is_1000() =>
        Assert.Equal(1000, SampleWorkouts.TenByHundred().TotalDistance);

    [Fact]
    public void Three_rounds_of_three_by_300_is_2700() =>
        Assert.Equal(2700, SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds().TotalDistance);

    [Fact]
    public void Segments_do_not_add_distance_on_top_of_the_swim()
    {
        // A broken 300 is still 300, not 300 + 150 + 100 + 50.
        var swim = SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds().Children.OfType<SwimItem>().Single();
        Assert.Equal(900, swim.TotalDistance);
    }

    [Fact]
    public void Pyramid_sums_children()
    {
        var pyramid = new GroupItem
        {
            Children = new[] { 100, 200, 300, 200, 100 }.Select(d => (SetItem)new SwimItem { Distance = d }).ToList(),
        };
        Assert.Equal(900, pyramid.TotalDistance);
    }

    [Fact]
    public void Workout_total_spans_all_sections() =>
        Assert.Equal(400 + 1000 + 2700, SampleWorkouts.Full().CalculateTotalDistance());
}
