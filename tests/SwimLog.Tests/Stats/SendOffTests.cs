using SwimLog.Web.Domain;
using SwimLog.Web.Features.Progress;
using SwimLog.Web.Features.Workouts.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Stats;

public class SendOffTests
{
    private static Workout W(int month, int day, string text, PoolCourse course = PoolCourse.SCY)
    {
        var parsed = SetShorthand.Parse(text);
        Assert.True(parsed.Succeeded, string.Join("; ", parsed.Errors));
        return new Workout { Id = Guid.NewGuid(), Date = new DateOnly(2026, month, day), Course = course, Sections = parsed.Sections };
    }

    private static readonly TimeSpan S50 = TimeSpan.FromSeconds(50);

    [Fact]
    public void Same_reps_on_different_days_form_a_series_with_the_fastest_each_day()
    {
        var series = GetSendOffs.Compute(
        [
            W(8, 13, "Main set\n75 @2:15; 50 @1:30; 25 @:45\n75 @2:00; 50 @1:20; 25 @:40\n50 @1:00"),
            W(9, 16, "Main set\n2x{50 @:50; 2x50 @:55; 3x50 @1:00}"),
            W(10, 29, "Main set\n4x50 @1:00\n4x50 @1:10"),
        ]);

        var fifties = series[0];   // three days: the most-swum series comes first
        Assert.Equal("50 · SCY", fifties.Key.Label);
        Assert.Equal([TimeSpan.FromSeconds(60), S50, TimeSpan.FromSeconds(60)], fifties.Points.Select(p => p.Fastest));
        Assert.Equal(S50, fifties.Best.Fastest);
        Assert.Equal(new DateOnly(2026, 9, 16), fifties.Best.Date);

        var sep16 = fifties.Points[1];
        Assert.Equal([S50, TimeSpan.FromSeconds(55), TimeSpan.FromSeconds(60)], sep16.SendOffs);
        Assert.Equal(12, sep16.Reps);                       // 2 rounds x (1 + 2 + 3)
        Assert.Equal(TimeSpan.FromSeconds(60), sep16.Slowest);

        // 75s and 25s appear on one day each here, so they aren't series yet.
        Assert.Single(series);
    }

    [Fact]
    public void Gear_activity_and_pool_length_keep_series_apart()
    {
        var series = GetSendOffs.Compute(
        [
            W(9, 1, "Main set\n4x100 @1:40\n4x100 pull w/ paddles @1:30\n4x100 kick @2:00"),
            W(9, 8, "Main set\n4x100 @1:35\n4x100 pull w/ paddles @1:25\n4x100 kick @2:00"),
            W(9, 10, "Main set\n4x100 @1:50", PoolCourse.LCM),   // one day in meters: not comparable with yards
        ]);

        Assert.Equal(3, series.Count);
        Assert.Contains(series, s => s.Key.Label == "100 pull w/ paddles · SCY" && s.Best.Fastest == TimeSpan.FromSeconds(85));
        Assert.Contains(series, s => s.Key.Label == "100 kick · SCY");
        Assert.DoesNotContain(series, s => s.Key.Course == PoolCourse.LCM);
        Assert.Equal(3, series.Select(s => s.Key.Id).Distinct().Count());
    }

    [Fact]
    public void Rest_only_sets_have_no_send_off_and_are_left_out()
    {
        Assert.Empty(GetSendOffs.Compute([W(9, 4, "Main set\n6x{4x25 :20 rest}"), W(9, 5, "Main set\n6x{4x25 :20 rest}")]));
    }

    [Theory]
    [InlineData(50, ":50")] [InlineData(60, "1:00")] [InlineData(135, "2:15")] [InlineData(5, ":05")]
    public void Send_offs_read_like_a_whiteboard(int seconds, string expected) =>
        Assert.Equal(expected, SendOffChart.T(TimeSpan.FromSeconds(seconds)));
}
