using Bunit;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class WorkoutFormTextModeTests : BunitContext
{
    public WorkoutFormTextModeTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    private const string Typed = """
        Pre-set
        10x100 strong @1:30

        Main set
        3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest
        """;

    private (IRenderedComponent<WorkoutForm> Form, Workout Workout, List<int> Submits) RenderForm(Workout? workout = null)
    {
        workout ??= Workout.CreateNew(new DateOnly(2026, 11, 27), PoolCourse.SCY);
        var submits = new List<int>();
        var form = Render<WorkoutForm>(p => p
            .Add(x => x.Workout, workout)
            .Add(x => x.OnSubmit, () => submits.Add(1)));
        return (form, workout, submits);
    }

    private static void ClickText(IRenderedComponent<WorkoutForm> form) => form.FindAll(".mode-row button")[1].Click();
    private static void ClickBuilder(IRenderedComponent<WorkoutForm> form) => form.FindAll(".mode-row button")[0].Click();

    [Fact]
    public void Text_mode_starts_from_the_current_sets()
    {
        var (form, _, _) = RenderForm(SampleWorkouts.Full());
        ClickText(form);

        Assert.Equal(SetShorthand.Format(SampleWorkouts.Full().Sections), form.Find("textarea.shorthand").GetAttribute("value"));
        Assert.Empty(form.FindAll(".section-card"));
    }

    [Fact]
    public void Typing_shows_a_live_total_and_switching_back_applies_it()
    {
        var (form, workout, _) = RenderForm();
        ClickText(form);

        form.Find("textarea.shorthand").Input(Typed);
        Assert.Contains("2 sections · 3,700 yd", form.Find(".text-status .ok").TextContent);
        Assert.Equal("3,700", form.Find(".grand-total strong").TextContent);
        Assert.True(form.Instance.IsDirty);

        ClickBuilder(form);

        Assert.Equal(2, form.FindAll(".section-card").Count);
        Assert.Equal(3700, workout.CalculateTotalDistance());
    }

    [Fact]
    public void Text_with_errors_cannot_be_applied_until_fixed_or_discarded()
    {
        var original = SampleWorkouts.Full();
        var (form, workout, _) = RenderForm(original);
        var before = workout.Sections;
        ClickText(form);

        form.Find("textarea.shorthand").Input("Main set\n4x100 sprnt");
        Assert.Contains("Line 2, col 7", form.Find(".parse-errors").TextContent);

        ClickBuilder(form);
        Assert.NotEmpty(form.FindAll(".blocked"));   // still in text mode
        Assert.Same(before, workout.Sections);

        form.Find(".blocked button.link").Click();   // discard
        Assert.Equal(3, form.FindAll(".section-card").Count);
        Assert.Same(before, workout.Sections);
    }

    [Fact]
    public void Saving_from_text_mode_applies_the_text_first()
    {
        var (form, workout, submits) = RenderForm();
        ClickText(form);
        form.Find("textarea.shorthand").Input(Typed);

        form.Find(".form-footer .btn.primary").Click();

        Assert.Single(submits);
        Assert.Equal(3700, workout.CalculateTotalDistance());
    }

    [Fact]
    public void Saving_text_with_errors_does_not_submit()
    {
        var (form, _, submits) = RenderForm();
        ClickText(form);
        form.Find("textarea.shorthand").Input("Main set\n10x");

        form.Find(".form-footer .btn.primary").Click();

        Assert.Empty(submits);
        Assert.NotEmpty(form.FindAll(".blocked"));
    }

    [Fact]
    public void Rule_problems_show_as_hints_not_parse_errors()
    {
        var (form, _, _) = RenderForm();
        ClickText(form);
        form.Find("textarea.shorthand").Input("Warm-up\n400 easy");

        Assert.NotNull(form.Find(".text-status .ok"));
        Assert.Contains("exactly one main set", form.Find(".rule-warning").TextContent);
    }

    [Fact]
    public void Opening_and_closing_text_mode_without_edits_keeps_the_same_objects()
    {
        var (form, workout, _) = RenderForm(SampleWorkouts.Full());
        var before = workout.Sections;
        ClickText(form);
        ClickBuilder(form);
        Assert.Same(before, workout.Sections);
        Assert.False(form.Instance.IsDirty);
    }
}
