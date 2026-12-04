using SwimLog.Web.Features.Shared;
using SwimLog.Web.Notation;

namespace SwimLog.Tests.Features;

public class TimeTextTests
{
    [Theory]
    [InlineData("1:30", false, 90)]
    [InlineData(":30", false, 30)]
    [InlineData("45", false, 45)]
    [InlineData("75", true, 75 * 60)]
    [InlineData("1:15:00", true, 75 * 60)]
    [InlineData(" 4:30 ", false, 270)]
    public void Parses_swim_times(string text, bool bareIsMinutes, int expectedSeconds)
    {
        Assert.True(TimeText.TryParse(text, bareIsMinutes, out var value));
        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Blank_is_valid_and_null(string? text)
    {
        Assert.True(TimeText.TryParse(text, false, out var value));
        Assert.Null(value);
    }

    [Theory]
    [InlineData("1:75")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("1:2:3:4")]
    [InlineData("-1:30")]
    public void Rejects_bad_input(string text) =>
        Assert.False(TimeText.TryParse(text, false, out _));

    [Theory]
    [InlineData(90, "1:30")]
    [InlineData(4500, "1:15:00")]
    [InlineData(30, "0:30")]
    public void Formats(int seconds, string expected) =>
        Assert.Equal(expected, TimeText.Format(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Short_format_uses_leading_colon_under_a_minute() =>
        Assert.Equal(":15", TimeText.FormatShort(TimeSpan.FromSeconds(15)));
}
