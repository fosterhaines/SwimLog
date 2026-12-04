using System.Text.Json;
using SwimLog.Web.Data;
using SwimLog.Web.Domain;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class SetShorthandTests
{
    private static SetItem Single(string text)
    {
        var (items, errors) = SetShorthand.ParseItems(text);
        Assert.Empty(errors);
        return Assert.Single(items);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value, WorkoutJson.Options);

    // ---------- the two original examples ----------

    [Fact]
    public void Ten_by_hundred()
    {
        var swim = Assert.IsType<SwimItem>(Single("10x100 strong @1:30"));
        Assert.Equal(Json(SampleWorkouts.TenByHundred()), Json(swim));
    }

    [Fact]
    public void Three_rounds_of_broken_three_hundreds()
    {
        var group = Assert.IsType<GroupItem>(Single("3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest"));
        Assert.Equal(Json(SampleWorkouts.ThreeRoundsOfBrokenThreeHundreds()), Json(group));
        Assert.Equal(2700, group.TotalDistance);
    }

    // ---------- forgiving input ----------

    [Theory]
    [InlineData("10 x 100")]
    [InlineData("10X100")]
    [InlineData("10×100")]
    [InlineData("10*100")]
    public void Repeat_separator_variants(string text) =>
        Assert.Equal(1000, Single(text).TotalDistance);

    [Fact]
    public void Words_in_any_order_with_synonyms()
    {
        var swim = (SwimItem)Single("4x50 desc bk kick w/ fins and snorkel rest :15 @1:00");
        Assert.Equal((Activity.Kick, Stroke.Back, EffortPattern.Descend), (swim.Activity, swim.Stroke, swim.Pattern));
        Assert.Equal(Equipment.Fins | Equipment.Snorkel, swim.Equipment);
        Assert.Equal(TimeSpan.FromSeconds(15), swim.RestAfter);
        Assert.Equal(TimeSpan.FromMinutes(1), swim.SendOff);
    }

    [Fact]
    public void Pull_buoy_inside_equipment_is_not_the_pull_activity()
    {
        var swim = (SwimItem)Single("5x400 pull w/ paddles, pull buoy moderate");
        Assert.Equal(Activity.Pull, swim.Activity);
        Assert.Equal(Equipment.Paddles | Equipment.PullBuoy, swim.Equipment);
        Assert.Equal(Effort.Moderate, swim.Effort);
    }

    [Fact]
    public void Multi_word_patterns_and_bare_second_send_off()
    {
        var swim = (SwimItem)Single("6x200 negative split @150");
        Assert.Equal(EffortPattern.NegativeSplit, swim.Pattern);
        Assert.Equal(TimeSpan.FromSeconds(150), swim.SendOff);
        Assert.Equal(EffortPattern.OddsEvens, ((SwimItem)Single("8x50 odds/evens")).Pattern);
    }

    [Fact]
    public void Groups_can_span_lines_and_nest()
    {
        var group = (GroupItem)Single("""
            2x{
              4x25 fly sprint
              2x{ 50 easy; 50 strong }
            } "ladder"
            """);
        Assert.Equal(2, group.Children.Count);
        Assert.IsType<GroupItem>(group.Children[1]);
        Assert.Equal("ladder", group.Notes);
        Assert.Equal(2 * (100 + 200), group.TotalDistance);
    }

    [Fact]
    public void Segment_notes_stroke_and_activity()
    {
        var swim = (SwimItem)Single("""4x100 [50 kick easy "streamline" , 50 back strong]""");
        Assert.Equal(Activity.Kick, swim.Segments[0].Activity);
        Assert.Equal("streamline", swim.Segments[0].Notes);
        Assert.Equal(Stroke.Back, swim.Segments[1].Stroke);
    }

    // ---------- whole workouts ----------

    [Fact]
    public void Headings_split_sections_and_accept_synonyms_names_and_inline_sets()
    {
        var result = SetShorthand.Parse("""
            WU
            400 choice easy

            pre-set:
            10x100 moderate @1:30

            Main: 3x{3x300 [150 easy / 100 strong / 50 race]}

            Other: Underwater work
            4x25 kick sprint
            cool down
            200 easy
            """);

        Assert.True(result.Succeeded, string.Join("\n", result.Errors));
        Assert.Equal(
            [SectionType.WarmUp, SectionType.PreSet, SectionType.MainSet, SectionType.Other, SectionType.CoolDown],
            result.Sections.Select(s => s.Type));
        Assert.Equal("Underwater work", result.Sections[3].Name);
        Assert.Equal(2700, result.Sections[2].TotalDistance);
    }

    [Fact]
    public void Sets_before_any_heading_are_an_error()
    {
        var result = SetShorthand.Parse("10x100\nMain set\n200");
        var error = Assert.Single(result.Errors);
        Assert.Equal(1, error.Line);
        Assert.Contains("section heading", error.Message);
    }

    // ---------- errors point at the problem ----------

    [Theory]
    [InlineData("10x", 1, 4, "expected a distance")]
    [InlineData("4x100 sprnt", 1, 7, "don't know \"sprnt\"")]
    [InlineData("4x100 @", 1, 7, "send-off")]
    [InlineData("4x100 1:30", 1, 7, "1:30 rest")]
    [InlineData("4x100 1:75 rest", 1, 7, "isn't a valid time")]
    [InlineData("3x{ 100", 1, 3, "never closed")]
    [InlineData("4x100 [50 easy / 50]", 1, 18, "needs an effort")]
    [InlineData("4x100 [50 easy", 1, 7, "never closed")]
    [InlineData("4x100 easy strong", 1, 12, "effort is given twice")]
    [InlineData("4x100 \"oops", 1, 7, "closing quote")]
    [InlineData("3x{} ", 1, 3, "at least one set")]
    [InlineData("2x{100} easy", 1, 9, "only rest, send-off and notes")]
    public void Errors_have_line_column_and_a_useful_message(string text, int line, int column, string fragment)
    {
        var (_, errors) = SetShorthand.ParseItems(text);
        Assert.Contains(errors, e => e.Line == line && e.Column == column && e.Message.Contains(fragment));
    }

    [Fact]
    public void One_bad_line_does_not_hide_the_good_ones()
    {
        var (items, errors) = SetShorthand.ParseItems("200 easy\n4x100 zzz\n8x50 kick");
        Assert.Single(errors);
        Assert.Equal(2, errors[0].Line);
        Assert.Equal(3, items.Count);   // the bad line still yields its swim; the word is reported
    }

    // ---------- formatting ----------

    [Fact]
    public void Formats_a_workout_with_headings_and_notes()
    {
        var workout = SampleWorkouts.Full();
        ((GroupItem)workout.Sections[2].Items[0]).Notes = "Round 3 \"all out\"";

        Assert.Equal("""
            Warm-up
            400 easy

            Pre-set
            10x100 strong @1:30

            Main set
            3x{3x300 @4:30 [150 easy / 100 strong / 50 race]} 1:00 rest "Round 3 'all out'"
            """.ReplaceLineEndings("\n"), SetShorthand.Format(workout.Sections));
    }

    [Fact]
    public void Section_names_that_look_like_sets_are_quoted()
    {
        var sections = new List<WorkoutSection> { new() { Type = SectionType.Kick, Name = "100s focus", Items = [new SwimItem { Distance = 100 }] } };
        var text = SetShorthand.Format(sections);
        Assert.StartsWith("Kick: \"100s focus\"", text);
        Assert.Equal("100s focus", SetShorthand.Parse(text).Sections[0].Name);
    }

    // ---------- the round trip, as a property ----------

    [Fact]
    public void Parse_of_format_rebuilds_the_same_tree_for_random_workouts()
    {
        var random = new Random(20261127);
        for (var run = 0; run < 300; run++)
        {
            var sections = RandomSections(random);
            var text = SetShorthand.Format(sections);
            var result = SetShorthand.Parse(text);

            Assert.True(result.Succeeded, $"run {run}:\n{text}\n{string.Join("\n", result.Errors)}");
            Assert.True(Json(sections) == Json(result.Sections), $"run {run} differs:\n{text}");
        }
    }

    private static readonly string[] SomeNotes = ["streamline", "breathe 3/5", "hold pace", "Round 2: back"];

    private static List<WorkoutSection> RandomSections(Random r)
    {
        var types = new List<SectionType> { SectionType.PreSet, SectionType.MainSet };
        foreach (var extra in new[] { SectionType.WarmUp, SectionType.Kick, SectionType.Other, SectionType.CoolDown })
            if (r.Next(2) == 0) types.Add(extra);

        return types.Select(t => new WorkoutSection
        {
            Type = t,
            Name = t == SectionType.Other ? "Underwater" : r.Next(5) == 0 ? "Focus block" : null,
            Items = Enumerable.Range(0, r.Next(1, 4)).Select(_ => RandomItem(r, depth: 0)).ToList(),
        }).ToList();
    }

    private static SetItem RandomItem(Random r, int depth)
    {
        SetItem item = depth < 2 && r.Next(4) == 0
            ? new GroupItem { Children = Enumerable.Range(0, r.Next(1, 3)).Select(_ => RandomItem(r, depth + 1)).ToList() }
            : RandomSwim(r);

        item.Repeat = r.Next(4) == 0 ? 1 : r.Next(2, 13);
        if (r.Next(3) == 0) item.SendOff = TimeSpan.FromSeconds(r.Next(20, 400));
        if (r.Next(4) == 0) item.RestAfter = TimeSpan.FromSeconds(r.Next(5, 120));
        if (r.Next(5) == 0) item.Notes = SomeNotes[r.Next(SomeNotes.Length)];
        return item;
    }

    private static SwimItem RandomSwim(Random r)
    {
        var swim = new SwimItem
        {
            Distance = 25 * r.Next(1, 17),
            Activity = Pick<Activity>(r),
            Stroke = Pick<Stroke>(r),
            Effort = r.Next(4) == 0 ? null : Pick<Effort>(r),
            Pattern = r.Next(3) == 0 ? Pick<EffortPattern>(r) : EffortPattern.Steady,
            Equipment = (Equipment)(r.Next(3) == 0 ? r.Next(1, 64) : 0),
        };
        if (r.Next(3) == 0)
        {
            swim.Segments = Enumerable.Range(0, r.Next(1, 4)).Select(_ => new Segment
            {
                Distance = 25 * r.Next(1, 5),
                Effort = Pick<Effort>(r),
                Stroke = r.Next(3) == 0 ? Pick<Stroke>(r) : null,
                Activity = r.Next(4) == 0 ? Pick<Activity>(r) : null,
                Notes = r.Next(6) == 0 ? SomeNotes[r.Next(SomeNotes.Length)] : null,
            }).ToList();
            swim.Distance = swim.Segments.Sum(s => s.Distance);
        }
        return swim;
    }

    private static T Pick<T>(Random r) where T : struct, Enum
    {
        var values = Enum.GetValues<T>();
        return values[r.Next(values.Length)];
    }

    [Fact]
    public void Errors_are_reported_in_reading_order()
    {
        var result = SetShorthand.Parse("Main set\n3x{3x300 [150 easy / 50]\n4x100 zzz");
        Assert.Equal(result.Errors.OrderBy(e => e.Line).ThenBy(e => e.Column), result.Errors);
        Assert.Equal((2, 3), (result.Errors[0].Line, result.Errors[0].Column));
    }
}
