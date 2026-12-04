using Microsoft.EntityFrameworkCore;
using SwimLog.Tests.Data;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.List;
using SwimLog.Web.Features.Workouts.Shared;
using Filter = SwimLog.Web.Features.Workouts.List.ListWorkouts.Filter;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class SearchTermsTests
{
    [Theory]
    [InlineData("10x100 @1:30", new[] { "10x100", "@1:30" })]
    [InlineData("10 x 100", new[] { "10x100" })]
    [InlineData("10 X 100", new[] { "10x100" })]
    [InlineData("10×100", new[] { "10x100" })]
    [InlineData("  rec   center ", new[] { "rec", "center" })]
    [InlineData("\"rec center\" pull", new[] { "rec center", "pull" })]
    [InlineData("pull PULL", new[] { "pull" })]
    [InlineData("", new string[0])]
    [InlineData("   ", new string[0])]
    [InlineData("\"\"", new string[0])]
    public void Queries_split_into_terms(string query, string[] expected) =>
        Assert.Equal(expected, WorkoutSearchText.Terms(query));

    [Fact]
    public void Search_text_has_the_details_and_the_workout_as_typed()
    {
        var workout = SampleWorkouts.Full();
        workout.Location = "Rec center";

        var text = WorkoutSearchText.For(workout);

        Assert.Contains("Broken 300s", text);
        Assert.Contains("Rec center", text);
        Assert.Contains("10x100 strong @1:30", text);
        Assert.Contains("3x{3x300 @4:30 [150 easy / 100 strong / 50 race]}", text);
    }

    [Fact]
    public void Filter_links_round_trip_through_the_url()
    {
        var href = ListWorkoutsPage.Href(new Filter("10x100 @1:30", new DateOnly(2026, 11, 1), null, PoolCourse.LCM, 3000));
        Assert.Equal("/?q=10x100%20%401%3A30&from=2026-11-01&course=lcm&min=3000", href);
        Assert.Equal("/", ListWorkoutsPage.Href(new Filter()));
    }
}

[Collection(SqlServerCollection.Name)]
public class SearchWorkoutsTests(SqlServerFixture fixture) : IAsyncLifetime
{
    private readonly string _database = "Search_" + Guid.NewGuid().ToString("N")[..8];

    private static Workout Parsed(string title, DateOnly date, PoolCourse course, string text, string? notes = null, string? location = null)
    {
        var parsed = SetShorthand.Parse(text);
        Assert.True(parsed.Succeeded, string.Join("; ", parsed.Errors));
        return new Workout { Title = title, Date = date, Course = course, Notes = notes, Location = location, Sections = parsed.Sections };
    }

    // A: 4,100 yd on Nov 27; B: 1,600 m on Nov 20; C: 1,200 yd on Nov 10.
    private readonly Workout _broken = SampleWorkouts.Full();
    private readonly Workout _pull = Parsed("Pull day", new(2026, 11, 20), PoolCourse.LCM,
        "Pre-set\n6x100 easy\n\nMain set\n5x200 pull threshold w/ paddles @3:00", notes: "Felt great");
    private readonly Workout _sprint = Parsed("Sprint 50s", new(2026, 11, 10), PoolCourse.SCY,
        "Pre-set\n4x50 drill\n\nMain set\n20x50 sprint @1:00", location: "Rec center");

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext(_database);
        await db.Database.MigrateAsync();
        db.Workouts.AddRange(_broken, _pull, _sprint);
        await db.SaveChangesAsync();
    }

    public async Task DisposeAsync()
    {
        await using var db = fixture.CreateContext(_database);
        await db.Database.EnsureDeletedAsync();
    }

    private async Task<string[]> Titles(Filter filter)
    {
        await using var db = fixture.CreateContext(_database);
        var page = await ListWorkouts.Handle(db, 0, 25, filter);
        return page.Rows.Select(r => r.Title!).ToArray();
    }

    [Theory]
    [InlineData("10x100 @1:30", new[] { "Broken 300s" })]
    [InlineData("@1:30 10 x 100", new[] { "Broken 300s" })]   // any order, spaced reps
    [InlineData("3x300", new[] { "Broken 300s" })]             // inside a group
    [InlineData("50 race", new[] { "Broken 300s" })]           // inside segments
    [InlineData("paddles", new[] { "Pull day" })]
    [InlineData("GREAT", new[] { "Pull day" })]                // notes, any case
    [InlineData("\"rec center\"", new[] { "Sprint 50s" })]     // location phrase
    [InlineData("sprint", new[] { "Sprint 50s" })]
    [InlineData("pull sprint", new string[0])]                 // every term must match
    [InlineData("100%", new string[0])]                        // LIKE wildcards are literal
    [InlineData("_", new string[0])]
    public async Task Text_search_matches_every_term(string query, string[] expected) =>
        Assert.Equal(expected, await Titles(new Filter(query)));

    [Fact]
    public async Task Date_range_course_and_distance_filter_and_combine()
    {
        Assert.Equal(["Broken 300s", "Pull day"], await Titles(new Filter(From: new DateOnly(2026, 11, 15))));
        Assert.Equal(["Sprint 50s"], await Titles(new Filter(To: new DateOnly(2026, 11, 15))));
        Assert.Equal(["Pull day"], await Titles(new Filter(Course: PoolCourse.LCM)));
        Assert.Equal(["Broken 300s"], await Titles(new Filter(MinDistance: 4000)));
        Assert.Equal(["Sprint 50s"], await Titles(new Filter("@1:00", Course: PoolCourse.SCY, To: new DateOnly(2026, 11, 30))));
    }

    [Fact]
    public async Task Match_count_only_when_filtering()
    {
        await using var db = fixture.CreateContext(_database);

        Assert.Null((await ListWorkouts.Handle(db, 0, 25)).MatchCount);
        Assert.Equal(2, (await ListWorkouts.Handle(db, 0, 25, new Filter(Course: PoolCourse.SCY))).MatchCount);

        var paged = await ListWorkouts.Handle(db, 0, 1, new Filter(Course: PoolCourse.SCY));
        Assert.Single(paged.Rows);
        Assert.True(paged.HasMore);
        Assert.Equal(2, paged.MatchCount);
    }

    [Fact]
    public async Task Editing_a_workout_updates_what_it_is_found_by()
    {
        await using (var db = fixture.CreateContext(_database))
        {
            var pull = await db.Workouts.SingleAsync(w => w.Id == _pull.Id);
            ((SwimItem)pull.Sections[1].Items[0]).Equipment = Equipment.Fins;
            await db.SaveChangesAsync();
        }

        Assert.Empty(await Titles(new Filter("paddles")));
        Assert.Equal(["Pull day"], await Titles(new Filter("fins")));
    }

    [Fact]
    public async Task Backfill_fills_missing_search_text_without_touching_updated_time()
    {
        DateTime updatedBefore;
        await using (var db = fixture.CreateContext(_database))
        {
            await db.Workouts.ExecuteUpdateAsync(s => s.SetProperty(w => w.SearchText, ""));
            updatedBefore = (await db.Workouts.SingleAsync(w => w.Id == _sprint.Id)).UpdatedUtc;
        }
        Assert.Empty(await Titles(new Filter("sprint")));

        await using (var db = fixture.CreateContext(_database))
        {
            Assert.Equal(3, await WorkoutSearchText.BackfillAsync(db));
        }

        Assert.Equal(["Sprint 50s"], await Titles(new Filter("sprint")));
        await using (var db = fixture.CreateContext(_database))
        {
            Assert.Equal(updatedBefore, (await db.Workouts.SingleAsync(w => w.Id == _sprint.Id)).UpdatedUtc);
            Assert.Equal(0, await WorkoutSearchText.BackfillAsync(db));   // nothing left to do
        }
    }
}
