using Bunit;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class WorkoutDraftTests : BunitContext
{
    private const string Key = WorkoutDraft.NewWorkoutKey;

    public WorkoutDraftTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    private IRenderedComponent<WorkoutForm> RenderForm(Workout workout, string? draftKey = Key, WorkoutDraft? restored = null) =>
        Render<WorkoutForm>(p => p
            .Add(x => x.Workout, workout)
            .Add(x => x.DraftKey, draftKey)
            .Add(x => x.RestoredDraft, restored)
            .Add(x => x.DraftSaveInterval, TimeSpan.FromMilliseconds(20)));

    private IEnumerable<string> StoredDrafts() =>
        JSInterop.Invocations
            .Where(i => i.Identifier == "localStorage.setItem" && (string)i.Arguments[0]! == Key)
            .Select(i => (string)i.Arguments[1]!);

    /// <summary>Drafts are written from a background timer, which doesn't re-render, so poll.</summary>
    private static void Eventually(Action assertion)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (true)
        {
            try { assertion(); return; }
            catch (Exception) when (DateTime.UtcNow < deadline) { Thread.Sleep(20); }
        }
    }

    private int Removals() => JSInterop.Invocations.Count(i => i.Identifier == "localStorage.removeItem");

    [Fact]
    public void Draft_round_trips_workout_and_text()
    {
        var draft = new WorkoutDraft(new DateTime(2026, 11, 28, 6, 42, 0), SampleWorkouts.Full(), "Main set\n10x100");

        var back = WorkoutDraft.TryParse(draft.Serialize());

        Assert.NotNull(back);
        Assert.Equal(draft.SavedAt, back.SavedAt);
        Assert.Equal("Main set\n10x100", back.Text);
        Assert.Equal(draft.Workout.Id, back.Workout.Id);
        Assert.Equal("Broken 300s", back.Workout.Title);
        Assert.Equal(WorkoutJson.Serialize(draft.Workout.Sections), WorkoutJson.Serialize(back.Workout.Sections));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"savedAt\":\"2026-11-28T06:42:00\"}")]
    public void Missing_or_unreadable_drafts_are_ignored(string? json) => Assert.Null(WorkoutDraft.TryParse(json));

    [Fact]
    public void Nothing_is_stored_until_something_changes()
    {
        RenderForm(Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY));
        Thread.Sleep(120);
        Assert.Empty(StoredDrafts());
    }

    [Fact]
    public void Edits_are_stored_as_a_draft()
    {
        var form = RenderForm(Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY));

        form.Find("input[placeholder='e.g. Broken 300s']").Change("Pool deck special");

        Eventually(() =>
            Assert.Equal("Pool deck special", WorkoutDraft.TryParse(StoredDrafts().LastOrDefault())?.Workout.Title));
    }

    [Fact]
    public void Unparsed_text_mode_input_is_stored_too()
    {
        var form = RenderForm(Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY));
        form.Find(".mode-row button:last-child").Click();

        form.Find("textarea.shorthand").Input("Main set\n10x100 @");   // doesn't parse yet

        Eventually(() =>
            Assert.Equal("Main set\n10x100 @", WorkoutDraft.TryParse(StoredDrafts().LastOrDefault())?.Text));
    }

    [Fact]
    public void No_draft_key_means_no_drafts()
    {
        var form = RenderForm(Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY), draftKey: null);
        form.Find("input[placeholder='e.g. Broken 300s']").Change("Edited");
        Thread.Sleep(120);
        Assert.Empty(StoredDrafts());
    }

    [Fact]
    public void Saving_clears_the_draft()
    {
        var form = RenderForm(Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY));
        form.Find("input[placeholder='e.g. Broken 300s']").Change("Edited");
        Eventually(() => Assert.NotEmpty(StoredDrafts()));

        form.InvokeAsync(() => form.Instance.MarkSaved());

        Eventually(() => Assert.True(Removals() > 0));
        Assert.False(form.Instance.IsDirty);
    }

    [Fact]
    public void A_restored_text_draft_opens_in_text_mode_and_counts_as_unsaved()
    {
        var workout = Workout.CreateNew(new DateOnly(2026, 11, 28), PoolCourse.SCY);
        var draft = new WorkoutDraft(DateTime.Now, workout, "Pre-set\n4x50\n\nMain set\n10x100 strong");

        var form = RenderForm(workout, restored: draft);

        Assert.Equal("Pre-set\n4x50\n\nMain set\n10x100 strong", form.Find("textarea.shorthand").GetAttribute("value") ?? form.Find("textarea.shorthand").TextContent);
        Assert.Contains("1,200", form.Find(".grand-total strong").TextContent);
        Assert.True(form.Instance.IsDirty);
    }

    [Fact]
    public void A_restored_builder_draft_counts_as_unsaved()
    {
        var workout = SampleWorkouts.Full();
        var form = RenderForm(workout, restored: new WorkoutDraft(DateTime.Now, workout, Text: null));

        Assert.Empty(form.FindAll("textarea.shorthand"));
        Assert.True(form.Instance.IsDirty);
    }

    [Theory]
    [InlineData("2026-11-28 06:42", "today at 6:42 AM")]
    [InlineData("2026-11-27 18:05", "yesterday at 6:05 PM")]
    [InlineData("2026-11-25 06:42", "Wed Nov 25 at 6:42 AM")]
    [InlineData("2025-12-30 06:42", "Dec 30, 2025 at 6:42 AM")]
    public void Draft_times_read_naturally(string at, string expected) =>
        Assert.Equal(expected, Labels.When(DateTime.Parse(at), new DateTime(2026, 11, 28, 9, 0, 0)));
}
