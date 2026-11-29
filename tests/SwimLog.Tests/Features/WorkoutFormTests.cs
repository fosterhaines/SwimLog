using Bunit;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;

namespace SwimLog.Tests.Features;

public class WorkoutFormTests : BunitContext
{
    public WorkoutFormTests() => JSInterop.Mode = JSRuntimeMode.Loose;   // NavigationLock calls into JS

    private (IRenderedComponent<WorkoutForm> Form, Workout Workout) RenderNew()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 11, 27), PoolCourse.SCY);
        return (Render<WorkoutForm>(p => p.Add(x => x.Workout, workout)), workout);
    }

    private static string GrandTotal(IRenderedComponent<WorkoutForm> form) =>
        form.Find(".grand-total strong").TextContent;

    [Fact]
    public void Adding_swims_updates_the_grand_total()
    {
        var (form, workout) = RenderNew();

        // Second section card is the main set.
        form.FindAll(".section-card")[1].QuerySelector(".add-items button")!.Click();
        Assert.Equal("100", GrandTotal(form));

        var swim = Assert.IsType<SwimItem>(workout.Sections[1].Items.Single());
        form.Find(".section-card .set-row input[aria-label=Repeats]").Change("10");
        Assert.Equal(10, swim.Repeat);
        Assert.Equal("1,000", GrandTotal(form));
    }

    [Fact]
    public void Groups_nest_and_multiply()
    {
        var (form, workout) = RenderNew();
        var mainSet = form.FindAll(".section-card")[1];
        mainSet.QuerySelectorAll(".add-items button")[1].Click();   // + Group (2 rounds of 1x100)

        form.Find(".group-row input[aria-label=Rounds]").Change("3");
        Assert.Equal("300", GrandTotal(form));

        var group = Assert.IsType<GroupItem>(workout.Sections[1].Items.Single());
        Assert.Single(group.Children);
    }

    [Fact]
    public void Breaking_a_swim_into_segments_shows_the_running_sum()
    {
        var (form, workout) = RenderNew();
        form.FindAll(".section-card")[0].QuerySelector(".add-items button")!.Click();
        form.Find("button[title='More options']").Click();
        form.Find("button:contains('Break into segments')").Click();

        Assert.Contains("100 of 100", form.Find(".segment-sum").TextContent);
        form.Find(".segment-row input[aria-label='Segment distance']").Change("50");
        Assert.Contains("warn", form.Find(".segment-sum").ClassName);

        form.Find("button:contains('+ Segment')").Click();
        Assert.Equal([50, 50], ((SwimItem)workout.Sections[0].Items[0]).Segments.Select(s => s.Distance));
        Assert.Contains("ok", form.Find(".segment-sum").ClassName);
    }

    [Fact]
    public void Only_the_main_set_cannot_be_removed()
    {
        var (form, workout) = RenderNew();
        Assert.Equal([SectionType.WarmUp, SectionType.MainSet], workout.Sections.Select(s => s.Type));
        Assert.Single(form.FindAll(".section-card button[title='Remove section']"));   // the warm-up's

        form.Find(".add-section select").Change(nameof(SectionType.PreSet));
        form.Find(".add-section button").Click();
        Assert.Equal([SectionType.WarmUp, SectionType.PreSet, SectionType.MainSet], workout.Sections.Select(s => s.Type));

        form.FindAll("button[title='Remove section']")[1].Click();   // the pre-set
        form.FindAll("button[title='Remove section']")[0].Click();   // the warm-up
        Assert.Equal([SectionType.MainSet], workout.Sections.Select(s => s.Type));
        Assert.Empty(form.FindAll(".section-card button[title='Remove section']"));
    }

    [Fact]
    public void Tracks_unsaved_changes_until_marked_saved()
    {
        var (form, _) = RenderNew();
        Assert.False(form.Instance.IsDirty);

        form.FindAll(".section-card")[1].QuerySelector(".add-items button")!.Click();
        Assert.True(form.Instance.IsDirty);

        form.Instance.MarkSaved();
        Assert.False(form.Instance.IsDirty);
    }

    [Fact]
    public void Cancel_link_only_when_requested()
    {
        var (form, _) = RenderNew();
        Assert.Empty(form.FindAll(".footer-actions a"));

        form.Render(p => p.Add(x => x.CancelHref, "/workouts/abc"));
        Assert.Equal("/workouts/abc", form.Find(".footer-actions a").GetAttribute("href"));
    }
}
