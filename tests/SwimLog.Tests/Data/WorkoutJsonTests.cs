using SwimLog.Web.Data;
using SwimLog.Web.Domain;

namespace SwimLog.Tests.Data;

public class WorkoutJsonTests
{
    [Fact]
    public void Polymorphic_tree_round_trips()
    {
        var original = SampleWorkouts.Full().Sections;

        var json = WorkoutJson.Serialize(original);
        var restored = WorkoutJson.Deserialize(json);

        Assert.Equal(json, WorkoutJson.Serialize(restored));
        var group = Assert.IsType<GroupItem>(restored.Single(s => s.Type == SectionType.MainSet).Items.Single());
        var swim = Assert.IsType<SwimItem>(group.Children.Single());
        Assert.Equal([Effort.Easy, Effort.Strong, Effort.Race], swim.Segments.Select(s => s.Effort));
    }

    [Fact]
    public void Discriminator_need_not_be_first_property()
    {
        const string json = """[{"type":"MainSet","items":[{"distance":100,"repeat":4,"$kind":"swim"}]}]""";
        var swim = Assert.IsType<SwimItem>(WorkoutJson.Deserialize(json).Single().Items.Single());
        Assert.Equal(400, swim.TotalDistance);
    }

    [Fact]
    public void Enums_are_stored_as_names()
    {
        var json = WorkoutJson.Serialize(SampleWorkouts.Full().Sections);
        Assert.Contains("\"MainSet\"", json);
        Assert.Contains("\"Race\"", json);
    }
}
